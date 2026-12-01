using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;


[Serializable]
public sealed class GameContentSettings
{
    public bool enabled;
    public string baseUrl;
    public int timeoutSeconds = 30;
    public int retries = 2;
    public int maxLoadedBundles = 16;
}

[Serializable]
public sealed class GameContentCatalog
{
    public int schemaVersion = 1;
    public string contentVersion;
    public string platform;
    public ContentBundle[] bundles = Array.Empty<ContentBundle>();
    public ContentAsset[] assets = Array.Empty<ContentAsset>();
    public ContentScene[] scenes = Array.Empty<ContentScene>();

    public void Validate()
    {
        if (schemaVersion != 1 || string.IsNullOrWhiteSpace(contentVersion) || string.IsNullOrWhiteSpace(platform))
            throw new InvalidOperationException("Unsupported content catalog.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (ContentBundle bundle in bundles)
        {
            if (bundle == null || !SafePath(bundle.name) || !SafePath(bundle.file) || !names.Add(bundle.name)
                || bundle.size <= 0 || !Regex.IsMatch(bundle.hash ?? "", "^[0-9a-f]{32}$")
                || !Regex.IsMatch(bundle.sha256 ?? "", "^[0-9a-f]{64}$") || bundle.dependencies == null)
                throw new InvalidOperationException("Invalid or duplicate content bundle.");
        }
        var graph = new Dictionary<string, ContentBundle>(StringComparer.Ordinal);
        foreach (ContentBundle bundle in bundles)
        {
            graph.Add(bundle.name, bundle);
            foreach (string dependency in bundle.dependencies)
                if (!names.Contains(dependency) || dependency == bundle.name)
                    throw new InvalidOperationException("Invalid bundle dependency: " + bundle.name);
        }
        var visited = new HashSet<string>();
        var visiting = new HashSet<string>();
        foreach (string name in names) Visit(name, graph, visited, visiting);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (ContentAsset asset in assets)
            if (asset == null || !SafePath(asset.key) || string.IsNullOrEmpty(asset.address)
                || !names.Contains(asset.bundle) || !keys.Add(asset.key + "|" + asset.kind))
                throw new InvalidOperationException("Invalid or duplicate content asset.");
        keys.Clear();
        foreach (ContentScene scene in scenes)
        {
            if (scene == null || string.IsNullOrEmpty(scene.name) || !SafePath(scene.path)
                || !names.Contains(scene.bundle) || !keys.Add(scene.name) || scene.preloadGroups == null)
                throw new InvalidOperationException("Invalid content scene.");
        }
    }

    public static bool SafePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith("/", StringComparison.Ordinal)
            || value.IndexOfAny(new[] { '\\', ':', '?', '#', '%' }) >= 0) return false;
        foreach (string segment in value.Split('/'))
            if (segment == ".." || segment == "." || segment.Length == 0) return false;
        return true;
    }

    private static void Visit(string name, Dictionary<string, ContentBundle> graph, HashSet<string> visited, HashSet<string> visiting)
    {
        if (visited.Contains(name)) return;
        if (!visiting.Add(name)) throw new InvalidOperationException("Cyclic bundle dependency: " + name);
        foreach (string dependency in graph[name].dependencies) Visit(dependency, graph, visited, visiting);
        visiting.Remove(name);
        visited.Add(name);
    }
}

[Serializable]
public sealed class ContentBundle
{
    public string name;
    public string file;
    public string hash;
    public string sha256;
    public uint crc;
    public long size;
    public string[] dependencies = Array.Empty<string>();
}

[Serializable]
public sealed class ContentAsset
{
    public string key;
    public string kind;
    public string address;
    public string bundle;
    public string group;
}

[Serializable]
public sealed class ContentScene
{
    public string name;
    public string path;
    public string bundle;
    public string[] preloadGroups = Array.Empty<string>();
}
