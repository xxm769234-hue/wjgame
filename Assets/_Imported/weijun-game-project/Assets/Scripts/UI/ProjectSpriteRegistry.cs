using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 打包后 Assets/ 下的散图不存在，按路径读磁盘会全部失败。
/// 这里把需要按路径取的图（资源图标、装备图标、角色图、地图图）在打包前登记成引用，
/// 运行时用与旧代码相同的相对路径查找。登记表由编辑器菜单或打包前自动生成。
/// </summary>
public sealed class ProjectSpriteRegistry : ScriptableObject
{
    public const string ResourcePath = "ProjectSpriteRegistry";

    public static readonly string[] DefaultSourceFolders =
    {
        "_Project/Art/UI/资源图标",
        "_Project/Art/UI/装备图标",
        "_Project/Art/UI/角色",
        "_Imported/weijun-game-project/Assets/Sprites/Arts/png"
    };

    [Serializable]
    public sealed class Entry
    {
        [Tooltip("相对 Assets/ 的路径，不含扩展名")]
        public string path;
        public Sprite sprite;
        [Tooltip("图片没有按 Sprite 导入时保存贴图，运行时再生成 Sprite")]
        public Texture2D texture;
        public string contentKey;
        public bool contentIsTexture;
    }

    [Tooltip("打包前从这些文件夹（相对 Assets/）收集图片")]
    public string[] sourceFolders = (string[])DefaultSourceFolders.Clone();

    [SerializeField] private Entry[] entries = new Entry[0];

    private Dictionary<string, Entry> lookup;
    private static ProjectSpriteRegistry instance;
    private static bool instanceLoaded;
    private static readonly Dictionary<string, Sprite> createdSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Entry> Entries => entries;

    public void SetEntries(Entry[] value)
    {
        entries = value ?? new Entry[0];
        lookup = null;
    }

    /// <summary>按相对 Assets/ 的路径查图，可带或不带 "Assets/" 前缀和扩展名。找不到返回 null。</summary>
    public static Sprite Find(string assetRelativePath)
    {
        string key = NormalizeKey(assetRelativePath);
        if (string.IsNullOrEmpty(key)) return null;

        ProjectSpriteRegistry registry = GetInstance();
        if (registry == null) return null;

        Entry entry = registry.FindEntry(key);
        if (entry == null) return null;
        if (!string.IsNullOrEmpty(entry.contentKey) && !entry.contentIsTexture)
            return GameContent.Load<Sprite>(entry.contentKey);
        if (entry.sprite != null) return entry.sprite;

        if (createdSprites.TryGetValue(key, out Sprite created) && created != null) return created;
        Texture2D texture = string.IsNullOrEmpty(entry.contentKey) ? entry.texture : GameContent.Load<Texture2D>(entry.contentKey);
        if (texture == null) return null;
        created = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        created.name = texture.name;
        createdSprites[key] = created;
        return created;
    }

    public static string NormalizeKey(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        string key = path.Trim().Replace('\\', '/');
        if (key.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) key = key.Substring("Assets/".Length);
        int slash = key.LastIndexOf('/');
        int dot = key.LastIndexOf('.');
        if (dot > slash) key = key.Substring(0, dot);
        return key;
    }

    private static ProjectSpriteRegistry GetInstance()
    {
        if (!instanceLoaded || instance == null)
        {
            instanceLoaded = true;
            instance = GameContent.Load<ProjectSpriteRegistry>(ResourcePath);
        }

        return instance;
    }

    private Entry FindEntry(string key)
    {
        if (lookup == null)
        {
            lookup = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Length; i++)
            {
                Entry entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.path)) continue;
                lookup[NormalizeKey(entry.path)] = entry;
            }
        }

        lookup.TryGetValue(key, out Entry found);
        return found;
    }
}
