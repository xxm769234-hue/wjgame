using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public static class ValidatePcVisuals
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;
    private static string output;
    private static Camera camera;
    private static int broadcastFrames;

    public static void Run()
    {
        if (!File.Exists("ProjectSettings/WindowsRelease.json")) throw new BuildFailedException("Isolated PC project required.");
        string profile = File.ReadAllText("ProjectSettings/WindowsRelease.json");
        output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(profile).outputDirectory), "Checks");
        Directory.CreateDirectory(output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RectTransform canvas = NewCanvas();
        VerifyDamage(canvas);
        ClearCanvas(canvas);
        VerifyFragments(canvas);
        ClearCanvas(canvas);
        VerifyLand(canvas);
        VerifySummon();
        File.WriteAllText(Path.Combine(output, "visual-check.json"), "{\"passed\":true,\"checks\":" + checks + "}");
        File.WriteAllText(Path.Combine(output, "broadcast-check.json"), "{\"passed\":true,\"resolutions\":4,\"renderedFrames\":" + broadcastFrames + ",\"outsidePixels\":0}");
        Debug.Log("[PCVisualCheck] PASS " + checks + " assertions; damage, fragments, land frames, full-screen summon and reveal.");
    }

    [Serializable] private sealed class Profile { public string outputDirectory; }

    private static RectTransform NewCanvas()
    {
        Canvas canvas = new GameObject("Visual Check Canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform rectangle = (RectTransform)canvas.transform;
        rectangle.sizeDelta = new Vector2(1920, 1080);
        rectangle.pivot = Vector2.zero;
        rectangle.position = Vector3.zero;
        return rectangle;
    }

    private static void VerifyDamage(RectTransform canvas)
    {
        BattleDamageNumbers damage = canvas.gameObject.AddComponent<BattleDamageNumbers>();
        damage.Bind(canvas, () => false);
        string[] styles = { "normal", "light", "heavy", "kill", "hurt", "heal", "physical", "fire", "water", "wood", "earth", "light_attr", "dark", "poison" };
        MethodInfo styleMethod = typeof(BattleDamageNumbers).GetMethod("Style", PrivateInstance);
        MethodInfo createView = typeof(BattleDamageNumbers).GetMethod("CreateView", PrivateInstance);
        MethodInfo build = typeof(BattleDamageNumbers).GetMethod("Build", PrivateInstance);
        for (int index = 0; index < styles.Length; index++)
        {
            IDictionary glyphs = (IDictionary)styleMethod.Invoke(damage, new object[] { styles[index] });
            Check(glyphs.Count == 12, "All damage digits, comma and plus: " + styles[index]);
            foreach (object glyph in glyphs.Values)
                foreach (string layer in new[] { "back", "face" })
                    CheckSprite((Sprite)glyph.GetType().GetField(layer).GetValue(glyph));
            object view = createView.Invoke(damage, null);
            build.Invoke(damage, new object[] { view, "1,234,567", styles[index], 52f });
            RectTransform root = (RectTransform)view.GetType().GetField("root").GetValue(view);
            root.anchoredPosition = new Vector2(index % 2 == 0 ? -450f : 450f, 425f - index / 2 * 135f);
            foreach (string child in new[] { "Ring", "Badge", "Tag" }) root.Find(child).gameObject.SetActive(false);
        }
        object font = typeof(BattleDamageNumbers).GetField("font", PrivateInstance).GetValue(damage);
        Array metrics = (Array)font.GetType().GetField("glyphs").GetValue(font);
        Texture2D reduced = new Texture2D(1024, 193);
        MethodInfo rectangleMethod = typeof(BattleDamageNumbers).GetMethod("GlyphRect", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (object metric in metrics)
            foreach (bool back in new[] { false, true })
            {
                Rect rectangle = (Rect)rectangleMethod.Invoke(null, new object[] { reduced, metric, 1531, back });
                Check(rectangle.xMin >= 0 && rectangle.yMin >= 0 && rectangle.xMax <= 1024 && rectangle.yMax <= 193,
                    "Downscaled damage sheet must never slice outside the texture.");
            }
        UnityEngine.Object.DestroyImmediate(reduced);
        Render(canvas, "damage-styles");
        UnityEngine.Object.DestroyImmediate(damage);
    }

    private static void VerifyFragments(RectTransform canvas)
    {
        Type art = Type.GetType("RoleFragmentArt, WeijunGameProject", true);
        MethodInfo resolve = art.GetMethod("Resolve");
        string[] codes = { "unknown", "field_steward", "workshop_foreman", "master_manager", "chief_manager", "yanheng", "shuoying", "lingke" };
        string[] qualities = { "NORMAL", "FINE", "EXCELLENT", "EPIC", "LEGENDARY" };
        for (int tier = 0; tier < qualities.Length; tier++)
            for (int index = 0; index < codes.Length; index++)
            {
                Sprite sprite = (Sprite)resolve.Invoke(null, new object[] { "npc_fragment_" + codes[index], "", "", null, null, null, qualities[tier] });
                CheckSprite(sprite);
                Rect expected = new Rect(index / 8f, (4 - tier) / 5f, 1f / 8f, 1f / 5f);
                Check(Mathf.Abs(sprite.rect.x / sprite.texture.width - expected.x) < .0001f
                    && Mathf.Abs(sprite.rect.y / sprite.texture.height - expected.y) < .0001f
                    && Mathf.Abs(sprite.rect.width / sprite.texture.width - expected.width) < .0001f,
                    "Fragment must select only its character and rarity cell: " + codes[index] + "/" + qualities[tier]);
                Image picture = NewImage(canvas, sprite, new Vector2(150 + index * 225, 940 - tier * 195), new Vector2(175, 175));
                picture.preserveAspect = true;
            }
        Render(canvas, "role-fragments");
    }

    private static void VerifyLand(RectTransform canvas)
    {
        string[] names = { "Grassland", "Forest", "Ocean", "Mountain", "Volcano", "Snowfield" };
        Shader shader = Resources.Load<Shader>("LandMotion/LandImage");
        Check(shader != null && shader.isSupported, "Land shader supported.");
        for (int index = 0; index < names.Length; index++)
        {
            LandSceneAnimation clip = Resources.Load<LandSceneAnimation>("LandMotion/Clips/" + names[index]);
            Check(clip != null && clip.IsValid, "Land animation exists: " + names[index]);
            Sprite scene = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * .5f);
            Material material = new Material(shader);
            clip.Apply(material, scene);
            VerifyLandBounds(clip, material);
            LandSceneAnimation reduced = UnityEngine.Object.Instantiate(clip);
            reduced.atlas = new Texture2D(2048, Mathf.RoundToInt(2048f * clip.atlas.height / clip.atlas.width));
            reduced.Apply(material, scene);
            VerifyLandBounds(reduced, material);
            UnityEngine.Object.DestroyImmediate(reduced.atlas);
            UnityEngine.Object.DestroyImmediate(reduced);
            clip.Apply(material, scene);
            Image picture = NewImage(canvas, scene, new Vector2(350 + index % 3 * 610, 790 - index / 3 * 500), new Vector2(570, 425));
            picture.material = material;
        }
        Shader.SetGlobalFloat("_LandMotionCaptureEnabled", 1f);
        Shader.SetGlobalFloat("_LandMotionCapturePhase", .23f);
        Render(canvas, "land-frames-a");
        Shader.SetGlobalFloat("_LandMotionCapturePhase", .67f);
        Render(canvas, "land-frames-b");
        Shader.SetGlobalFloat("_LandMotionCaptureEnabled", 0f);
    }

    private static void VerifyLandBounds(LandSceneAnimation clip, Material material)
    {
        Vector4 cell = material.GetVector("_AnimationCell");
        Check(Mathf.Abs(cell.x * clip.columns - clip.atlas.width) < .01f
            && Mathf.Abs(cell.y * clip.rows - clip.atlas.height) < .01f, "Land grid follows imported texture dimensions.");
        for (int frame = 0; frame < clip.frameCount; frame++)
        {
            Vector2 origin = new Vector2(frame % clip.columns * cell.x, (clip.rows - 1 - frame / clip.columns) * cell.y);
            Vector2 padding = new Vector2((cell.x - cell.z) * .5f, (cell.y - cell.w) * .5f);
            Check(padding.x >= .5f && padding.y >= .5f && origin.x + padding.x + cell.z <= clip.atlas.width
                && origin.y + padding.y + cell.w <= clip.atlas.height, "Land frame stays inside its own cell.");
        }
    }

    private static void VerifySummon()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
        GameObject panels = GameObject.Find("HomePanelsCanvas");
        foreach (GameObject root in scene.GetRootGameObjects()) root.SetActive(root == panels);
        RectTransform viewport = (RectTransform)panels.transform;
        panels.GetComponent<CanvasScaler>().enabled = false;
        Canvas canvas = panels.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        viewport.pivot = Vector2.zero;
        viewport.position = Vector3.zero;
        viewport.localScale = Vector3.one;
        viewport.sizeDelta = new Vector2(1920, 1080);
        Type homeType = Type.GetType("HomePageUI, WeijunGameProject", true);
        Component home = panels.GetComponentInChildren(homeType, true);
        Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
        Component lottery = panels.GetComponentsInChildren(panelType, true).Single(panel => panel.name == "LotteryScenePanel");
        foreach (Transform child in viewport) child.gameObject.SetActive(child == lottery.transform);
        MethodInfo show = homeType.GetMethod("TryShowLotteryScenePanel", PrivateInstance);
        MethodInfo apply = panelType.GetMethod("ApplyViewport");
        Rect safe = new Rect(0, 0, 1, 1);
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            viewport.sizeDelta = size;
            ClearPreviewCards(lottery.transform);
            show.Invoke(home, new object[] { "布局检查", "", 0, false, false });
            for (int repeat = 0; repeat < 3; repeat++) apply.Invoke(lottery, new object[] { safe, Rect.zero });
            Canvas.ForceUpdateCanvases();
            RectTransform background = lottery.GetComponentsInChildren<RectTransform>(true).Single(rectangle => rectangle.name == "LotteryBackground");
            CheckCover(background, viewport, "Summon background fills viewport.");
            Button single = lottery.GetComponentsInChildren<Button>(true).Single(button => button.name == "LotterySingleButton");
            Vector3 original = single.transform.position;
            ClearPreviewCards(lottery.transform);
            show.Invoke(home, new object[] { "刷新检查", "", 0, false, false });
            for (int repeat = 0; repeat < 3; repeat++) apply.Invoke(lottery, new object[] { safe, Rect.zero });
            Canvas.ForceUpdateCanvases();
            Check(Vector3.Distance(single.transform.position, original) < .1f, "Summon refresh must not shift controls.");
            Render(viewport, "summon-" + (int)size.x + "x" + (int)size.y);
            VerifyBroadcast(home, lottery, viewport);
        }
        Type revealType = Type.GetType("SummonRevealPlayer, WeijunGameProject", true);
        GameObject overlay = new GameObject("Summon Reveal Check", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        RectTransform revealRect = (RectTransform)overlay.transform;
        revealRect.SetParent(lottery.transform, false);
        revealRect.anchorMin = Vector2.zero;
        revealRect.anchorMax = Vector2.one;
        revealRect.offsetMin = revealRect.offsetMax = Vector2.zero;
        Component reveal = overlay.AddComponent(revealType);
        revealType.GetField("curtain", PrivateInstance).SetValue(reveal, overlay.GetComponent<CanvasGroup>());
        TextAsset film = Resources.Load<TextAsset>("UI/SummonBook/Reveal/Epic");
        IEnumerator playback = (IEnumerator)revealType.GetMethod("PlayFilm", PrivateInstance).Invoke(reveal, new object[] { film, null });
        Check(playback.MoveNext(), "Reveal film starts and decodes its first frame.");
        RectTransform picture = (RectTransform)overlay.transform.Find("Film");
        foreach (Vector2 size in new[] { new Vector2(1280, 720), new Vector2(2560, 1080), new Vector2(1440, 1080) })
        {
            viewport.sizeDelta = size;
            apply.Invoke(lottery, new object[] { safe, Rect.zero });
            Canvas.ForceUpdateCanvases();
            CheckCover(revealRect, viewport, "Reveal overlay fills viewport.");
            CheckCover(picture, viewport, "Reveal film fills viewport.");
            Render(viewport, "reveal-" + (int)size.x + "x" + (int)size.y);
        }
    }

    private static void VerifyBroadcast(Component home, Component lottery, RectTransform viewport)
    {
        ClearPreviewCards(lottery.transform);
        Transform root = (Transform)lottery.GetType().GetProperty("PanelRoot").GetValue(lottery);
        home.GetType().GetMethod("ConfigureServerLotteryScenePanel", PrivateInstance)
            .Invoke(home, new object[] { root, "裁剪检查", "", 0, false, false });
        Transform banner = lottery.transform.GetComponentsInChildren<Transform>(true).Single(child => child.name == "LotteryRareBroadcast");
        banner.gameObject.SetActive(true);
        Component layout = banner.GetComponent(Type.GetType("SummonBroadcastViewport, WeijunGameProject", true));
        layout.GetType().GetMethod("Refresh").Invoke(layout, null);
        RectTransform clip = (RectTransform)banner.Find("TextViewport");
        TMP_Text text = clip.GetComponentInChildren<TMP_Text>();
        RectTransform rectangle = text.rectTransform;
        Check(clip.GetComponent<RectMask2D>().enabled && text.maskable, "Broadcast has an active inner text mask.");
        text.text = string.Empty;
        text.ForceMeshUpdate();
        Color32[] baseline = Render(viewport, null, true);
        Vector3[] corners = new Vector3[4];
        clip.GetWorldCorners(corners);
        Vector2 minimum = viewport.InverseTransformPoint(corners[0]);
        Vector2 maximum = viewport.InverseTransformPoint(corners[2]);
        text.text = "恭喜旅行者在传说装备招募中抽到 沧祈×1！祝大家好运连连！";
        float width = Mathf.Max(clip.rect.width, text.preferredWidth);
        rectangle.sizeDelta = new Vector2(width, clip.rect.height);
        float[] positions = { clip.rect.width * .5f + 4f, -clip.rect.width * .25f,
            -width + clip.rect.width * .25f, -clip.rect.width * .5f - width - 4f };
        for (int phase = 0; phase < positions.Length; phase++)
        {
            rectangle.anchoredPosition = new Vector2(positions[phase], 0f);
            text.ForceMeshUpdate();
            string name = "broadcast-" + (int)viewport.rect.width + "x" + (int)viewport.rect.height + "-" + phase;
            Color32[] rendered = Render(viewport, name, true);
            int changed = 0, outside = 0;
            for (int index = 0; index < rendered.Length; index++)
            {
                Color32 before = baseline[index], after = rendered[index];
                if (Math.Abs(before.r - after.r) + Math.Abs(before.g - after.g) + Math.Abs(before.b - after.b) <= 9) continue;
                changed++;
                int pixelX = index % (int)viewport.rect.width, pixelY = index / (int)viewport.rect.width;
                if (pixelX < Mathf.FloorToInt(minimum.x) || pixelX > Mathf.CeilToInt(maximum.x)
                    || pixelY < Mathf.FloorToInt(minimum.y) || pixelY > Mathf.CeilToInt(maximum.y)) outside++;
            }
            Check(outside == 0, "Broadcast glyphs must stay inside the paper strip: " + name + "; outside=" + outside);
            Check(phase == 0 || phase == 3 ? changed == 0 : changed > 20,
                "Broadcast enters and exits through clipped edges: " + name + "; changed=" + changed);
            broadcastFrames++;
        }
        text.text = string.Empty;
        banner.gameObject.SetActive(false);
    }

    private static Image NewImage(RectTransform canvas, Sprite sprite, Vector2 position, Vector2 size)
    {
        Image picture = new GameObject("Visual", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        picture.rectTransform.SetParent(canvas, false);
        picture.rectTransform.anchorMin = picture.rectTransform.anchorMax = Vector2.zero;
        picture.rectTransform.anchoredPosition = position;
        picture.rectTransform.sizeDelta = size;
        picture.sprite = sprite;
        return picture;
    }

    private static void CheckSprite(Sprite sprite)
    {
        Check(sprite != null && sprite.rect.xMin >= 0 && sprite.rect.yMin >= 0
            && sprite.rect.xMax <= sprite.texture.width && sprite.rect.yMax <= sprite.texture.height,
            "Runtime sprite must be valid and stay inside its imported texture.");
    }

    private static void CheckCover(RectTransform rectangle, RectTransform viewport, string message)
    {
        Vector3[] corners = new Vector3[4];
        rectangle.GetWorldCorners(corners);
        Vector2 minimum = viewport.InverseTransformPoint(corners[0]);
        Vector2 maximum = viewport.InverseTransformPoint(corners[2]);
        Check(Vector2.Distance(minimum, viewport.rect.min) < .1f && Vector2.Distance(maximum, viewport.rect.max) < .1f, message);
    }

    private static void ClearCanvas(RectTransform canvas)
    {
        foreach (Transform child in canvas.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
    }

    private static void ClearPreviewCards(Transform lottery)
    {
        foreach (Transform child in lottery.GetComponentsInChildren<Transform>(true))
            if (child != null && child.name.StartsWith("RuntimeLotteryPrizeCard_", StringComparison.Ordinal))
                UnityEngine.Object.DestroyImmediate(child.gameObject);
    }

    private static Color32[] Render(RectTransform viewport, string name, bool readPixels = false)
    {
        if (camera == null) camera = new GameObject("PC Visual Capture", typeof(Camera)).GetComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.12f, .14f, .17f, 1f);
        camera.transform.position = new Vector3(viewport.rect.width * .5f, viewport.rect.height * .5f, -10f);
        camera.orthographicSize = viewport.rect.height * .5f;
        camera.aspect = viewport.rect.width / viewport.rect.height;
        viewport.GetComponent<Canvas>().worldCamera = camera;
        RenderTexture target = new RenderTexture((int)viewport.rect.width, (int)viewport.rect.height, 24);
        target.Create();
        camera.targetTexture = target;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        texture.Apply();
        if (name != null) File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        Color32[] pixels = readPixels ? texture.GetPixels32() : null;
        RenderTexture.active = null;
        camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture);
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
        return pixels;
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new BuildFailedException(message);
    }
}
