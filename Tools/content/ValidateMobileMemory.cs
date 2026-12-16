using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

public static class ValidateMobileMemory
{
    public static void Build()
    {
        GameContentBuild.BuildRelease();
        Validate();
        AuditMobileMemory.Run();
    }

    public static void Export()
    {
        Validate();
        AuditMobileMemory.Run();
        ValidateLoadingOverlay.Validate();
        ValidateHomeResponsiveLayout.ValidateAndRender();
        ValidateTaskPanelInteraction.Validate();
        ValidateWeChatLoginPayload.Export();
        var profile = JsonUtility.FromJson<GameContentBuild.Profile>(File.ReadAllText("ProjectSettings/ContentStaging.json"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "build-complete.txt"),
            "Memory content validation, responsive UI, loading, task input, login, endpoints and WeChat export passed.\n");
    }

    public static void Validate()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json")) throw new BuildFailedException("Staging required.");
        var profile = JsonUtility.FromJson<GameContentBuild.Profile>(File.ReadAllText("ProjectSettings/ContentStaging.json"));
        var catalog = JsonUtility.FromJson<GameContentCatalog>(File.ReadAllText(Path.Combine(profile.outputDirectory, "cdn/catalog.json")));
        catalog.Validate();
        Type registryType = Type.GetType("ProjectSpriteRegistry, WeijunGameProject", true);
        string registryPath = AssetDatabase.FindAssets("t:ProjectSpriteRegistry").Select(AssetDatabase.GUIDToAssetPath).Single();
        UnityEngine.Object registry = AssetDatabase.LoadAssetAtPath(registryPath, registryType);
        Array entries = (Array)registryType.GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(registry);
        int checkedEntries = 0;
        foreach (object entry in entries)
        {
            Type entryType = entry.GetType();
            Check((UnityEngine.Object)entryType.GetField("sprite").GetValue(entry) == null
                && (UnityEngine.Object)entryType.GetField("texture").GetValue(entry) == null,
                "Registry still holds eager image references.");
            string key = (string)entryType.GetField("contentKey").GetValue(entry);
            ContentAsset asset = catalog.assets.SingleOrDefault(candidate => candidate.key == key);
            Check(asset != null && asset.group == "home", "Registry entry is unavailable before synchronous UI lookup: " + key);
            bool texture = (bool)entryType.GetField("contentIsTexture").GetValue(entry);
            Check(AssetDatabase.LoadAssetAtPath(asset.address, texture ? typeof(Texture2D) : typeof(Sprite)) != null,
                "Registry alias has the wrong asset type: " + key);
            checkedEntries++;
        }
        Check(!AssetDatabase.GetDependencies(registryPath, true).Any(path => AssetDatabase.LoadAssetAtPath<Texture2D>(path) != null),
            "Loading the registry must not instantiate textures.");
        ContentScene home = catalog.scenes.Single(scene => scene.name == "HomeScene");
        foreach (string key in new[] { "IdleAdventureBackground", "IdleAdventureCharacter", "IdleAdventureEnemyFlameRaider" })
            Check(!home.preloadGroups.Contains(catalog.assets.Single(asset => asset.key == key).group), "Battle-only asset preloaded by home: " + key);
        int masks = 0;
        foreach (string path in AssetDatabase.GetDependencies("Assets/_Project/Scenes/HomeScene.unity", true))
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            if (!importer.isReadable && importer.textureType != TextureImporterType.SingleChannel)
                Check(importer.GetPlatformTextureSettings("WebGL").format == TextureImporterFormat.ASTC_6x6,
                    "Mobile texture lacks a block-compressed import: " + path);
            if (path.Contains("/图标/小图标/"))
                Check(importer.GetPlatformTextureSettings("WebGL").maxTextureSize <= profile.resourceIconMaxSize, "Oversized small icon: " + path);
            if (path.Contains("/背景/背景 1/左"))
            {
                Check(importer.isReadable, "Irregular button alpha hit testing requires a readable texture: " + path);
                Check(importer.GetPlatformTextureSettings("WebGL").maxTextureSize <= profile.mobileSpriteMaxSize, "Oversized readable hit area: " + path);
                masks++;
            }
        }
        Check(masks == 7, "Expected seven preserved irregular button hit areas.");
        Debug.Log("[MobileMemoryValidation] PASS: " + checkedEntries + " lazy sprite aliases; " + masks + " alpha hit areas; battle-only preload excluded.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
    }
}
