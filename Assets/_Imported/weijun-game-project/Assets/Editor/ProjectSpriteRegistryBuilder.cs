using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 生成 Resources/ProjectSpriteRegistry.asset：把按路径加载的散图登记成引用，保证打包后也能显示。
/// 打包前自动执行；改了图片后也可以手动点菜单重建。
/// </summary>
public sealed class ProjectSpriteRegistryBuilder : IPreprocessBuildWithReport
{
    private const string AssetPath = "Assets/_Imported/weijun-game-project/Assets/Resources/" + ProjectSpriteRegistry.ResourcePath + ".asset";

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (File.Exists("ProjectSettings/ContentStaging.json")) return;
        Rebuild();
    }

    [MenuItem("Tools/UI/重建按路径加载的图片登记表")]
    public static void RebuildFromMenu()
    {
        ProjectSpriteRegistry registry = Rebuild();
        if (registry != null)
        {
            Debug.Log($"ProjectSpriteRegistry 已重建：{registry.Entries.Count} 张图。", registry);
            EditorGUIUtility.PingObject(registry);
        }
    }

    public static ProjectSpriteRegistry Rebuild()
    {
        ProjectSpriteRegistry registry = AssetDatabase.LoadAssetAtPath<ProjectSpriteRegistry>(AssetPath);
        if (registry == null)
        {
            string directory = Path.GetDirectoryName(AssetPath);
            if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory.Replace('\\', '/')))
            {
                Directory.CreateDirectory(directory);
                AssetDatabase.Refresh();
            }

            registry = ScriptableObject.CreateInstance<ProjectSpriteRegistry>();
            AssetDatabase.CreateAsset(registry, AssetPath);
        }

        string[] folders = registry.sourceFolders != null && registry.sourceFolders.Length > 0
            ? registry.sourceFolders
            : ProjectSpriteRegistry.DefaultSourceFolders;

        var searchFolders = new List<string>();
        foreach (string folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            string path = folder.Trim().Replace('\\', '/').TrimEnd('/');
            if (!path.StartsWith("Assets/", System.StringComparison.OrdinalIgnoreCase)) path = "Assets/" + path;
            if (AssetDatabase.IsValidFolder(path)) searchFolders.Add(path);
            else Debug.LogWarning("ProjectSpriteRegistry：文件夹不存在，已跳过 " + path);
        }

        var entries = new List<ProjectSpriteRegistry.Entry>();
        var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        if (searchFolders.Count > 0)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", searchFolders.ToArray()))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                string key = ProjectSpriteRegistry.NormalizeKey(assetPath);
                if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;

                Sprite sprite = null;
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
                {
                    if (asset is Sprite candidate)
                    {
                        sprite = candidate;
                        break;
                    }
                }

                entries.Add(new ProjectSpriteRegistry.Entry
                {
                    path = key,
                    sprite = sprite,
                    texture = sprite == null ? AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath) : null
                });
            }
        }

        entries.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
        registry.SetEntries(entries.ToArray());
        EditorUtility.SetDirty(registry);
        AssetDatabase.SaveAssets();
        return registry;
    }

    public static string[] PrepareRemoteEntries()
    {
        if (!File.Exists("ProjectSettings/ContentStaging.json"))
            throw new BuildFailedException("Remote sprite entries require an isolated content build.");
        ProjectSpriteRegistry registry = AssetDatabase.LoadAssetAtPath<ProjectSpriteRegistry>(AssetPath);
        var paths = new List<string>();
        foreach (ProjectSpriteRegistry.Entry entry in registry.Entries)
        {
            Object asset = entry.sprite != null ? (Object)entry.sprite : entry.texture;
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path)) throw new BuildFailedException("Missing registry texture: " + entry.path);
            paths.Add(path);
            entry.contentKey = "ProjectSprites/" + ProjectSpriteRegistry.NormalizeKey(path);
            entry.contentIsTexture = entry.sprite == null;
            entry.sprite = null;
            entry.texture = null;
        }
        EditorUtility.SetDirty(registry);
        AssetDatabase.SaveAssets();
        return paths.ToArray();
    }
}
