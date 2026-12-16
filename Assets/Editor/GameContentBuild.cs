using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class GameContentBuild
{
    [Serializable]
    public sealed class Profile
    {
        public string contentVersion;
        public string cdnBaseUrl;
        public string outputDirectory;
        public long targetBytes = 27000000;
        public long limitBytes = 30000000;
        public int textureMaxSize = 1024;
        public int animationMaxSize = 512;
        public int resourceIconMaxSize = 512;
        public int mobileSpriteMaxSize = 1024;
        public int mobileBackgroundMaxSize = 2048;
        public bool buildPlayer = true;
    }

    [Serializable]
    public sealed class ReleaseReport
    {
        public string contentVersion;
        public string platform = "WebGL";
        public string status;
        public bool endpointConfigured;
        public bool withinTarget;
        public bool withinLimit;
        public long targetBytes;
        public long limitBytes;
        public long playerBytes;
        public long remoteBytes;
        public int resources;
        public int bundleCount;
        public string[] remainingLocalResources;
        public PackedEntry[] largestPackedAssets;
    }

    [Serializable]
    public sealed class PackedEntry
    {
        public string path;
        public long packedBytes;
    }

    private sealed class Root
    {
        public string path;
        public string key;
        public string group;
        public string kind;
        public string bundle;
        public bool scene;
    }

    private static string[] remoteSpritePaths = Array.Empty<string>();

    [MenuItem("Tools/Content/Write Dependency Audit")]
    public static void Audit()
    {
        string[] resources = AssetDatabase.GetAllAssetPaths().Where(IsResource).ToArray();
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        var output = new StringBuilder("path\tsourceBytes\tdependencySourceBytes\tbootstrap\n");
        foreach (string path in resources.Concat(scenes))
        {
            long size = File.Exists(path) ? new FileInfo(path).Length : 0;
            long dependencies = AssetDatabase.GetDependencies(path, true).Where(File.Exists).Sum(dependency => new FileInfo(dependency).Length);
            output.AppendLine(path + "\t" + size + "\t" + dependencies + "\t" + IsBootstrap(path));
        }
        Directory.CreateDirectory("Builds/Content");
        File.WriteAllText("Builds/Content/dependencies.tsv", output.ToString(), new UTF8Encoding(false));
        Debug.Log("[GameContent] Wrote Builds/Content/dependencies.tsv (source sizes, not upload sizes).");
    }

    public static void BuildRelease()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("Use Tools/content/prepare_release.py; content builds only modify an isolated staging copy.");
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/ContentStaging.json"));
        if (profile == null || !GameContentCatalog.SafePath(profile.contentVersion) || profile.contentVersion.Contains("/"))
            throw new BuildFailedException("Invalid content version.");
        if (profile.limitBytes <= 0 || profile.targetBytes <= 0 || profile.targetBytes > profile.limitBytes)
            throw new BuildFailedException("Invalid upload size budget.");
        string output = Path.GetFullPath(profile.outputDirectory);
        Directory.CreateDirectory(output);
        if (File.Exists(Path.Combine(output, "release-report.json")))
            throw new BuildFailedException("Release version already exists. Use a new contentVersion and a fresh staging copy.");
        var report = new ReleaseReport
        {
            contentVersion = profile.contentVersion,
            targetBytes = profile.targetBytes,
            limitBytes = profile.limitBytes,
            endpointConfigured = ValidEndpoint(profile.cdnBaseUrl),
            status = "building"
        };
        try
        {
            ProjectStartupPolicy.ValidateStartup();
            Type registryBuilder = Type.GetType("ProjectSpriteRegistryBuilder, WeijunGameProject.Editor", true);
            registryBuilder.GetMethod("Rebuild", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Invoke(null, null);
            remoteSpritePaths = (string[])registryBuilder.GetMethod("PrepareRemoteEntries").Invoke(null, null);
            OptimizeImports(profile);
            List<Root> roots = CollectRoots();
            string working = Path.Combine(output, "bundle-build");
            string cdn = Path.Combine(output, "cdn");
            Directory.CreateDirectory(working);
            Directory.CreateDirectory(cdn);
            AssetBundleBuild[] builds = MakeBundles(roots);
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(working, builds,
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.WebGL);
            if (manifest == null) throw new BuildFailedException("AssetBundle build failed.");
            AssetBundleBuild[] splitBuilds = SplitOversizedBundles(builds, roots, working);
            if (splitBuilds != null)
            {
                manifest = BuildPipeline.BuildAssetBundles(working, splitBuilds,
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.WebGL);
                if (manifest == null) throw new BuildFailedException("Split AssetBundle build failed.");
            }
            foreach (string bundle in manifest.GetAllAssetBundles())
                if (new FileInfo(Path.Combine(working, bundle)).Length > 90000000)
                    throw new BuildFailedException("Bundle exceeds the 90 MB download safety budget: " + bundle);
            GameContentCatalog catalog = CreateCatalog(roots, manifest, working, cdn, profile.contentVersion);
            catalog.Validate();
            string catalogJson = JsonUtility.ToJson(catalog, true);
            File.WriteAllText(Path.Combine(cdn, "catalog.json"), catalogJson, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(cdn, "catalog.sha256"), Sha256(Path.Combine(cdn, "catalog.json")), new UTF8Encoding(false));
            report.remoteBytes = catalog.bundles.Sum(bundle => bundle.size);
            report.resources = catalog.assets.Length;
            report.bundleCount = catalog.bundles.Length;
            Directory.CreateDirectory("Assets/ContentBootstrap/Resources");
            WriteLinkerPreservation(roots);
            MoveRemoteResources(roots);
            File.WriteAllText("Assets/ContentBootstrap/Resources/GameContentCatalog.json", catalogJson, new UTF8Encoding(false));
            File.WriteAllText("Assets/ContentBootstrap/Resources/GameContentSettings.json", JsonUtility.ToJson(new GameContentSettings
            {
                enabled = true,
                baseUrl = profile.cdnBaseUrl,
                timeoutSeconds = 30,
                retries = 2,
                maxLoadedBundles = 16
            }, true), new UTF8Encoding(false));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            report.remainingLocalResources = AssetDatabase.GetAllAssetPaths().Where(IsResource).ToArray();
            if (profile.buildPlayer)
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                PlayerSettings.WebGL.nameFilesAsHashes = true;
                PlayerSettings.WebGL.decompressionFallback = false;
                PlayerSettings.stripEngineCode = true;
                PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Low);
                BuildReport player = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ProjectStartupPolicy.LaunchScenePath },
                    locationPathName = Path.Combine(output, "player"),
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = BuildOptions.DetailedBuildReport
                });
                report.status = player.summary.result.ToString();
                report.largestPackedAssets = player.packedAssets.SelectMany(pack => pack.contents)
                    .GroupBy(asset => asset.sourceAssetPath)
                    .Select(group => new PackedEntry { path = group.Key, packedBytes = group.Sum(asset => (long)asset.packedSize) })
                    .OrderByDescending(asset => asset.packedBytes).Take(80).ToArray();
                if (player.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException("WebGL player build failed; see Unity log.");
                WriteExternalConfig(Path.Combine(output, "player"), profile.cdnBaseUrl);
                report.playerBytes = Directory.GetFiles(Path.Combine(output, "player"), "*", SearchOption.AllDirectories)
                    .Sum(path => new FileInfo(path).Length);
                report.withinTarget = report.playerBytes <= profile.targetBytes;
                report.withinLimit = report.playerBytes <= profile.limitBytes;
                if (!report.withinLimit) throw new BuildFailedException("WebGL player exceeds upload size limit: " + report.playerBytes);
            }
            else report.status = "BundlesOnly";
        }
        catch (Exception exception)
        {
            report.status = "Failed: " + exception.Message;
            throw;
        }
        finally
        {
            File.WriteAllText(Path.Combine(output, "release-report.json"), JsonUtility.ToJson(report, true), new UTF8Encoding(false));
        }
    }

    private static bool ValidEndpoint(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri uri) && uri.Scheme == "https"
            && !uri.Host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment) && string.IsNullOrEmpty(uri.UserInfo);
    }

    private static bool IsResource(string path)
    {
        return path.StartsWith("Assets/", StringComparison.Ordinal) && path.Contains("/Resources/")
            && !path.Contains("/Editor/") && !AssetDatabase.IsValidFolder(path)
            && !new[] { ".cs", ".asmdef", ".meta", ".md", ".cginc", ".hlsl", ".glslinc" }.Contains(Path.GetExtension(path).ToLowerInvariant());
    }

    private static string Key(string path)
    {
        string key = path.Substring(path.LastIndexOf("/Resources/", StringComparison.Ordinal) + 11);
        return key.Substring(0, key.Length - Path.GetExtension(key).Length);
    }

    private static bool IsBootstrap(string path)
    {
        if (path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.StartsWith("Assets/TextMesh Pro/Resources/", StringComparison.Ordinal)) return true;
        string key = Key(path);
        return key == "ApiConfig" || key == "GameContentSettings" || key == "GameContentCatalog" || key == "ContentLoadingTheme"
            || key == "Audio/UI/ButtonClick" || key == "Audio/UI/ButtonClickPanel"
            || key == "UI/SourceHanSansSC-Normal SDF" || key == "Avatars/avatar_001"
            || key == "IdleAdventureUI/RoundedPanel" || key == "IdleAdventureUI/Afk/Panel"
            || key == "IdleAdventureUI/Afk/ButtonPrimary" || key == "IdleAdventureUI/Afk/ButtonSecondary"
            || key == "UI/ApprovedUi/Controls/ConsentBox" || key == "UI/ApprovedUi/Controls/Checkmark"
            || key == "UI/ApprovedUi/Controls/05_close"
            || key.StartsWith("UI/LoginAgreement/", StringComparison.Ordinal)
            || key.StartsWith("UI/Login/", StringComparison.Ordinal);
    }

    private static string Group(string key)
    {
        if (key.StartsWith("Audio/BackgroundMusic/", StringComparison.Ordinal)) return "audio";
        if (key.StartsWith("UI/SummonBook/Reveal/", StringComparison.Ordinal)) return "summon";
        if (key.StartsWith("Battle", StringComparison.Ordinal) || key.StartsWith("IdleAdventure/Backgrounds/", StringComparison.Ordinal)
            || key == "IdleAdventureBackground" || key == "IdleAdventureCharacter"
            || key.StartsWith("IdleAdventureEnemy", StringComparison.Ordinal) || key.StartsWith("UI/BattleBookHud/", StringComparison.Ordinal)) return "battle";
        if (key.StartsWith("Land", StringComparison.Ordinal) || key.StartsWith("Simulation", StringComparison.Ordinal)) return "land";
        return "home";
    }

    private static List<Root> CollectRoots()
    {
        var roots = new List<Root>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in AssetDatabase.GetAllAssetPaths().Where(IsResource).OrderBy(path => path, StringComparer.Ordinal))
        {
            string key = Key(path);
            if (IsBootstrap(path)) continue;
            string kind = AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(TextAsset) ? "text" : "object";
            if (!keys.Add(key + "|" + kind))
            {
                Debug.LogWarning("[GameContent] Duplicate key uses the first canonical Assets/Resources entry: " + path);
                continue;
            }
            string group = Group(key);
            string partition = group == "battle" || group == "audio" || group == "summon" ? key : Path.GetDirectoryName(key);
            roots.Add(new Root { path = path, key = key, kind = kind, group = group, bundle = group + "_" + Hash(partition ?? key) });
        }
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes.Where(scene => scene.enabled && scene.path != ProjectStartupPolicy.LaunchScenePath))
            roots.Add(new Root { path = scene.path, key = Path.GetFileNameWithoutExtension(scene.path), scene = true, bundle = "scene_" + Hash(scene.path) });
        foreach (string path in remoteSpritePaths.Distinct(StringComparer.Ordinal))
        {
            string relative = path.Substring("Assets/".Length);
            string key = "ProjectSprites/" + relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
            roots.Add(new Root { path = path, key = key, kind = "object", group = "home", bundle = "sprites_" + Hash(Path.GetDirectoryName(path)) });
        }
        return roots;
    }

    private static AssetBundleBuild[] MakeBundles(List<Root> roots)
    {
        var owners = roots.ToDictionary(root => root.path, root => root.bundle, StringComparer.Ordinal);
        var consumers = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (Root root in roots)
        {
            foreach (string dependency in AssetDatabase.GetDependencies(root.path, true))
            {
                if (owners.ContainsKey(dependency) || !File.Exists(dependency)) continue;
                Type type = AssetDatabase.GetMainAssetTypeAtPath(dependency);
                if (type == typeof(MonoScript) || dependency.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                if (new[] { ".cginc", ".hlsl", ".glslinc" }.Contains(Path.GetExtension(dependency).ToLowerInvariant())) continue;
                if (!consumers.TryGetValue(dependency, out HashSet<string> uses)) consumers.Add(dependency, uses = new HashSet<string>());
                uses.Add(root.bundle);
            }
        }
        foreach (var consumer in consumers)
        {
            string owner = consumer.Value.Count == 1 ? consumer.Value.First() : "shared_" + Hash(string.Join("|", consumer.Value.OrderBy(value => value, StringComparer.Ordinal)));
            if (owner.StartsWith("scene_", StringComparison.Ordinal)) owner = "scene_assets_" + owner.Substring(6);
            owners.Add(consumer.Key, owner);
        }
        var addresses = roots.Where(root => !root.scene).ToDictionary(root => root.path, root => root.path);
        return owners.GroupBy(owner => owner.Value).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group =>
        {
            string[] paths = group.Select(owner => owner.Key).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            return new AssetBundleBuild
            {
                assetBundleName = group.Key,
                assetNames = paths,
                addressableNames = group.Key.StartsWith("scene_", StringComparison.Ordinal) && !group.Key.StartsWith("scene_assets_", StringComparison.Ordinal)
                    ? null : paths.Select(path => addresses.TryGetValue(path, out string address) ? address : path).ToArray()
            };
        }).ToArray();
    }

    private static AssetBundleBuild[] SplitOversizedBundles(AssetBundleBuild[] builds, List<Root> roots, string working)
    {
        var oversized = new HashSet<string>(builds.Where(build => new FileInfo(Path.Combine(working, build.assetBundleName)).Length > 90000000)
            .Select(build => build.assetBundleName), StringComparer.Ordinal);
        if (oversized.Count == 0) return null;
        var result = new List<AssetBundleBuild>();
        var rootsByPath = roots.ToDictionary(root => root.path, StringComparer.Ordinal);
        foreach (AssetBundleBuild build in builds)
        {
            if (!oversized.Contains(build.assetBundleName))
            {
                result.Add(build);
                continue;
            }
            Debug.Log("[GameContent] Splitting oversized download: " + build.assetBundleName);
            for (int index = 0; index < build.assetNames.Length; index++)
            {
                string path = build.assetNames[index];
                string name = "split_" + Hash(path);
                if (rootsByPath.TryGetValue(path, out Root root)) root.bundle = name;
                result.Add(new AssetBundleBuild
                {
                    assetBundleName = name,
                    assetNames = new[] { path },
                    addressableNames = build.addressableNames == null ? null : new[] { build.addressableNames[index] }
                });
            }
        }
        return result.ToArray();
    }

    private static GameContentCatalog CreateCatalog(List<Root> roots, AssetBundleManifest manifest, string working, string cdn, string version)
    {
        var catalog = new GameContentCatalog { contentVersion = version, platform = "WebGL" };
        catalog.bundles = manifest.GetAllAssetBundles().OrderBy(name => name, StringComparer.Ordinal).Select(name =>
        {
            string path = Path.Combine(working, name);
            string sha = Sha256(path);
            string file = name + "_" + sha + ".bundle";
            File.Copy(path, Path.Combine(cdn, file), false);
            if (!BuildPipeline.GetCRCForAssetBundle(path, out uint crc)) throw new BuildFailedException("CRC unavailable: " + name);
            return new ContentBundle { name = name, file = file, hash = manifest.GetAssetBundleHash(name).ToString(), sha256 = sha,
                crc = crc, size = new FileInfo(path).Length, dependencies = manifest.GetAllDependencies(name) };
        }).ToArray();
        catalog.assets = roots.Where(root => !root.scene).Select(root => new ContentAsset
        { key = root.key, kind = root.kind, address = root.path, bundle = root.bundle, group = root.group }).ToArray();
        catalog.scenes = roots.Where(root => root.scene).Select(root => new ContentScene
        {
            name = root.key, path = root.path, bundle = root.bundle,
            preloadGroups = root.key == "Idle Adventure mode" ? new[] { "home", "battle" }
                : root.key == "Simulation management mode" ? new[] { "home", "land" } : new[] { "home" }
        }).ToArray();
        return catalog;
    }

    private static void MoveRemoteResources(List<Root> roots)
    {
        Directory.CreateDirectory("Assets/RemoteContent");
        AssetDatabase.Refresh();
        foreach (string source in AssetDatabase.GetAllAssetPaths().Where(path => IsResource(path) && !IsBootstrap(path)).ToArray())
        {
            string guid = AssetDatabase.AssetPathToGUID(source);
            string folder = "Assets/RemoteContent/" + guid;
            AssetDatabase.CreateFolder("Assets/RemoteContent", guid);
            string error = AssetDatabase.MoveAsset(source, folder + "/" + Path.GetFileName(source));
            if (!string.IsNullOrEmpty(error)) throw new BuildFailedException(error);
        }
        AssetDatabase.SaveAssets();
    }

    private static void OptimizeImports(Profile profile)
    {
        string[] localRoots = AssetDatabase.GetAllAssetPaths().Where(path => IsResource(path) && IsBootstrap(path))
            .Concat(new[] { ProjectStartupPolicy.LaunchScenePath }).ToArray();
        var localDependencies = new HashSet<string>(AssetDatabase.GetDependencies(localRoots, true), StringComparer.Ordinal);
        string[] allRoots = CollectRoots().Select(root => root.path).Concat(localRoots).Distinct().ToArray();
        int optimizedTextures = 0;
        foreach (string path in AssetDatabase.GetDependencies(allRoots, true))
        {
            if (path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            else if (AssetImporter.GetAtPath(path) is TextureImporter texture)
            {
                TextureImporterPlatformSettings platform = texture.GetPlatformTextureSettings("WebGL");
                int maximumSize = platform.overridden ? platform.maxTextureSize : texture.maxTextureSize;
                if (localDependencies.Contains(path)) maximumSize = Math.Min(maximumSize, profile.textureMaxSize);
                if (texture.spriteImportMode != SpriteImportMode.Multiple)
                {
                    bool background = path.Contains("/背景/") || path.Contains("/Backgrounds/")
                        || Path.GetFileNameWithoutExtension(path).Contains("背景")
                        || Path.GetFileNameWithoutExtension(path).IndexOf("Background", StringComparison.OrdinalIgnoreCase) >= 0;
                    maximumSize = Math.Min(maximumSize, background ? profile.mobileBackgroundMaxSize : profile.mobileSpriteMaxSize);
                    if (texture.isReadable) maximumSize = Math.Min(maximumSize, profile.mobileSpriteMaxSize);
                    if (path.Contains("AnimationLibrary/")) maximumSize = Math.Min(maximumSize, profile.animationMaxSize);
                    if (path.Contains("/资源图标/") || path.Contains("/装备图标/") || path.Contains("/图标/")
                        || path.Contains("/好友头像/") || path.Contains("/Avatars/") || path.Contains("/充值/")
                        || path.Contains("/角色/") || path.Contains("/Icons/") || path.Contains("/SmallIcons/"))
                        maximumSize = Math.Min(maximumSize, profile.resourceIconMaxSize);
                }
                TextureImporterFormat format = texture.textureType == TextureImporterType.SingleChannel ? TextureImporterFormat.Alpha8
                    : texture.isReadable ? TextureImporterFormat.RGBA32 : TextureImporterFormat.ASTC_6x6;
                if (platform.overridden && platform.maxTextureSize == maximumSize && platform.format == format
                    && platform.compressionQuality == 70) continue;
                platform.overridden = true;
                platform.maxTextureSize = maximumSize;
                platform.format = format;
                platform.compressionQuality = 70;
                texture.SetPlatformTextureSettings(platform);
                texture.SaveAndReimport();
                optimizedTextures++;
            }
            else if (localDependencies.Contains(path) && AssetImporter.GetAtPath(path) is AudioImporter audio)
            {
                AudioImporterSampleSettings sample = audio.defaultSampleSettings;
                sample.compressionFormat = AudioCompressionFormat.Vorbis;
                sample.quality = .45f;
                audio.SetOverrideSampleSettings("WebGL", sample);
                audio.SaveAndReimport();
            }
        }
        Debug.Log("[GameContent] Optimized WebGL textures: " + optimizedTextures + "; mobile sprites=" + profile.mobileSpriteMaxSize
            + ", icons=" + profile.resourceIconMaxSize + ", backgrounds=" + profile.mobileBackgroundMaxSize + "; sliced atlases retain their authored dimensions.");
    }

    private static void WriteLinkerPreservation(List<Root> roots)
    {
        var scriptPaths = new HashSet<string>();
        foreach (Root root in roots)
            foreach (string path in AssetDatabase.GetDependencies(root.path, true))
                if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) scriptPaths.Add(path);
        Type[] types = scriptPaths.Select(path => AssetDatabase.LoadAssetAtPath<MonoScript>(path)?.GetClass()).Where(type => type != null).Distinct().ToArray();
        var xml = new StringBuilder("<linker>\n");
        foreach (var assembly in types.GroupBy(type => type.Assembly.GetName().Name))
        {
            xml.AppendLine("  <assembly fullname=\"" + assembly.Key + "\">");
            foreach (Type type in assembly) xml.AppendLine("    <type fullname=\"" + System.Security.SecurityElement.Escape(type.FullName) + "\" preserve=\"all\" />");
            xml.AppendLine("  </assembly>");
        }
        xml.AppendLine("</linker>");
        File.WriteAllText("Assets/ContentBootstrap/link.xml", xml.ToString(), new UTF8Encoding(false));
    }

    private static string Hash(string value)
    {
        using (SHA256 algorithm = SHA256.Create()) return Hex(algorithm.ComputeHash(Encoding.UTF8.GetBytes(value))).Substring(0, 16);
    }

    private static void WriteExternalConfig(string player, string endpoint)
    {
        string value = (endpoint ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
        File.WriteAllText(Path.Combine(player, "content-config.js"), "globalThis.BOOKDREAM_CONTENT_BASE_URL = \"" + value + "\";\n", new UTF8Encoding(false));
        string index = Path.Combine(player, "index.html");
        string html = File.ReadAllText(index).Replace("</head>", "<script src=\"content-config.js\"></script>\n</head>");
        File.WriteAllText(index, html, new UTF8Encoding(false));
    }

    private static string Sha256(string path)
    {
        using (SHA256 algorithm = SHA256.Create())
        using (Stream stream = File.OpenRead(path)) return Hex(algorithm.ComputeHash(stream));
    }

    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
}
