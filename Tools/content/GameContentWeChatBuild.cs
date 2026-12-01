using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using WeChatWASM;

public static class GameContentWeChatBuild
{
    [Serializable]
    private sealed class Profile
    {
        public string outputDirectory;
        public string wechatAppId;
        public string nodePath;
        public string cdnBaseUrl;
        public int wechatCacheStorageMB = 200;
    }

    public static void Build()
    {
        GameContentBuild.BuildRelease();
        Export();
    }

    public static void Export()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("WeChat export requires an isolated content build project.");
        Profile profile = JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/ContentStaging.json"));
        string contentUrl = string.Empty;
        if (!string.IsNullOrWhiteSpace(profile.cdnBaseUrl))
        {
            if (!Uri.TryCreate(profile.cdnBaseUrl, UriKind.Absolute, out Uri endpoint)
                || endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo)
                || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
                throw new BuildFailedException("Content CDN must be an HTTPS URL without credentials, query or fragment.");
            contentUrl = endpoint.AbsoluteUri.TrimEnd('/') + "/";
        }
        string bootstrapUrl = contentUrl.Length == 0 ? string.Empty : contentUrl + "bootstrap";
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ProjectStartupPolicy.LaunchScenePath, true) };
        WXEditorScriptObject config = WXConvertCore.config;
        config.ProjectConf.Appid = profile.wechatAppId;
        config.ProjectConf.projectName = "书屿梦行";
        config.ProjectConf.CDN = string.Empty;
        config.ProjectConf.DST = Path.Combine(profile.outputDirectory, "wechat-export");
        config.ProjectConf.relativeDST = Path.GetRelativePath(Directory.GetCurrentDirectory(), config.ProjectConf.DST);
        config.ProjectConf.assetLoadType = 0;
        config.ProjectConf.compressDataPackage = false;
        config.ProjectConf.Orientation = WXScreenOritation.Landscape;
        config.ProjectConf.bundleHashLength = 64;
        config.ProjectConf.bundlePathIdentifier = "StreamingAssets;.bundle";
        if (profile.wechatCacheStorageMB < 200)
            throw new BuildFailedException("WeChat file cache must be at least 200 MB.");
        config.ProjectConf.maxStorage = profile.wechatCacheStorageMB;
        config.CompileOptions.CustomNodePath = profile.nodePath;
        config.CompileOptions.DevelopBuild = false;
        config.CompileOptions.AutoProfile = false;
        config.CompileOptions.ScriptOnly = false;
        config.CompileOptions.CleanBuild = false;
        config.CompileOptions.Il2CppOptimizeSize = true;
        config.CompileOptions.fbslim = false;
        config.CompileOptions.Webgl2 = true;
        config.CompileOptions.enablePerfAnalysis = false;
        config.SDKOptions.UseCompressedTexture = false;
        PlayerSettings.WebGL.nameFilesAsHashes = false;
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Low);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        WXConvertCore.WXExportError result = WXConvertCore.DoExport();
        if (result != WXConvertCore.WXExportError.SUCCEED)
            throw new BuildFailedException("WeChat SDK conversion failed: " + result);
        string minigame = Path.Combine(config.ProjectConf.DST, "minigame");
        foreach (string name in new[] { "game.js", "game.json", "project.config.json" })
            if (!File.Exists(Path.Combine(minigame, name))) throw new BuildFailedException("Missing WeChat output: " + name);
        File.WriteAllText(Path.Combine(minigame, "content-config.js"),
            "GameGlobal.BOOKDREAM_BOOTSTRAP_BASE_URL = \"" + bootstrapUrl + "\";\nGameGlobal.BOOKDREAM_CONTENT_BASE_URL = \"" + contentUrl + "\";\n"
            + "GameGlobal.BOOKDREAM_CACHE_STORAGE_MB = " + profile.wechatCacheStorageMB + ";\n"
            + "if (typeof globalThis !== 'undefined') globalThis.BOOKDREAM_CONTENT_BASE_URL = GameGlobal.BOOKDREAM_CONTENT_BASE_URL;\n", new UTF8Encoding(false));
        string namespacePath = Path.Combine(minigame, "unity-namespace.js");
        string namespaceCode = File.ReadAllText(namespacePath);
        string storageSetting = "maxStorage: " + profile.wechatCacheStorageMB + ",";
        if (!namespaceCode.Contains(storageSetting)) throw new BuildFailedException("Unexpected WeChat cache storage configuration.");
        namespaceCode = namespaceCode.Replace(storageSetting,
            "maxStorage: Number.isInteger(GameGlobal.BOOKDREAM_CACHE_STORAGE_MB) && GameGlobal.BOOKDREAM_CACHE_STORAGE_MB >= 200"
            + " ? GameGlobal.BOOKDREAM_CACHE_STORAGE_MB : " + profile.wechatCacheStorageMB + ",");
        File.WriteAllText(namespacePath, namespaceCode, new UTF8Encoding(false));
        string entryPath = Path.Combine(minigame, "game.js");
        string entry = File.ReadAllText(entryPath);
        if (!entry.Contains("DATA_CDN: '',")) throw new BuildFailedException("Unexpected WeChat loader CDN configuration.");
        entry = "import './content-config';\n" + entry.Replace("DATA_CDN: '',", "DATA_CDN: GameGlobal.BOOKDREAM_BOOTSTRAP_BASE_URL,");
        File.WriteAllText(entryPath, entry, new UTF8Encoding(false));
        long bytes = Directory.GetFiles(minigame, "*", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length);
        if (bytes > 30000000) throw new BuildFailedException("WeChat package exceeds 30 MB: " + bytes);
        Debug.Log("[GameContent] WeChat export completed. Package bytes: " + bytes);
    }
}
