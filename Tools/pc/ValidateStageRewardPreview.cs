using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ValidateStageRewardPreview
{
    internal static string Output;
    internal static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public bool liveAccountActions; public string[] checks; public string error; }

    public static void Run()
    {
        Output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorApplication.update += Await;
        EditorApplication.isPlaying = true;
    }

    private static void Await()
    {
        if (!Application.isPlaying) return;
        EditorApplication.update -= Await;
        new GameObject("Stage reward checks").AddComponent<StageRewardPreviewRunner>().StartTests();
    }

    internal static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Checks.Add(message);
    }

    internal static void Finish(Exception error)
    {
        File.WriteAllText(Path.Combine(Output, "stage-reward-preview-check.json"), JsonUtility.ToJson(new Report
            { passed = error == null, checks = Checks.ToArray(), error = error?.ToString() ?? "" }, true));
        if (error != null) Debug.LogException(error);
        else Debug.Log("[StageRewardPreview] PASS " + Checks.Count);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}

public sealed class StageRewardPreviewRunner : MonoBehaviour
{
    [Serializable] private sealed class ServerSnapshot { public IdleAdventureStageRewardResponse[] data; }
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static void Check(bool value, string message) => ValidateStageRewardPreview.Check(value, message);
    public void StartTests() => StartCoroutine(Guard());

    private IEnumerator Guard()
    {
        var routine = Verify();
        while (true)
        {
            object current;
            try { if (!routine.MoveNext()) break; current = routine.Current; }
            catch (Exception error) { ValidateStageRewardPreview.Finish(error); yield break; }
            yield return current;
        }
        ValidateStageRewardPreview.Finish(null);
    }

    private IEnumerator Verify()
    {
        Check(BackendGameService.Instance == null || !BackendGameService.Instance.IsAuthenticated, "No live account authenticated");
        var camera = new GameObject("Preview camera", typeof(Camera)).GetComponent<Camera>();
        camera.transform.position = new Vector3(0, 0, -1000);
        camera.orthographic = true;
        camera.farClipPlane = 2000;
        camera.clearFlags = CameraClearFlags.SolidColor;
        var canvas = new GameObject("Actual stage preview", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        var viewport = (RectTransform)canvas.transform;
        viewport.sizeDelta = new Vector2(2048, 1152);
        var owner = new GameObject("Offline controller");
        owner.SetActive(false);
        var controller = owner.AddComponent<IdleAdventureModeController>();
        typeof(IdleAdventureModeController).GetMethod("BuildStartPanel", Flags).Invoke(controller, new object[] { viewport });
        var view = canvas.GetComponentInChildren<IdleAdventureStartPreviewLayout>(true);
        var panel = (RectTransform)view.transform;
        var layout = (RectTransform)panel.Find("Start Preview Layout");
        var stage = Sample();
        view.SetStage(70, "奖励布局样例", false);
        view.SetRewardStage(stage, 70);
        view.SetEnemyPreview(new IdleAdventureStageEnemiesResponse { stage = 70, slots = new[] {
            new IdleAdventureEnemySlotResponse { slot_index = 0, enemy = new IdleAdventureEnemyResponse { combatant_key = "Monster4_Spider", combatant_name = "蜘蛛", level = 10 } },
            new IdleAdventureEnemySlotResponse { slot_index = 1, enemy = new IdleAdventureEnemyResponse { combatant_key = "MinorWolf", combatant_name = "荒狼", level = 10 } } } });
        view.SetFormation(new[] { "夏织", "墨渊", "绮萝", "砚衡", "朔影", "铃珂" }, 6, new[] { "Npc_1", "Npc_8", "Npc_4", "Npc_5", "Npc_6", "Npc_7" });
        yield return null;
        var columns = (RectTransform)layout.Find("Stage Reward Columns");
        Check(columns.childCount == 2, "First-clear and repeat-clear rewards have separate rows");
        Check(columns.GetComponentsInChildren<TMP_Text>(true).Where(text => text.name == "Scope").All(text => !text.gameObject.activeSelf),
            "Incomplete stage omits redundant first-clear and repeat-clear subtitles");
        Check(!layout.Find("Reward Preview Content").gameObject.activeSelf, "Old four-reward rows are hidden");
        var items = AdventureRewardPresentation.Items(stage);
        Check(items.Count == 12, "All twelve candidates are retained across both columns");
        Check(items.Where(item => !item.HasChance).All(item => item.ProbabilityBadge == ""), "All fixed and guaranteed entries omit probability badges");
        Check(!items.Any(item => item.ProbabilityBadge.Contains("≈") || item.ProbabilityBadge.Contains("<") || item.ProbabilityBadge.Contains(">")), "Probability badges contain exact percentages only");
        Check(AdventureRewardPresentation.Icon(items.Find(item => item.reward.reward_key == "moyuan").reward) == CharacterAppearanceCatalog.Find("moyuan").residentPortrait, "Matched protagonist uses the existing portrait");
        var events = new GameObject("Preview input", typeof(EventSystem), typeof(StandaloneInputModule));
        events.GetComponent<StandaloneInputModule>().enabled = false;
        foreach (Vector2 size in new[] { new Vector2(960, 540), new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(2560, 1080) })
        {
            viewport.sizeDelta = new Vector2(2048, size.y / size.x * 2048);
            camera.orthographicSize = viewport.rect.height / 2;
            camera.aspect = size.x / size.y;
            camera.targetTexture = new RenderTexture((int)size.x, (int)size.y, 24);
            view.EnsureLayout(panel);
            view.SetRewardStage(stage, 70);
            Canvas.ForceUpdateCanvases();
            yield return null;
            var title = (RectTransform)layout.Find("Book Reward Title");
            Check(title.GetComponent<TMP_Text>().fontStyle == FontStyles.Normal, "Reward heading uses regular paper-colored type " + size);
            var enemy = (RectTransform)layout.Find("Enemy Hall Viewport");
            var start = (RectTransform)panel.Find("Start Battle Button");
            Check(Bounds(layout, columns).yMin >= Bounds(layout, start).yMax, "Rewards stay above start button " + size);
            Check(Bounds(layout, title).yMax <= Bounds(layout, enemy).yMin + 1, "Reward heading stays below enemy preview " + size);
            Check(Bounds(layout,(RectTransform)columns.GetChild(0)).yMin > Bounds(layout,(RectTransform)columns.GetChild(1)).yMax, "First-clear row sits above the repeat row " + size);
            Check(Mathf.Abs(Bounds(layout,(RectTransform)columns.GetChild(0)).xMin - Bounds(layout,(RectTransform)columns.GetChild(1)).xMin) < .1f, "Reward rows share a left edge " + size);
            foreach (Transform column in columns)
            {
                var scroll = column.GetComponentInChildren<ScrollRect>();
                Check(scroll.content.childCount == 6, "More than four rewards are available in " + column.name + " " + size);
                Check(scroll.viewport.GetComponent<RectMask2D>().enabled && !scroll.vertical, "Reward row clips overflow without vertical scrolling " + column.name + " " + size);
                string scope = column.name == "首通奖励" ? "FIRST_CLEAR" : "EVERY_CLEAR";
                var expected = items.FindAll(item => item.scope == scope);
                Check(expected.TakeWhile(item => !item.HasChance).Count() == expected.Count(item => !item.HasChance), "Guaranteed rewards precede chance rewards " + column.name);
                foreach (bool chance in new[] { false, true })
                {
                    var ranks = expected.Where(item => item.HasChance == chance).Select(item => AdventureRewardPresentation.QualityRank(item.reward.ResolvedQuality)).ToArray();
                    Check(ranks.SequenceEqual(ranks.OrderByDescending(rank => rank)), "Each reward group uses descending rarity " + column.name + " " + chance);
                }
                foreach (Transform card in scroll.content)
                {
                    var frame = card.Find("Frame").GetComponent<Image>();
                    var icon = frame.transform.Find("Icon").GetComponent<Image>();
                    var probability = frame.transform.Find("Probability").GetComponent<TMP_Text>();
                    Check(frame.sprite != null && icon.sprite != null && icon.preserveAspect, "Inventory frame and proportional icon " + card.name + " " + size);
                    Check(Mathf.Abs(frame.rectTransform.rect.width - frame.rectTransform.rect.height) < .1f, "Reward icon frame remains square " + card.name + " " + size);
                    var item = expected[card.GetSiblingIndex()];
                    Check(card.name == "Reward " + item.reward.AssetIdentity, "Rendered order matches fixed-first and rarity ordering " + card.name);
                    Check(frame.transform.Find("Quantity") == null && frame.transform.Find("Quantity Back") == null, "Quantity labels and backgrounds are removed " + card.name);
                    Check(probability.rectTransform.anchorMin == Vector2.up && probability.rectTransform.anchorMax == Vector2.up && probability.rectTransform.anchoredPosition.y <= 0 && probability.rectTransform.anchoredPosition.y > -2, "Probability stays inside the icon upper-left corner " + card.name + " " + size);
                    Check(probability.gameObject.activeSelf == item.HasChance, "Only chance rewards show a probability badge " + card.name);
                    Check(probability.color == AdventureRewardCard.ChanceColor, "Probability uses green text " + card.name);
                    var backdrop = frame.transform.Find("Probability Back").GetComponent<Image>();
                    Check(backdrop.gameObject.activeSelf == item.HasChance && backdrop.sprite != null && backdrop.type == Image.Type.Sliced && backdrop.color.a < 1, "Probability uses a translucent soft backdrop only for chance items " + card.name);
                    Check(backdrop.sprite.texture.GetPixel(0,16).a == 0 && backdrop.sprite.texture.GetPixel(32,0).a == 0 && backdrop.sprite.texture.GetPixel(32,16).a > .99f && backdrop.sprite.texture.GetPixel(3,16).a > 0 && backdrop.sprite.texture.GetPixel(3,16).a < 1, "Probability background fades from the center to transparent edges " + card.name);
                    Check(frame.rectTransform.rect.width <= 72.1f, "Preview icons are smaller than the old 100-unit cards " + size);
                    var cardBounds = Bounds(scroll.viewport,(RectTransform)card);
                    Check(cardBounds.yMin >= scroll.viewport.rect.yMin - .1f && cardBounds.yMax <= scroll.viewport.rect.yMax + .1f, "Full card including probability fits the viewport height " + card.name);
                    if (!scroll.horizontal)
                        Check(cardBounds.xMin >= scroll.viewport.rect.xMin - .1f && cardBounds.xMax <= scroll.viewport.rect.xMax + .1f, "Reward fits without horizontal clipping " + card.name);
                    if (card.GetSiblingIndex() > 0)
                    {
                        var previous = (RectTransform)card.parent.GetChild(card.GetSiblingIndex()-1);
                        Check(Bounds(scroll.content,(RectTransform)card).xMin - Bounds(scroll.content,previous).xMax >= frame.rectTransform.rect.width*.4f, "Reward icons have clear spacing " + card.name);
                    }
                    if (probability.gameObject.activeSelf)
                    {
                        probability.ForceMeshUpdate();
                        Check(!probability.isTextOverflowing && probability.text.EndsWith("%"), "Exact probability fits " + probability.text + " " + size);
                    }
                }
                scroll.horizontalNormalizedPosition = 0;
            }
            Canvas.ForceUpdateCanvases();
            Capture(camera, size, "stage-preview");
            var detail = AdventureRewardGrid.ShowAdventureRewards(70,stage);
            yield return null;
            CaptureDetail(detail,camera,size);
            detail.Close();
            camera.orthographicSize = viewport.rect.height/2;
            var crowded = Sample();
            crowded.rewards = crowded.rewards.Concat(Enumerable.Range(1,8).Select(index => Reward("wood", "木材", index, "EVERY_CLEAR"))).ToArray();
            view.SetRewardStage(crowded,70);
            yield return null;
            Canvas.ForceUpdateCanvases();
            var repeated = columns.GetChild(1).GetComponentInChildren<ScrollRect>();
            Check(repeated.horizontal, "Long reward row enables horizontal scrolling " + size);
            var firstFrame = repeated.content.GetChild(0).Find("Frame").gameObject;
            Vector2 press = RectTransformUtility.WorldToScreenPoint(camera, firstFrame.transform.position);
            var pointer = new PointerEventData(events.GetComponent<EventSystem>())
            {
                button = PointerEventData.InputButton.Left, pressPosition = press, position = press,
                pointerPress = firstFrame, rawPointerPress = firstFrame, pointerDrag = repeated.gameObject,
                eligibleForClick = true, pointerPressRaycast = new RaycastResult { gameObject = firstFrame, module = canvas.GetComponent<GraphicRaycaster>() }
            };
            ExecuteEvents.Execute(firstFrame, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(repeated.gameObject, pointer, ExecuteEvents.initializePotentialDrag);
            pointer.delta = new Vector2(-40, 0);
            pointer.position += pointer.delta;
            typeof(PointerInputModule).GetMethod("ProcessDrag", Flags).Invoke(events.GetComponent<StandaloneInputModule>(), new object[] { pointer });
            pointer.position += new Vector2(-90, 0);
            typeof(PointerInputModule).GetMethod("ProcessDrag", Flags).Invoke(events.GetComponent<StandaloneInputModule>(), new object[] { pointer });
            Check(pointer.dragging && !pointer.eligibleForClick && repeated.content.anchoredPosition.x < 0, "Dragging scrolls and cancels item click " + size);
            ExecuteEvents.Execute(repeated.gameObject, pointer, ExecuteEvents.endDragHandler);
            repeated.StopMovement();
            foreach (var scroll in columns.GetComponentsInChildren<ScrollRect>()) scroll.horizontalNormalizedPosition = 1;
            Canvas.ForceUpdateCanvases();
            Capture(camera, size, "stage-preview-last");
            foreach (var scroll in columns.GetComponentsInChildren<ScrollRect>())
                Check(Bounds(scroll.viewport, (RectTransform)scroll.content.GetChild(scroll.content.childCount-1).Find("Frame")).xMax <= scroll.viewport.rect.xMax + 1, "Last reward can be fully viewed " + size);
            view.SetRewardStage(stage,70);
            yield return null;
            camera.targetTexture.Release();
            Destroy(camera.targetTexture);
            camera.targetTexture = null;
        }
        var rewardButton = columns.GetChild(1).GetComponentInChildren<Button>();
        rewardButton.onClick.Invoke();
        yield return null;
        var sheet = FindObjectOfType<RewardDetailSheet>();
        Check(sheet != null && sheet.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains("每次通关可得")), "Item click opens reward conditions in existing paper panel");
        sheet.Close();
        sheet = AdventureRewardGrid.ShowAdventureRewards(70,stage);
        yield return null;
        Check(!sheet.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains("仅首次") || text.text.Contains("含首次")),
            "Reward detail grid also omits redundant scope subtitles");
        sheet.transform.Find("Paper/Scroll View/Rows/首通奖励/Reward Grid").GetComponentInChildren<Button>().onClick.Invoke();
        yield return null;
        sheet = FindObjectOfType<RewardDetailSheet>();
        Check(sheet.Owner == "stage-reward-item", "Detail grid item opens a reward description");
        sheet.transform.Find("Paper/Primary").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Check(FindObjectOfType<RewardDetailSheet>().Owner == "stage-rewards", "Item description returns to the reward grid");
        view.gameObject.SetActive(false);
        Check(!RewardDetailSheet.HasOpenSheet, "Closing the preview closes nested reward descriptions and grids");
        view.gameObject.SetActive(true);
        view.SetRewardStage(new IdleAdventureStageRewardResponse { stage = 70, first_clear_completed = true, rewards = stage.rewards, random_pools = stage.random_pools }, 70);
        yield return null;
        Check(columns.GetChild(columns.childCount - 2).Find("Scope").GetComponent<TMP_Text>().text.Contains("已完成"), "Completed first clear remains visible without claiming it is already collected");
        view.SetRewardStage(null, 71);
        yield return null;
        Check(columns.GetComponentsInChildren<Button>().Length == 0, "Changing stages clears stale rewards immediately");
        view.SetRewardStage(new IdleAdventureStageRewardResponse { stage = 71 }, 71);
        yield return null;
        Check(columns.GetComponentsInChildren<TMP_Text>().Count(text => text.name == "Empty" && text.text == "无") == 2, "Empty rewards display without invented grants");
        view.gameObject.SetActive(false);
        view.SetRewardStage(stage, 70);
        typeof(IdleAdventureStartPreviewLayout).GetMethod("ReadRewardStage", Flags).Invoke(view, new object[] { false });
        Check(!(bool)typeof(IdleAdventureStartPreviewLayout).GetField("rewardReadPending", Flags).GetValue(view), "Hidden page does not start a request that could remain pending");
        view.gameObject.SetActive(true);
        yield return null;
        Check(columns.GetComponentsInChildren<Button>().Length == 12, "Reward columns remain complete after reopening the page");
        view.SetRewardStage(new IdleAdventureStageRewardResponse { stage = 72, rewards = new[] { Reward("gold", "金币", 20, null) } }, 72);
        yield return null;
        Check(columns.childCount == 1 && columns.GetChild(0).name == "奖励预览", "Legacy unclassified rewards do not pretend to be first-clear or repeat-clear rewards");
        var tiny = Sample();
        tiny.random_pools[1].rewards[2].probability_percent = .000001m;
        tiny.random_pools[1].rewards[2].probability_units = 1;
        view.SetRewardStage(tiny,70);
        yield return null;
        var tinyLabel = columns.GetComponentsInChildren<TMP_Text>().Single(label => label.text == "0.00%");
        tinyLabel.ForceMeshUpdate();
        Check(!tinyLabel.isTextOverflowing,"Two-decimal probability fits without overflow");
        var zero = Reward("gold","金币",1,null,probability:0);
        tiny.random_pools[1].rewards = new[] { zero, Reward("wood","木材",2,null,probability:100) };
        Check(AdventureRewardPresentation.Items(tiny).All(item => item.reward != zero),"Zero-probability candidates are omitted from obtainable rewards");
        string livePath = Path.Combine(ValidateStageRewardPreview.Output,"server-stage10.json");
        if (File.Exists(livePath))
        {
            string json = File.ReadAllText(livePath);
            var live = JsonUtility.FromJson<ServerSnapshot>(json);
            BackendBattleActionJson.RestoreRewardProbabilities(json,live.data);
            var actual = live.data[0];
            var actualItems = AdventureRewardPresentation.Items(actual);
            Check(actualItems.Count(item=>item.scope=="FIRST_CLEAR" && item.HasChance)==11,"Server stage 10 retains six first-clear fragment candidates and five first-clear equipment candidates");
            Check(actualItems.Count(item=>item.scope=="EVERY_CLEAR" && item.HasChance)==6,"Repeat-clear pool remains separate from first-clear pools");
            Check(actualItems.Where(item=>item.HasChance && item.scope=="FIRST_CLEAR").All(item=>item.ProbabilityBadge=="16.67%" || item.ProbabilityBadge=="20.00%"),"Live first-clear probability labels use two decimal places");
            Check(actualItems.Where(item=>item.HasChance && item.scope=="EVERY_CLEAR").All(item=>item.ProbabilityBadge=="2.40%" || item.ProbabilityBadge=="88.00%"),"Live repeat probabilities are not replaced by first-clear probabilities");
            var moyuan = actualItems.Find(item=>item.reward.ResolvedItemKey=="npc_fragment_moyuan");
            Check(moyuan != null && AdventureRewardPresentation.Icon(moyuan.reward).name.StartsWith("RoleFragment_Moyuan_"),"Moyuan reward fragment contains his portrait");
            var size = new Vector2(1280,720);
            camera.targetTexture = new RenderTexture(1280,720,24);
            camera.aspect = size.x/size.y;
            var serverSheet = AdventureRewardGrid.ShowAdventureRewards(10,actual);
            yield return null;
            CaptureDetail(serverSheet,camera,size,"server-stage10-top",false);
            serverSheet.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition=0;
            yield return null;
            Canvas.ForceUpdateCanvases();
            Capture(camera,size,"server-stage10-bottom");
            serverSheet.Close();
        }
    }

    private static IdleAdventureRewardItemResponse Reward(string key, string name, long quantity, string scope, string type = "ITEM", string quality = "COMMON", decimal probability = 0)
        => new IdleAdventureRewardItemResponse { reward_key = key, reward_name = name, reward_icon = key, quantity = quantity, grant_scope = scope,
            reward_type = type, quality = quality, probability_percent = probability, probability_units = (long)(probability * 1000000m) };

    private static IdleAdventureStageRewardResponse Sample()
    {
        return new IdleAdventureStageRewardResponse { stage = 70,
            rewards = new[] { Reward("gold", "金币", 99999, "FIRST_CLEAR"), Reward("universal_ink", "万能彩墨", 10, "FIRST_CLEAR",quality:"EXCELLENT"),
                Reward("wood", "木材", 25, "FIRST_CLEAR"), Reward("npc_fragment_lingke", "铃珂碎片", 5, "FIRST_CLEAR",quality:"LEGENDARY"),
                Reward("carddrawticket", "召唤券", 1, "FIRST_CLEAR",quality:"EPIC"),
                Reward("bread", "面包", 8, "EVERY_CLEAR",quality:"FINE"), Reward("stone", "石材", 25, "EVERY_CLEAR") },
            random_pools = new[] {
                new IdleAdventureRandomPoolResponse { grant_scope = "FIRST_CLEAR", draw_count = 1, pool_name = "首通装备", rewards = new[] { Reward("equipment/yaoyan_weapon", "曜炎剑", 1, null, "EQUIPMENT", "LEGENDARY", 100) } },
                new IdleAdventureRandomPoolResponse { grant_scope = "EVERY_CLEAR", draw_count = 2, pool_name = "随机奖励", rewards = new[] {
                    Reward("moyuan", "墨渊", 1, null, "NPC", "LEGENDARY", .16m), Reward("equipment/iron_weapon", "精铁剑", 1, null, "EQUIPMENT", "FINE", 13),
                    Reward("npc_fragment_yanheng", "砚衡碎片", 1, null, "ITEM", "EPIC", .08m), Reward("gold", "金币", 40, null, probability: 86.76m) } } } };
    }

    private static void CaptureDetail(RewardDetailSheet sheet, Camera camera, Vector2 size, string captureName = "reward-detail-grid", bool guaranteedFirstClear = true)
    {
        var canvas = sheet.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        sheet.GetComponent<CanvasScaler>().enabled = false;
        var viewport = (RectTransform)sheet.transform;
        viewport.localPosition = Vector3.zero;
        viewport.localScale = Vector3.one;
        viewport.sizeDelta = new Vector2(1920,1920*size.y/size.x);
        sheet.SendMessage("Resize");
        Canvas.ForceUpdateCanvases();
        sheet.GetComponent<AdventureRewardGrid>().SendMessage("ResizeAdventureRewards");
        sheet.SendMessage("Resize");
        Canvas.ForceUpdateCanvases();
        camera.orthographicSize = viewport.rect.height/2;
        Capture(camera,size,captureName);
        var paper = (RectTransform)sheet.transform.Find("Paper");
        Check(paper.rect.width < viewport.rect.width && paper.rect.height < viewport.rect.height,"Reward detail stays within screen " + size);
        Check(sheet.GetComponentsInChildren<GridLayoutGroup>().Length == 2,"Reward detail uses two separate reward grids " + size);
        var firstClear = sheet.ContentRoot.Find("首通奖励");
        if (guaranteedFirstClear) Check(!firstClear.GetComponentsInChildren<TMP_Text>().Any(label => label.name == "Probability"), "Guaranteed first-clear grid has no probability labels " + size);
        foreach (var grid in sheet.GetComponentsInChildren<GridLayoutGroup>())
        {
            Check(grid.transform.parent.GetComponent<Image>().color.a == 0, "Reward group uses the existing paper without a dark background " + size);
            Check(grid.spacing.x >= 30 && grid.spacing.y >= 24, "Detail icons have generous row and column spacing " + size);
            foreach (Transform card in grid.transform)
            {
                var frame = (RectTransform)card.Find("Frame");
                Check(frame.Find("Quantity") == null && frame.Find("Quantity Back") == null, "Detail quantities are removed " + card.name);
                var probability = (RectTransform)frame.Find("Probability");
                Check(probability.anchorMin == Vector2.up && probability.anchorMax == Vector2.up && probability.anchoredPosition.y <= 0 && probability.anchoredPosition.y > -2, "Detail probability stays inside the icon upper-left corner " + card.name);
                Check(frame.Find("Probability Back").GetComponent<Image>().sprite != null, "Detail probability uses the shared soft backdrop " + card.name);
                var bounds = Bounds((RectTransform)grid.transform,(RectTransform)card);
                Check(bounds.xMin >= ((RectTransform)grid.transform).rect.xMin-.1f && bounds.xMax <= ((RectTransform)grid.transform).rect.xMax+.1f, "Detail card fits the grid without cropping " + card.name);
            }
        }
        Check(sheet.GetComponentsInChildren<TMP_Text>().All(label => !label.text.Contains("100%") && !label.text.Contains("≈")),"Detail grid omits guaranteed probability and approximate symbols " + size);
        foreach (var label in sheet.GetComponentsInChildren<TMP_Text>())
        {
            label.ForceMeshUpdate();
            Check(!label.isTextOverflowing,"Reward detail text fits " + label.name + " " + label.text + " " + size);
        }
        Capture(camera,size,captureName);
    }

    private static Rect Bounds(RectTransform parent, RectTransform child)
    {
        var corners = new Vector3[4]; child.GetWorldCorners(corners);
        Vector2 minimum = parent.InverseTransformPoint(corners[0]);
        Vector2 maximum = parent.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
    }

    private static void Capture(Camera camera, Vector2 size, string name)
    {
        camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = camera.targetTexture;
        var image = new Texture2D((int)size.x, (int)size.y, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); image.Apply();
        File.WriteAllBytes(Path.Combine(ValidateStageRewardPreview.Output, name + "-" + (int)size.x + "x" + (int)size.y + ".png"), image.EncodeToPNG());
        RenderTexture.active = previous;
        Destroy(image);
    }
}
