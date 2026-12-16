using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WindowsServerBuild
{
    [Serializable]
    private sealed class Profile
    {
        public string outputDirectory;
        public string apiBaseUrl;
        public string webSocketUrl;
        public bool summonSkipChecks;
        public bool roleSkillChecks;
        public bool buildingProductionChecks;
        public bool landPanelLayoutChecks;
        public bool productionProgressChecks;
        public bool panelButtonAudioChecks;
        public bool summonPityChecks;
        public bool roleEquipmentChecks;
        public bool rewardContractChecks;
        public bool stageRewardPreviewChecks;
        public bool profileEquipmentMoyuanChecks;
        public bool onboardingFeatureFlowChecks;
        public bool onboardingPacingChecks;
        public bool battleRoundChecks;
        public bool settlementGuidePolishChecks;
        public bool onboardingV198Checks;
    }

    [Serializable]
    private sealed class Report
    {
        public string result;
        public long bytes;
        public double seconds;
        public string apiBaseUrl;
        public string webSocketUrl;
        public string[] scenes;
        public Entry[] largestAssets;
    }

    [Serializable]
    private sealed class Entry
    {
        public string path;
        public long bytes;
    }

    [Serializable] private sealed class AudioCalibration { public AttackCalibration[] attacks; }
    [Serializable] private sealed class AttackCalibration { public string sequence; public float masterGain; }
    [Serializable] private sealed class ValidationResult { public bool passed; }
    [Serializable] private sealed class SourceRecord { public string path; public string sha256; }
    [Serializable] private sealed class Sources { public SourceRecord[] files; }

    public static void RepairButtonAudio()
    {
        const string path = "Assets/_Project/Resources/Audio/UI/ButtonClick.wav";
        var importer = (AudioImporter)AssetImporter.GetAtPath(path);
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.compressionFormat = AudioCompressionFormat.PCM;
        settings.quality = 1f;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        settings.preloadAudioData = true;
        importer.defaultSampleSettings = settings;
        importer.SaveAndReimport();
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        if (clip == null || !clip.LoadAudioData() || clip.channels != 1 || clip.length < .7f || clip.length > .8f)
            throw new BuildFailedException("Button audio failed to import");
        Debug.Log("[WindowsRelease] Button audio imported successfully: " + clip.samples + " samples");
    }

    public static void PrepareValidatedAudio()
    {
        if (!File.Exists("ProjectSettings/WindowsRelease.json"))
            throw new BuildFailedException("Isolated Windows release project required.");
        int changed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) continue;
            bool button = IsButtonAudio(path);
            var settings = importer.defaultSampleSettings;
            var format = button ? AudioCompressionFormat.PCM : AudioCompressionFormat.Vorbis;
            var load = button ? AudioClipLoadType.DecompressOnLoad : path.Contains("BackgroundMusic/")
                ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
            float quality = button ? 1f : (path.Contains("/Polished20261203/") || path.Contains("/Protagonists20261209/")) ? .85f : .65f;
            if (settings.compressionFormat == format && settings.loadType == load && Mathf.Approximately(settings.quality, quality)) continue;
            settings.compressionFormat = format;
            settings.loadType = load;
            settings.quality = quality;
            if (button) settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null || clip.samples <= 0) throw new BuildFailedException("Prepared audio failed to import: " + path);
            changed++;
        }
        Debug.Log("[WindowsRelease] Restored release compression on " + changed + " changed audio imports.");
    }

    public static void BuildValidated()
    {
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        string release = Path.GetDirectoryName(profile.outputDirectory);
        if (profile.onboardingV198Checks && !JsonUtility.FromJson<ValidationResult>(
            File.ReadAllText(Path.Combine(release, "Checks/onboarding-v198-check.json"))).passed)
            throw new BuildFailedException("V198 onboarding contract and safe-exit checks required.");
        if (profile.settlementGuidePolishChecks && !JsonUtility.FromJson<ValidationResult>(
            File.ReadAllText(Path.Combine(release, "Checks/settlement-guide-polish-check.json"))).passed)
            throw new BuildFailedException("Settlement size and notification badge checks required.");
        if (profile.battleRoundChecks && !JsonUtility.FromJson<ValidationResult>(
            File.ReadAllText(Path.Combine(release, "Checks/battle-round-check.json"))).passed)
            throw new BuildFailedException("Round title validation required.");
        if (profile.onboardingPacingChecks && !JsonUtility.FromJson<ValidationResult>(
            File.ReadAllText(Path.Combine(release, "Checks/onboarding-pacing-check.json"))).passed)
            throw new BuildFailedException("Onboarding pacing validation required.");
        if (profile.onboardingFeatureFlowChecks)
            foreach (string name in new[] { "guide-target-access-check", "onboarding-flow-check", "supply-guide-check", "land-panel-layout-check", "onboarding-battle-check" })
            {
                string report = Path.Combine(release, "Checks", name + ".json");
                if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                    throw new BuildFailedException("Onboarding feature-flow validation required: " + name);
            }
        if (profile.profileEquipmentMoyuanChecks)
        {
            foreach (string name in new[] { "profile-equipment-moyuan-check", "protagonist-animation-check", "protagonist-audio-check" })
            {
                string report = Path.Combine(release, "Checks", name + ".json");
                if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                    throw new BuildFailedException("Protagonist release validation required: " + name);
            }
        }
        if (profile.stageRewardPreviewChecks)
        {
            string report = Path.Combine(release, "Checks", "stage-reward-preview-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Stage reward columns, icons, badges and scrolling must pass before building");
        }
        if (profile.rewardContractChecks)
        {
            string report = Path.Combine(release, "Checks", "reward-contract-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Reward contract and responsive panel checks must pass before building");
        }
        if (profile.roleEquipmentChecks)
        {
            foreach (string name in new[] { "role-equipment-check", "role-portrait-placement-check" })
            {
                string report = Path.Combine(release, "Checks", name + ".json");
                if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                    throw new BuildFailedException("Role portrait sizing and equipment presentation checks must pass before building");
            }
        }
        if (profile.summonPityChecks)
        {
            string report = Path.Combine(release, "Checks", "summon-pity-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed
                || !File.ReadAllText(Path.Combine(release, "Checks", "card-draw-recovery.log")).Contains("Card draw recovery checks passed:"))
                throw new BuildFailedException("Summon pity display and draw recovery checks must pass before building");
        }
        if (profile.panelButtonAudioChecks)
        {
            foreach (string name in new[] { "button-audio-routing", "panel-button-audio-signal" })
            {
                string report = Path.Combine(release, "Checks", name + ".json");
                if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                    throw new BuildFailedException("Panel button audio routing and loudness checks must pass before building");
            }
        }
        if (profile.productionProgressChecks)
        {
            string report = Path.Combine(release, "Checks", "production-progress-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Production work-clock and merged panel checks must pass before building");
        }
        if (profile.landPanelLayoutChecks)
        {
            string report = Path.Combine(release, "Checks", "land-panel-layout-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Land panel layout and external button checks must pass before building");
        }
        if (profile.buildingProductionChecks)
        {
            string report = Path.Combine(release, "Checks", "building-production-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Building production, resident portrait and bonus checks must pass before building");
        }
        if (profile.roleSkillChecks)
        {
            string report = Path.Combine(release, "Checks", "role-skills-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Role skill layout, server descriptions and modal checks must pass before building");
        }
        if (profile.summonSkipChecks)
        {
            string report = Path.Combine(release, "Checks", "summon-skip-check.json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Summon skip playback and pointer checks must pass before building");
        }
        foreach (string name in new[] { "battle-speed-check", "battle-audio-runtime", "button-audio-check", "summon-boss-check", "onboarding-battle-check", "visual-check", "background-check" })
        {
            string report = Path.Combine(release, "Checks", name + ".json");
            if (!File.Exists(report) || !JsonUtility.FromJson<ValidationResult>(File.ReadAllText(report)).passed)
                throw new BuildFailedException("Validated build requires successful current report: " + name);
        }
        var sources = JsonUtility.FromJson<Sources>("{\"files\":" + File.ReadAllText(Path.Combine(release, "source-snapshot.json")) + "}");
        string sourceRoot = Path.GetFullPath(Path.Combine(release, "../../.."));
        using (var sha = SHA256.Create())
            foreach (var source in sources.files)
            {
                string actual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(source.path))).Replace("-", "").ToLowerInvariant();
                if (actual == source.sha256) continue;
                string filename = Path.GetFileName(source.path);
                if (filename != "ApiRuntimeConfig.cs" && filename != "BackendApiClient.cs")
                    throw new BuildFailedException("Source changed since validation: " + source.path);
                string original = Path.Combine(sourceRoot, source.path);
                string originalHash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(original))).Replace("-", "").ToLowerInvariant();
                byte[] expected = new UTF8Encoding(false).GetBytes(File.ReadAllText(original).Replace("http://192.168.1.186:8080/api", profile.apiBaseUrl));
                if (originalHash != source.sha256 || !File.ReadAllBytes(source.path).SequenceEqual(expected))
                    throw new BuildFailedException("Unexpected server endpoint source transformation: " + source.path);
            }
        string definitions = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone);
        if (!definitions.Contains("BOOKDREAM_DIRECT_PC") || !definitions.Contains("DISABLESTEAMWORKS") || GameContent.Enabled)
            throw new BuildFailedException("Validated build requires direct PC defines and local assets");
        Type api = Type.GetType("ApiRuntimeConfig, WeijunGameProject", true);
        object[] baseArgs = { null, null }, socketArgs = { null, null };
        if (!(bool)api.GetMethod("TryGetBaseUrl").Invoke(null, baseArgs) || (string)baseArgs[0] != profile.apiBaseUrl
            || !(bool)api.GetMethod("TryBuildRealtimeUrl").Invoke(null, socketArgs) || (string)socketArgs[0] != profile.webSocketUrl)
            throw new BuildFailedException("Validated build endpoints differ from release profile");
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) continue;
            bool button = IsButtonAudio(path);
            var settings = importer.defaultSampleSettings;
            if (settings.compressionFormat != (button ? AudioCompressionFormat.PCM : AudioCompressionFormat.Vorbis)
                || settings.loadType != (button ? AudioClipLoadType.DecompressOnLoad : path.Contains("BackgroundMusic/") ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory)
                || !Mathf.Approximately(settings.quality, button ? 1f : (path.Contains("/Polished20261203/") || path.Contains("/Protagonists20261209/")) ? .85f : .65f))
                throw new BuildFailedException("Prepared audio settings differ: " + path);
        }
        if (Resources.Load<AudioClip>(UiButtonAudio.ClipPath) == null)
            throw new BuildFailedException("Button audio must be imported successfully before building");
        Debug.Log("[WindowsRelease] Current reports, source hashes, endpoints and audio settings verified before fresh-process build.");
        BuildPlayer(profile, Path.GetFullPath(profile.outputDirectory));
    }

    public static void Build()
    {
        if (!File.Exists("ProjectSettings/WindowsRelease.json")) throw new BuildFailedException("Isolated Windows release project required.");
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json"));
        string output = Path.GetFullPath(profile.outputDirectory);
        Directory.CreateDirectory(output);
        PlayerSettings.companyName = "ShuYuMengXing";
        PlayerSettings.productName = "书屿梦行";
        PlayerSettings.defaultIsNativeResolution = false;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone, ManagedStrippingLevel.Low);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });
        string definitions = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone);
        if (!definitions.Contains("BOOKDREAM_DIRECT_PC") || !definitions.Contains("DISABLESTEAMWORKS"))
            throw new BuildFailedException("Direct PC distribution defines are missing.");
        ProjectStartupPolicy.ValidateStartup();
        Type api = Type.GetType("ApiRuntimeConfig, WeijunGameProject", true);
        object[] baseArgs = { null, null };
        object[] socketArgs = { null, null };
        if (!(bool)api.GetMethod("TryGetBaseUrl").Invoke(null, baseArgs) || (string)baseArgs[0] != profile.apiBaseUrl)
            throw new BuildFailedException("Unexpected API endpoint: " + baseArgs[0]);
        if (!(bool)api.GetMethod("TryBuildRealtimeUrl").Invoke(null, socketArgs) || (string)socketArgs[0] != profile.webSocketUrl)
            throw new BuildFailedException("Unexpected WebSocket endpoint: " + socketArgs[0]);
        Type channels = Type.GetType("ClientChannelAccess, WeijunGameProject", true);
        if ((bool)channels.GetProperty("RequiresChannelDirectory").GetValue(null))
            throw new BuildFailedException("Direct PC build unexpectedly requires Steam channel discovery.");
        if (GameContent.Enabled) throw new BuildFailedException("PC assets must be local; WebGL bundles cannot be used on Windows.");
        string audioAudit = Path.Combine(Path.GetDirectoryName(output), "audio-polish.json");
        if (File.Exists(audioAudit))
        {
            var calibration = JsonUtility.FromJson<AudioCalibration>(File.ReadAllText(audioAudit));
            foreach (var attack in calibration.attacks ?? Array.Empty<AttackCalibration>())
            {
                var sequence = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(attack.sequence);
                if (sequence == null || Mathf.Abs(sequence.audioMasterGain - attack.masterGain) >= .00001f)
                    throw new BuildFailedException("Serialized battle gain differs from the audio audit: " + attack.sequence);
            }
        }
        var backgroundTextures = ValidatePcBackgrounds.TexturePaths();
        var enemyTextures = new System.Collections.Generic.HashSet<string>();
        foreach (string sequenceGuid in AssetDatabase.FindAssets("t:BattleAnimationSequence", new[] { "Assets/_Project/Resources/BattleAnimations/Enemies" }))
        {
            BattleAnimationSequence sequence = AssetDatabase.LoadAssetAtPath<BattleAnimationSequence>(AssetDatabase.GUIDToAssetPath(sequenceGuid));
            foreach (Sprite frame in sequence.frames ?? Array.Empty<Sprite>())
                if (frame != null) enemyTextures.Add(AssetDatabase.GetAssetPath(frame));
        }
        var portraitTextures = new System.Collections.Generic.HashSet<string>();
        var moyuanTextures = new System.Collections.Generic.HashSet<string>();
        if (AssetDatabase.IsValidFolder("Assets/_Project/Resources/BattleAnimations/Characters/Moyuan"))
            foreach (string sequenceGuid in AssetDatabase.FindAssets("t:BattleAnimationSequence", new[] { "Assets/_Project/Resources/BattleAnimations/Characters/Moyuan", "Assets/_Project/Resources/BattleAnimations/Characters/Xiazhi" }))
                foreach (string dependency in AssetDatabase.GetDependencies(AssetDatabase.GUIDToAssetPath(sequenceGuid), true))
                    if (AssetImporter.GetAtPath(dependency) is TextureImporter) moyuanTextures.Add(dependency);
        foreach (string sequenceGuid in AssetDatabase.FindAssets("t:RolePortraitSequence", new[] { "Assets/_Project/Resources/UI/RolePortraitAnimations" }))
            foreach (string dependency in AssetDatabase.GetDependencies(AssetDatabase.GUIDToAssetPath(sequenceGuid), true))
                if (AssetImporter.GetAtPath(dependency) is TextureImporter) portraitTextures.Add(dependency);
        if (backgroundTextures.Count < 959) throw new BuildFailedException("Full-screen background frame dependencies are missing: " + backgroundTextures.Count);
        int textures = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings("Standalone");
            if (!platform.overridden) continue;
            if (importer.isReadable && platform.format != TextureImporterFormat.RGBA32)
                throw new BuildFailedException("Readable alpha hit texture must remain uncompressed: " + path);
            if (!importer.isReadable && platform.format != TextureImporterFormat.DXT5Crunched
                && !((enemyTextures.Contains(path) || portraitTextures.Contains(path) || moyuanTextures.Contains(path) || backgroundTextures.Contains(path)) && platform.format == TextureImporterFormat.BC7))
                throw new BuildFailedException("Unexpected PC texture format: " + platform.format + ": " + path);
            if (path.Contains("/LandMotion/Clips/") || path.Contains("/BattleUI/DamageNumbers/")
                || path.EndsWith("/SummonBook/RoleFragmentIcons.png", StringComparison.Ordinal)
                || path.EndsWith("/SummonBook/MoyuanFragmentIcons.png", StringComparison.Ordinal)
                || backgroundTextures.Contains(path) || enemyTextures.Contains(path) || portraitTextures.Contains(path) || moyuanTextures.Contains(path))
            {
                importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null || texture.width != sourceWidth || texture.height != sourceHeight)
                    throw new BuildFailedException("Runtime atlas and full-screen background dimensions must be preserved: " + path);
            }
            textures++;
        }
        int audioCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is AudioImporter importer)) continue;
            AudioImporterSampleSettings sample = importer.defaultSampleSettings;
            bool buttonClick = IsButtonAudio(path);
            sample.compressionFormat = buttonClick ? AudioCompressionFormat.PCM : AudioCompressionFormat.Vorbis;
            sample.quality = buttonClick ? 1f : (path.Contains("/Polished20261203/") || path.Contains("/Protagonists20261209/")) ? .85f : .65f;
            sample.loadType = buttonClick ? AudioClipLoadType.DecompressOnLoad
                : path.Contains("BackgroundMusic/") ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
            importer.defaultSampleSettings = sample;
            importer.SaveAndReimport();
            audioCount++;
        }
        Debug.Log("[WindowsRelease] Optimized textures=" + textures + ", audio=" + audioCount);
        AssetDatabase.SaveAssets();
        BuildPlayer(profile, output);
    }

    private static bool IsButtonAudio(string path) => path.EndsWith("/Audio/UI/ButtonClick.wav", StringComparison.Ordinal)
        || path.EndsWith("/Audio/UI/ButtonClickPanel.wav", StringComparison.Ordinal);

    private static void BuildPlayer(Profile profile, string output)
    {
        Directory.CreateDirectory(output);
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        BuildReport build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Path.Combine(output, "ShuYuMengXing.exe"),
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.CompressWithLz4HC | BuildOptions.DetailedBuildReport
        });
        var report = new Report
        {
            result = build.summary.result.ToString(),
            bytes = (long)build.summary.totalSize,
            seconds = build.summary.totalTime.TotalSeconds,
            apiBaseUrl = profile.apiBaseUrl,
            webSocketUrl = profile.webSocketUrl,
            scenes = scenes,
            largestAssets = build.packedAssets.SelectMany(pack => pack.contents).GroupBy(asset => asset.sourceAssetPath)
                .Select(group => new Entry { path = group.Key, bytes = group.Sum(asset => (long)asset.packedSize) })
                .OrderByDescending(entry => entry.bytes).Take(50).ToArray()
        };
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(output), "build-report.json"), JsonUtility.ToJson(report, true));
        if (build.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Windows build failed.");
        Debug.Log("[WindowsRelease] PASS " + report.bytes + " bytes; " + report.apiBaseUrl + "; " + report.webSocketUrl);
    }
}
