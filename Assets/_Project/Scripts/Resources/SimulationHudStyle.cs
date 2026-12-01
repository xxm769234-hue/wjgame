using TMPro;
using UnityEngine;

/// <summary>
/// 模拟经营 HUD 需要引用、但不在 Resources 目录里的主页素材。
/// 资产：Assets/_Project/Resources/UI/SimulationHudStyle.asset（实施包已配好引用）：
///   resourcePaper = Art/UI/HomeHeaderPaper/ResourcePaper.png（主页资源栏棕底金边药丸，九宫格 76/16）
///   resourcePlus  = Art/UI/HomeHeaderPaper/ResourcePlus.png
///   boldFont      = SourceHanSansSC-Bold SDF（主页金币等数字用的字体）
/// </summary>
[CreateAssetMenu(menuName = "书屿梦行/模拟经营 HUD 样式", fileName = "SimulationHudStyle")]
public sealed class SimulationHudStyle : ScriptableObject
{
    [SerializeField] private Sprite resourcePaper;
    [SerializeField] private Sprite resourcePlus;
    [SerializeField] private TMP_FontAsset boldFont;

    private static SimulationHudStyle instance;
    private static bool loaded;

    public static SimulationHudStyle Instance
    {
        get
        {
            if (!loaded)
            {
                instance = GameContent.Load<SimulationHudStyle>("UI/SimulationHudStyle");
                loaded = true;
                if (instance == null) Debug.LogWarning("Resources/UI/SimulationHudStyle.asset 缺失：资源栏会退回纯色底、常规字体。");
            }
            return instance;
        }
    }

    public static Sprite ResourcePaper => Instance != null ? Instance.resourcePaper : null;
    public static Sprite ResourcePlus => Instance != null ? Instance.resourcePlus : null;
    public static bool HasBoldFont => Instance != null && Instance.boldFont != null;
    public static TMP_FontAsset BoldFont => HasBoldFont ? Instance.boldFont : RuntimeFontAssetProvider.Resolve();
}
