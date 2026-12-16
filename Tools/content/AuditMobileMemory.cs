using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

public static class AuditMobileMemory
{
    public static void Run()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json")) throw new InvalidOperationException("Staging required.");
        string scene = "Assets/_Project/Scenes/HomeScene.unity";
        string[] dependencies = AssetDatabase.GetDependencies(scene, true);
        var textures = dependencies.Select(path => new { path, texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) })
            .Where(item => item.texture != null).Select(item => new
            {
                item.path, item.texture.width, item.texture.height,
                format = item.texture.format.ToString(), readable = item.texture.isReadable,
                bytes = Profiler.GetRuntimeMemorySizeLong(item.texture)
            }).OrderByDescending(item => item.bytes).ToArray();
        var profile = JsonUtility.FromJson<GameContentBuild.Profile>(File.ReadAllText("ProjectSettings/ContentStaging.json"));
        string output = Path.Combine(Path.GetDirectoryName(profile.outputDirectory), "mobile-memory-audit.tsv");
        File.WriteAllLines(output, new[] { "path\twidth\theight\tformat\treadable\tbytes" }.Concat(textures.Select(item =>
            item.path + "\t" + item.width + "\t" + item.height + "\t" + item.format + "\t" + item.readable + "\t" + item.bytes)));
        Debug.Log("[MobileMemoryAudit] Home scene texture count=" + textures.Length + "; editorRuntimeBytes=" + textures.Sum(item => item.bytes));
        Type registryType = Type.GetType("ProjectSpriteRegistry, WeijunGameProject", true);
        string registryPath = AssetDatabase.FindAssets("t:ProjectSpriteRegistry").Select(AssetDatabase.GUIDToAssetPath).First();
        UnityEngine.Object registry = AssetDatabase.LoadAssetAtPath(registryPath, registryType);
        Array entries = (Array)registryType.GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(registry);
        Debug.Log("[MobileMemoryAudit] Registry entries=" + entries.Length + "; path=" + registryPath);
        var registryTextures = AssetDatabase.GetDependencies(registryPath, true).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).Where(texture => texture != null).ToArray();
        Debug.Log("[MobileMemoryAudit] Registry textures=" + registryTextures.Length + "; editorRuntimeBytes=" + registryTextures.Sum(Profiler.GetRuntimeMemorySizeLong));
        File.WriteAllText(Path.ChangeExtension(output, ".json"), JsonUtility.ToJson(new Summary
        {
            homeTextures = textures.Length,
            homeEditorRuntimeBytes = textures.Sum(item => item.bytes),
            registryEntries = entries.Length,
            registryTextures = registryTextures.Length,
            registryEditorRuntimeBytes = registryTextures.Sum(Profiler.GetRuntimeMemorySizeLong)
        }, true));
    }

    [Serializable]
    private sealed class Summary
    {
        public int homeTextures;
        public long homeEditorRuntimeBytes;
        public int registryEntries;
        public int registryTextures;
        public long registryEditorRuntimeBytes;
    }
}
