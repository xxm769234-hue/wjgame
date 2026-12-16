using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class WindowsReleaseProbe : MonoBehaviour
{
    [Serializable]
    private sealed class Result
    {
        public string apiBaseUrl;
        public string webSocketUrl;
        public bool channelDirectoryRequired;
        public bool steamSupported;
        public bool localAssets;
        public int sceneCount;
        public long policyHttpStatus;
        public bool policyAllowsLogin;
        public bool cloudLoaded;
        public bool fontLoaded;
        public string activeScene;
        public bool loginUiReady;
        public bool loginDialogReady;
        public bool graphicsChecked;
        public bool graphicsHaveContent;
        public int damageStylesChecked;
        public int fragmentSpritesChecked;
        public int landAnimationsChecked;
        public int backgroundSequencesChecked;
        public int backgroundFramesChecked;
        public int battleAudioClipsChecked;
        public int battleAttackGainsChecked;
        public bool buttonAudioReady;
        public bool panelButtonAudioReady;
        public bool panelClicksDisabled;
        public bool plainNavigationSilent;
        public int rolePortraitsChecked;
        public int bossAnimationsChecked;
        public int bossEffectsChecked;
        public bool bossScaleCenterReady;
        public bool battleSpeedReady;
        public bool battleRoundReady;
        public int protagonistSkillIconsChecked;
        public bool whaleBeamReady;
        public int rolePreviewsChecked;
        public int equipmentIconsChecked;
        public bool stageRewardIconsReady;
        public bool moyuanAssetsReady;
        public bool protagonistAnimationsReady;
        public bool moyuanSkill1Ready;
        public int protagonistSequencesChecked;
        public int protagonistAttacksChecked;
        public bool localPassed;
        public bool passed;
        public string error;
    }

    private string output;
    private readonly Result result = new Result();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartIfRequested()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-bookdream-release-check");
        if (index < 0 || index + 1 >= args.Length) return;
        WindowsReleaseProbe probe = new GameObject("Windows Release Check").AddComponent<WindowsReleaseProbe>();
        probe.output = Path.GetFullPath(args[index + 1]);
        DontDestroyOnLoad(probe.gameObject);
        probe.StartCoroutine(probe.Run());
    }

    private IEnumerator Run()
    {
        Directory.CreateDirectory(output);
        yield return new WaitForSecondsRealtime(8f);
        Type api = Type.GetType("ApiRuntimeConfig, WeijunGameProject", true);
        object[] baseArgs = { null, null };
        object[] socketArgs = { null, null };
        api.GetMethod("TryGetBaseUrl").Invoke(null, baseArgs);
        api.GetMethod("TryBuildRealtimeUrl").Invoke(null, socketArgs);
        result.apiBaseUrl = baseArgs[0] as string;
        result.webSocketUrl = socketArgs[0] as string;
        result.channelDirectoryRequired = (bool)Type.GetType("ClientChannelAccess, WeijunGameProject", true)
            .GetProperty("RequiresChannelDirectory").GetValue(null);
        result.steamSupported = (bool)Type.GetType("SteamPlatformBridge, WeijunGameProject", true)
            .GetProperty("IsSupported").GetValue(null);
        result.localAssets = !GameContent.Enabled;
        foreach (string key in new[] { "XiazhiPowerStrike", "XiazhiHeavyStrike", "MoyuanPowerStrike", "MoyuanHeavyStrike" })
        {
            Sprite sprite = Resources.Load<Sprite>("UI/RoleSkillIcons/" + key);
            if (sprite != null && sprite.rect.width == 512 && sprite.rect.height == 512) result.protagonistSkillIconsChecked++;
        }
        result.battleRoundReady = Resources.Load<Sprite>("UI/BattleRound/Ornament") != null
            && Resources.Load<Sprite>("UI/BattleRound/Prefix") != null
            && Resources.Load<Sprite>("UI/BattleRound/Suffix1") != null
            && Resources.Load<Sprite>("UI/BattleRound/Suffix2") != null
            && Enumerable.Range(0,10).All(n => Resources.Load<Sprite>("UI/BattleRound/Digit" + n) != null);
        result.sceneCount = SceneManager.sceneCountInBuildSettings;
        result.cloudLoaded = Resources.Load<Texture2D>("UI/LandCloud/CloudDissolve") != null;
        result.fontLoaded = Resources.Load("UI/SourceHanSansSC-Normal SDF") != null;
        var equipment = Resources.Load<EquipmentAssetIcons>("UI/EquipmentAssetIcons");
        if (equipment != null && equipment.defaultIcon != null)
            result.equipmentIconsChecked = equipment.bindings.Count(binding => binding != null && binding.sprite != null && EquipmentAssetIcons.Find(binding.key) == binding.sprite);
        var rewardGold = AdventureRewardPresentation.Icon(new IdleAdventureRewardItemResponse { reward_type = "ITEM", reward_key = "gold" });
        var rewardNpc = AdventureRewardPresentation.Icon(new IdleAdventureRewardItemResponse { reward_type = "NPC", reward_key = "moyuan" });
        var rewardFragment = AdventureRewardPresentation.Icon(new IdleAdventureRewardItemResponse { reward_type = "ITEM", reward_key = "npc_fragment_lingke", quality = "LEGENDARY" });
        result.stageRewardIconsReady = new[] { "COMMON", "FINE", "EXCELLENT", "EPIC", "LEGENDARY" }.All(quality => AdventureRewardPresentation.QualityFrame(quality) != null)
            && rewardGold != null && rewardGold != EquipmentAssetIcons.Default
            && rewardNpc != null && rewardNpc == CharacterAppearanceCatalog.Find("moyuan")?.residentPortrait
            && rewardFragment != null && rewardFragment.name.StartsWith("RoleFragment_7_");
        var moyuanFragment = AdventureRewardPresentation.Icon(new IdleAdventureRewardItemResponse { reward_type = "ITEM", reward_key = "npc_fragment_moyuan", quality = "LEGENDARY" });
        var portraitArt = Type.GetType("RoleDetailPortraitArt, WeijunGameProject",true);
        var registry = Type.GetType("ProjectSpriteRegistry, WeijunGameProject",true);
        result.moyuanAssetsReady = CharacterAppearanceCatalog.Find("Npc_8") == CharacterAppearanceCatalog.Find("moyuan")
            && moyuanFragment != null && moyuanFragment.name == "RoleFragment_Moyuan_4"
            && (string)portraitArt.GetMethod("ResolveKey").Invoke(null,new object[]{new[]{"Npc_8"},"墨渊","FEMALE"}) == "Npc_1_Male"
            && registry.GetMethod("Find").Invoke(null,new object[]{"_Project/Art/UI/角色/头像/男主.png"}) is Sprite;
        VerifyProtagonistAssets();
        VerifyVisualAssets();
        VerifyBattleAudio();
        VerifyBossPortraitAssets();
        float originalTimeScale = Time.timeScale;
        BattlePlaybackClock.SetSpeed(this, 2f);
        result.battleSpeedReady = BattlePlaybackClock.Speed == 2f && Time.timeScale == originalTimeScale;
        BattlePlaybackClock.Release(this);
        result.battleSpeedReady &= BattlePlaybackClock.Speed == 1f;
        AudioClip click = Resources.Load<AudioClip>(UiButtonAudio.ClipPath);
        var buttonAudio = FindObjectOfType<UiButtonAudio>();
        var playCounter = typeof(UiButtonAudio).GetField("playCount", BindingFlags.Instance | BindingFlags.NonPublic);
        int beforeSilentClick = (int)playCounter.GetValue(buttonAudio);
        UiButtonAudio.PlayClick(UiButtonSoundKind.Panel);
        result.panelClicksDisabled = Resources.Load<AudioClip>(UiButtonAudio.PanelClipPath) == null
            && beforeSilentClick == (int)playCounter.GetValue(buttonAudio);
        UiButtonAudio.PlayClick(UiButtonSoundKind.Navigation);
        result.plainNavigationSilent = beforeSilentClick == (int)playCounter.GetValue(buttonAudio);
        result.panelButtonAudioReady = false;
        result.buttonAudioReady = click != null && click.loadState == AudioDataLoadState.Loaded && click.channels == 1
            && click.length > .7f && click.length < .8f && FindObjectOfType<UiButtonAudio>() != null
            && FindObjectsOfType<Button>().Where(button => button.isActiveAndEnabled)
                .All(button => button.GetComponent<UiButtonAudioTarget>() != null);
        VerifyBackground("BattleAnimations/Environment/BattleBackground", 90, 1920, 1080);
        yield return Resources.UnloadUnusedAssets();
        VerifyBackground("IdleAdventure/Backgrounds/sky_platform", 73, 1280, 720);
        yield return Resources.UnloadUnusedAssets();
        result.activeScene = SceneManager.GetActiveScene().name;
        MonoBehaviour boot = FindObjectsOfType<MonoBehaviour>().FirstOrDefault(component => component.GetType().Name == "GameBoot");
        result.loginUiReady = boot != null && FindObjectsOfType<Canvas>().Any(canvas => canvas.isActiveAndEnabled)
            && FindObjectsOfType<Button>().Any(button => button.isActiveAndEnabled && button.interactable);
        if (boot != null)
        {
            boot.GetType().GetMethod("ShowLoginDialog", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(boot, null);
            yield return null;
            result.loginDialogReady = FindObjectsOfType<InputField>().Count(field => field.isActiveAndEnabled) >= 2;
        }
        using (UnityWebRequest request = UnityWebRequest.Get(result.apiBaseUrl + "/client/runtime-policy?platform=UNITY&channel=DEFAULT&versionCode=10005"))
        {
            request.timeout = 30;
            request.SetRequestHeader("X-Client-Channel", "DEFAULT");
            request.SetRequestHeader("X-Client-Version-Code", "10005");
            yield return request.SendWebRequest();
            result.policyHttpStatus = request.responseCode;
            result.policyAllowsLogin = request.result == UnityWebRequest.Result.Success
                && request.downloadHandler.text.Contains("\"loginBlocked\":false");
            if (request.result != UnityWebRequest.Result.Success) result.error = request.error;
        }
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            result.graphicsChecked = true;
            result.graphicsHaveContent = CaptureLogin();
        }
        result.localPassed = result.apiBaseUrl == "https://api.shuyumengxing.com/api"
            && result.webSocketUrl == "wss://api.shuyumengxing.com/api/ws/realtime"
            && !result.channelDirectoryRequired && !result.steamSupported && result.localAssets
            && result.sceneCount == 4 && result.cloudLoaded && result.fontLoaded
            && result.activeScene == "Launch" && result.loginUiReady && result.loginDialogReady
            && result.damageStylesChecked == 14 && result.fragmentSpritesChecked == 40 && result.landAnimationsChecked == 6
            && result.backgroundSequencesChecked == 2 && result.backgroundFramesChecked == 163
            && result.battleAudioClipsChecked == 62 && result.battleAttackGainsChecked == 3
            && result.buttonAudioReady && result.panelClicksDisabled && result.plainNavigationSilent
            && result.battleSpeedReady
            && result.battleRoundReady && result.protagonistSkillIconsChecked == 4
            && result.whaleBeamReady
            && result.rolePreviewsChecked == 8 && result.equipmentIconsChecked == 30
            && result.stageRewardIconsReady
            && result.moyuanAssetsReady && result.protagonistAnimationsReady
            && result.rolePortraitsChecked == 8 && result.bossAnimationsChecked == 19 && result.bossEffectsChecked == 10 && result.bossScaleCenterReady
            && (!result.graphicsChecked || result.graphicsHaveContent);
        result.passed = result.localPassed && result.policyAllowsLogin;
        File.WriteAllText(Path.Combine(output, "runtime-check.json"), JsonUtility.ToJson(result, true));
        Debug.Log("[WindowsReleaseProbe] " + (result.passed ? "PASS" : "FAIL") + " " + JsonUtility.ToJson(result));
        Application.Quit(result.passed ? 0 : 1);
    }

    private void VerifyProtagonistAssets()
    {
        bool valid = true;
        foreach (string key in new[] { "Npc_8", "Npc_1" })
        {
            var entry = BattleAnimationCatalog.Find(key);
            if (entry == null) { valid = false; continue; }
            foreach (var clip in entry.animations)
            {
                var sequence = clip.Load();
                if (sequence == null || !sequence.IsValid || sequence.frames.Any(frame => frame == null) || sequence.frameRate != 24 || sequence.environmentMusic != null) { valid = false; continue; }
                result.protagonistSequencesChecked++;
                foreach (var binding in sequence.effects ?? Array.Empty<BattleEffectBinding>())
                    valid &= binding.effect != null && binding.effect.IsValid;
                if (sequence.action != BattleAnimationAction.NormalAttack && sequence.action != BattleAnimationAction.SkillAttack) continue;
                if (!sequence.HasAudio || !sequence.audioCuesIncludeImpacts || sequence.audioCues.Any(cue => !cue.preservePitch || cue.clip == null || cue.clip.samples <= 0)) valid = false;
                else result.protagonistAttacksChecked++;
            }
        }
        var moyuan = BattleAnimationCatalog.Find("Npc_8");
        var first = moyuan?.Resolve(BattleAnimationAction.SkillAttack, "moyuan_power_strike");
        var second = moyuan?.Resolve(BattleAnimationAction.SkillAttack, "moyuan_heavy_strike");
        var shared = Resources.Load<BattleAnimationSequence>("BattleAnimations/Characters/Cangqi/Cangqi_NormalAttack_01/Cangqi_NormalAttack_01");
        result.moyuanSkill1Ready = first != null && second != null && shared != null
            && first.sourceFolder.Contains("技能1动作层") && second.sourceFolder.Contains("技能2动作层")
            && first.FrameCount == 120 && first.frames[0] != second.frames[0]
            && first.effects.Length == 1 && first.effects[0].effect != second.effects[0].effect
            && first.effects[0].effect.sequence.FrameCount == 120
            && first.effects[0].effect.sequence.sourceFolder.Contains("技能1特效层")
            && first.effects[0].placement == BattleEffectPlacement.Projectile
            && Mathf.Approximately(first.effects[0].width, 6.4f)
            && first.impactFrames.SequenceEqual(new[] { 72 })
            && first.audioCues[0].clip == shared.audioCues[0].clip
            && Mathf.Approximately(first.audioMasterGain, shared.audioMasterGain)
            && first.frames.Concat(first.effects[0].effect.sequence.frames).All(f => f != null && f.texture.format == TextureFormat.BC7);
        valid &= result.moyuanSkill1Ready;
        result.protagonistAnimationsReady = valid && result.protagonistSequencesChecked == 12 && result.protagonistAttacksChecked == 6;
    }

    private void VerifyBackground(string resource, int expectedFrames, int width, int height)
    {
        BattleAnimationSequence sequence = Resources.Load<BattleAnimationSequence>(resource);
        if (sequence == null || sequence.FrameCount != expectedFrames) return;
        foreach (Sprite sprite in sequence.frames)
        {
            if (sprite == null || sprite.texture.width != width || sprite.texture.height != height || sprite.texture.format != TextureFormat.BC7) return;
            result.backgroundFramesChecked++;
        }
        result.backgroundSequencesChecked++;
    }

    private void VerifyBossPortraitAssets()
    {
        result.bossScaleCenterReady=true;
        Type portraitType = Type.GetType("RolePortraitSequence, WeijunGameProject", true);
        foreach (string key in new[] { "Npc_1_Female", "Npc_1_Male", "Npc_2", "Npc_3", "Npc_4", "Npc_5", "Npc_6", "Npc_7" })
        {
            Sprite preview = Resources.Load<Sprite>("UI/RolePortraitPreviews/" + key);
            if (preview != null && preview.rect.size == new Vector2(960,1024) && preview.pivot == new Vector2(480,64)) result.rolePreviewsChecked++;
            UnityEngine.Object portrait = Resources.Load("UI/RolePortraitAnimations/" + key, portraitType);
            if (portrait == null) continue;
            Sprite[] frames = (Sprite[])portraitType.GetField("frames").GetValue(portrait);
            if (frames != null && frames.Length == 107 && frames.All(frame => frame != null && frame.rect.size == new Vector2(960, 1024))) result.rolePortraitsChecked++;
        }
        foreach (string key in new[] { "BossStaffMage", "BossWhale", "BossDragon" })
        {
            BattleAnimationCatalog.Entry entry = BattleAnimationCatalog.Find(key);
            result.bossScaleCenterReady &= entry != null && entry.IsBoss && Mathf.Approximately(entry.battleScale,2f);
            if (entry == null || !entry.IsEnemy) continue;
            foreach (var animation in entry.animations)
            {
                BattleAnimationSequence clip = animation.Load();
                if (clip == null || !clip.IsValid || clip.frames.Any(frame => frame == null)) continue;
                result.bossAnimationsChecked++;
                foreach (var binding in clip.effects ?? Array.Empty<BattleEffectBinding>())
                {
                    if (binding.effect != null && binding.effect.IsValid && binding.effect.sequence.frames.All(frame => frame != null)
                        && binding.effect.frameAnchors.All(anchor => !float.IsNaN(anchor.x) && !float.IsNaN(anchor.y) && anchor.magnitude < 20f))
                        result.bossEffectsChecked++;
                    if (key == "BossWhale" && binding.beamFromCaster && binding.effect != null && binding.effect.IsValid)
                        result.whaleBeamReady = binding.sourceKeys != null && binding.sourceKeys.Length == clip.FrameCount
                            && Mathf.Approximately(binding.width, .85f) && Mathf.Approximately(binding.startFrame, 12f)
                            && binding.effect.beamTips != null && binding.effect.beamTips.Length == binding.effect.sequence.FrameCount
                            && binding.effect.beamTips.All(tip => !float.IsNaN(tip.x) && !float.IsNaN(tip.y) && tip.magnitude < 20f);
                }
            }
        }
    }

    private void VerifyBattleAudio()
    {
        foreach (AudioClip clip in Resources.LoadAll<AudioClip>("BattleAnimations/Audio/Polished20261203"))
        {
            clip.LoadAudioData();
            if (clip.samples > 0 && clip.frequency >= 44100 && clip.channels >= 1 && clip.channels <= 2
                && clip.loadState == AudioDataLoadState.Loaded) result.battleAudioClipsChecked++;
        }
        foreach (string resource in new[] {
            "BattleAnimations/Characters/Cangqi/Cangqi_NormalAttack_01/Cangqi_NormalAttack_01",
            "BattleAnimations/Characters/Swordsman/Swordsman_SkillAttack_01/Swordsman_SkillAttack_01",
            "BattleAnimations/Enemies/Whale/Whale_NormalAttack" })
        {
            BattleAnimationSequence sequence = Resources.Load<BattleAnimationSequence>(resource);
            Debug.Log("[BattleAudioProbe] " + resource + ": exists=" + (sequence != null)
                + ", frames=" + (sequence != null ? sequence.FrameCount : 0)
                + ", gain=" + (sequence != null ? sequence.audioMasterGain : 0));
            if (sequence != null && sequence.IsValid && sequence.audioMasterGain > .5f && sequence.audioMasterGain < 1.5f
                && Mathf.Abs(sequence.audioMasterGain - 1f) > .01f) result.battleAttackGainsChecked++;
        }
    }

    private void VerifyVisualAssets()
    {
        GameObject owner = new GameObject("Damage Asset Check", typeof(RectTransform));
        BattleDamageNumbers damage = owner.AddComponent<BattleDamageNumbers>();
        damage.Bind((RectTransform)owner.transform, () => true);
        MethodInfo style = typeof(BattleDamageNumbers).GetMethod("Style", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (string key in new[] { "normal", "light", "heavy", "kill", "hurt", "heal", "physical", "fire", "water", "wood", "earth", "light_attr", "dark", "poison" })
        {
            IDictionary glyphs = (IDictionary)style.Invoke(damage, new object[] { key });
            bool valid = glyphs.Count == 12;
            foreach (object glyph in glyphs.Values)
                foreach (string layer in new[] { "back", "face" })
                {
                    Sprite sprite = (Sprite)glyph.GetType().GetField(layer).GetValue(glyph);
                    valid &= sprite != null && sprite.rect.xMax <= sprite.texture.width && sprite.rect.yMax <= sprite.texture.height;
                }
            if (valid) result.damageStylesChecked++;
        }
        Destroy(owner);
        MethodInfo resolve = Type.GetType("RoleFragmentArt, WeijunGameProject", true).GetMethod("Resolve");
        string[] codes = { "unknown", "field_steward", "workshop_foreman", "master_manager", "chief_manager", "yanheng", "shuoying", "lingke" };
        string[] qualities = { "NORMAL", "FINE", "EXCELLENT", "EPIC", "LEGENDARY" };
        for (int tier = 0; tier < qualities.Length; tier++)
            for (int index = 0; index < codes.Length; index++)
            {
                Sprite sprite = (Sprite)resolve.Invoke(null, new object[] { "npc_fragment_" + codes[index], "", "", null, null, null, qualities[tier] });
                if (sprite != null && Mathf.Abs(sprite.rect.x / sprite.texture.width - index / 8f) < .0001f
                    && Mathf.Abs(sprite.rect.y / sprite.texture.height - (4 - tier) / 5f) < .0001f
                    && Mathf.Abs(sprite.rect.width / sprite.texture.width - 1f / 8f) < .0001f)
                    result.fragmentSpritesChecked++;
            }
        Shader shader = Resources.Load<Shader>("LandMotion/LandImage");
        Sprite scene = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * .5f);
        foreach (string name in new[] { "Grassland", "Forest", "Ocean", "Mountain", "Volcano", "Snowfield" })
        {
            LandSceneAnimation clip = Resources.Load<LandSceneAnimation>("LandMotion/Clips/" + name);
            if (clip == null || !clip.IsValid || shader == null) continue;
            Material material = new Material(shader);
            clip.Apply(material, scene);
            Vector4 cell = material.GetVector("_AnimationCell");
            if (Mathf.Abs(cell.x * clip.columns - clip.atlas.width) < .01f
                && Mathf.Abs(cell.y * clip.rows - clip.atlas.height) < .01f) result.landAnimationsChecked++;
            Destroy(material);
        }
        Destroy(scene);
    }

    private bool CaptureLogin()
    {
        Camera captureCamera = new GameObject("Release Capture Camera").AddComponent<Camera>();
        captureCamera.enabled = false;
        captureCamera.orthographic = true;
        captureCamera.clearFlags = CameraClearFlags.SolidColor;
        captureCamera.backgroundColor = Color.black;
        captureCamera.transform.position = new Vector3(0f, 0f, -10f);
        captureCamera.nearClipPlane = .1f;
        captureCamera.farClipPlane = 100f;
        RenderTexture target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        target.Create();
        captureCamera.targetTexture = target;
        foreach (Canvas canvas in FindObjectsOfType<Canvas>().Where(canvas => canvas.isRootCanvas))
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = captureCamera;
            canvas.planeDistance = 10f;
        }
        Canvas.ForceUpdateCanvases();
        captureCamera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D screenshot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        screenshot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        screenshot.Apply();
        File.WriteAllBytes(Path.Combine(output, "login-preview.png"), screenshot.EncodeToPNG());
        Color32[] pixels = screenshot.GetPixels32();
        bool hasContent = pixels.Any(pixel => pixel.r > 40 || pixel.g > 40 || pixel.b > 40)
            && pixels.Any(pixel => Mathf.Abs(pixel.r - pixels[0].r) + Mathf.Abs(pixel.g - pixels[0].g)
                + Mathf.Abs(pixel.b - pixels[0].b) > 60);
        RenderTexture.active = previous;
        captureCamera.targetTexture = null;
        Destroy(screenshot);
        target.Release();
        Destroy(target);
        Destroy(captureCamera.gameObject);
        return hasContent;
    }
}
