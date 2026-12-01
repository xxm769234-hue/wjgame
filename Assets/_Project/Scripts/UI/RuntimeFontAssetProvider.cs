using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Resolves the shared Source Han Sans TMP font and applies it to loaded UI text.
/// </summary>
public sealed class RuntimeFontAssetProvider : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset fontAsset;
    [SerializeField] private Font legacyFont;
    private static TMP_FontAsset cachedFontAsset;
    private static Font cachedLegacyFont;
    private static RuntimeFontAssetProvider runtimeWatcher;
    private float nextTextScanTime;
    // 上次处理过的文字内容。内容没变就跳过字体和三段正则处理：原来每 0.25 秒对场景里每个文字都跑一遍，
    // 战斗界面文字很多（每个伤害数字 3 个），会周期性占用主线程并频繁触发 GC，表现为战斗动画时不时卡一下
    private static readonly Dictionary<int, string> ProcessedTexts = new Dictionary<int, string>();
    private static readonly List<int> StaleTextIds = new List<int>();
    private static readonly HashSet<int> SeenTextIds = new HashSet<int>();
    private static string cachedActiveSceneName;
    private static int cachedActiveSceneHandle = -1;

    /// <summary>Returns the font assigned to this provider component.</summary>
    public TMP_FontAsset FontAsset => fontAsset;
    public Font LegacyFont => legacyFont;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplyFontToLoadedTexts()
    {
        ScanLoadedTexts();

        if (runtimeWatcher != null)
        {
            return;
        }

        GameObject watcherObject = new GameObject("FrontendTextLocalizationRuntime");
        Object.DontDestroyOnLoad(watcherObject);
        runtimeWatcher = watcherObject.AddComponent<RuntimeFontAssetProvider>();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextTextScanTime)
        {
            return;
        }

        // 战斗进行中暂停：战斗里的文字都是代码直接写好的，不需要再翻译；退出战斗后的第一次扫描会补上
        if (BattleSceneAnimation.IsBattleVisible)
        {
            nextTextScanTime = Time.unscaledTime + 0.5f;
            return;
        }

        nextTextScanTime = Time.unscaledTime + 0.25f;
        ScanLoadedTexts();
    }

    private static void ScanLoadedTexts()
    {
        RefreshActiveSceneName();
        SeenTextIds.Clear();
        TMP_FontAsset resolvedFont = Resolve();
        TMP_Text[] texts = FindObjectsOfType<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            if (texts[i] != null && !AlreadyProcessed(texts[i], texts[i].text))
            {
                RememberProcessed(texts[i], texts[i].text);   // 无论走哪条分支，这段内容都算处理过
                if (!UsesLocalPresentation(texts[i].gameObject))
                {
                    if (resolvedFont != null && texts[i].font == null) texts[i].font = resolvedFont;
                    continue;
                }

                if (IsEditableInputText(texts[i]))
                {
                    continue;
                }

                if (resolvedFont != null && texts[i].font != resolvedFont)
                {
                    texts[i].font = resolvedFont;
                }

                if (PreservesAuthoredContent(texts[i].transform)) continue;
                string normalized = FrontendTextLocalization.Normalize(texts[i].text);
                if (texts[i].text != normalized)
                {
                    texts[i].text = normalized;
                }
                RememberProcessed(texts[i], normalized);
            }
        }

        Font resolvedLegacyFont = ResolveLegacy();
        Text[] legacyTexts = FindObjectsOfType<Text>(true);
        for (int i = 0; i < legacyTexts.Length; i++)
        {
            if (legacyTexts[i] != null && !AlreadyProcessed(legacyTexts[i], legacyTexts[i].text))
            {
                RememberProcessed(legacyTexts[i], legacyTexts[i].text);
                if (!UsesLocalPresentation(legacyTexts[i].gameObject)) continue;

                if (IsEditableInputText(legacyTexts[i]))
                {
                    continue;
                }

                if (resolvedLegacyFont != null && legacyTexts[i].font != resolvedLegacyFont)
                {
                    legacyTexts[i].font = resolvedLegacyFont;
                }

                if (PreservesAuthoredContent(legacyTexts[i].transform)) continue;
                string normalized = FrontendTextLocalization.Normalize(legacyTexts[i].text);
                if (legacyTexts[i].text != normalized)
                {
                    legacyTexts[i].text = normalized;
                }
                RememberProcessed(legacyTexts[i], normalized);
            }
        }

        // 清掉已销毁对象的记录，防止字典越长越大
        if (ProcessedTexts.Count > SeenTextIds.Count + 256)
        {
            StaleTextIds.Clear();
            foreach (int id in ProcessedTexts.Keys) if (!SeenTextIds.Contains(id)) StaleTextIds.Add(id);
            foreach (int id in StaleTextIds) ProcessedTexts.Remove(id);
        }
    }

    private static bool AlreadyProcessed(Object target, string text)
    {
        int id = target.GetInstanceID();
        SeenTextIds.Add(id);
        return ProcessedTexts.TryGetValue(id, out string last) && ReferenceEquals(last, text);
    }

    private static void RememberProcessed(Object target, string text)
    {
        ProcessedTexts[target.GetInstanceID()] = text;
    }

    private static void RefreshActiveSceneName()
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.handle == cachedActiveSceneHandle) return;
        cachedActiveSceneHandle = active.handle;
        cachedActiveSceneName = active.name;
        ProcessedTexts.Clear();   // 换场景后全部重新处理一次
    }

    private static bool UsesLocalPresentation(GameObject target)
    {
        string sceneName = target.scene.name;
        if (sceneName == "DontDestroyOnLoad") sceneName = cachedActiveSceneName ?? SceneManager.GetActiveScene().name;
        return sceneName == "Launch" || sceneName == "Simulation management mode" || sceneName == "Idle Adventure mode";
    }

    private static bool PreservesAuthoredContent(Transform target)
    {
        for (Transform current = target; current != null; current = current.parent)
        {
            string objectName = current.name.ToLowerInvariant();
            if (objectName.Contains("nickname") || objectName.Contains("avatarname")
                || objectName.Contains("playername") || objectName.Contains("friendname")
                || objectName.Contains("privacy") || objectName.Contains("agreement")
                || objectName.Contains("agerating") || objectName.Contains("agerecommendation")
                || objectName.Contains("personalinfopopup") || objectName.Contains("realnamepanel")
                || objectName.Contains("minornoticeoverlay")) return true;
        }
        return false;
    }

    private static bool IsEditableInputText(TMP_Text text)
    {
        TMP_InputField input = text.GetComponentInParent<TMP_InputField>(true);
        return input != null && input.textComponent == text;
    }

    private static bool IsEditableInputText(Text text)
    {
        InputField input = text.GetComponentInParent<InputField>(true);
        return input != null && input.textComponent == text;
    }

    /// <summary>Loads the project-wide Source Han Sans TMP font.</summary>
    public static TMP_FontAsset Resolve()
    {
        if (cachedFontAsset != null)
        {
            return cachedFontAsset;
        }

        RuntimeFontAssetProvider provider = GameContent.Load<RuntimeFontAssetProvider>("UI/SourceHanSansSC-Normal SDF");
        cachedFontAsset = provider != null && provider.fontAsset != null
            ? provider.fontAsset
            : TMP_Settings.defaultFontAsset;
        return cachedFontAsset;
    }

    public static Font ResolveLegacy()
    {
        if (cachedLegacyFont != null)
        {
            return cachedLegacyFont;
        }

        RuntimeFontAssetProvider provider = GameContent.Load<RuntimeFontAssetProvider>("UI/SourceHanSansSC-Normal SDF");
        cachedLegacyFont = provider != null ? provider.legacyFont : null;
        return cachedLegacyFont;
    }
}
