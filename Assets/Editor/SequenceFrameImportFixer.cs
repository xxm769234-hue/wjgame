using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// 批量修复序列帧导入设置：关闭 Mipmap；尺寸不是 4 的倍数导致无法压缩的帧，
// 微调最大导入尺寸使宽高都成为 4 的倍数，从而能压成 DXT5。只改 .meta，不动原图。
public static class SequenceFrameImportFixer
{
    static readonly string[] Roots =
    {
        "Assets/_Project/Art/AnimationLibrary",
        "Assets/_Project/Art/Characters",
    };

    const double MaxShrink = 0.12; // 最多缩小 12%

    static bool IsUncompressed(TextureFormat f)
    {
        return f == TextureFormat.RGBA32 || f == TextureFormat.ARGB32 || f == TextureFormat.RGB24
            || f == TextureFormat.RGBA64 || f == TextureFormat.RGB48 || f == TextureFormat.BGRA32;
    }

    static double SizeMB(Texture2D t)
    {
        double px = (double)t.width * t.height;
        double bytes = IsUncompressed(t.format) ? px * 4 : px; // DXT5/BC7 = 1 字节/像素
        if (t.mipmapCount > 1) bytes *= 4.0 / 3.0;
        return bytes / 1048576.0;
    }

    struct Info { public TextureFormat format; public int w, h, mips; public double mb; }

    static Dictionary<string, Info> Scan(List<string> paths)
    {
        var d = new Dictionary<string, Info>();
        int n = 0;
        foreach (string p in paths)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (t == null) continue;
            d[p] = new Info { format = t.format, w = t.width, h = t.height, mips = t.mipmapCount, mb = SizeMB(t) };
            if (++n % 300 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
        }
        EditorUtility.UnloadUnusedAssetsImmediate();
        return d;
    }

    static string Summary(string title, Dictionary<string, Info> d)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"== {title}: {d.Count} textures, {d.Values.Sum(i => i.mb):F0} MB");
        foreach (var g in d.Values.GroupBy(i => i.format).OrderByDescending(g => g.Sum(i => i.mb)))
            sb.AppendLine($"   {g.Key,-14} {g.Count(),6} files {g.Sum(i => i.mb),10:F0} MB  (with mips: {g.Count(i => i.mips > 1)})");
        return sb.ToString();
    }

    // 找一个最大边长 M，使缩放后的宽高都是 4 的倍数。skip 用于失败后换下一个候选。
    static int FindMaxSize(int srcW, int srcH, int curMax, int skip)
    {
        int big = Math.Max(srcW, srcH), small = Math.Min(srcW, srcH);
        int start = Math.Min(big, curMax);
        start -= start % 4;
        int floor = (int)(Math.Min(big, curMax) * (1.0 - MaxShrink));
        for (int m = start; m >= floor && m >= 32; m -= 4)
        {
            if (m >= big) { if (big % 4 == 0 && small % 4 == 0) return m; continue; }
            double other = (double)small * m / big;
            double nearest = Math.Round(other / 4.0) * 4.0;
            if (Math.Abs(other - nearest) <= 0.45)
            {
                if (skip-- > 0) continue;
                return m;
            }
        }
        return -1;
    }

    public static void Run()
    {
        var log = new StringBuilder();
        var paths = AssetDatabase.FindAssets("t:Texture2D", Roots)
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .Distinct().ToList();

        var before = Scan(paths);
        log.Append(Summary("BEFORE", before));

        // 第 1 步：关 Mipmap
        int mipChanged = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string p in paths)
            {
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null || !imp.mipmapEnabled) continue;
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();
                mipChanged++;
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
        AssetDatabase.Refresh();
        log.AppendLine($"mipmaps disabled on {mipChanged} textures");

        var cur = Scan(paths);
        log.Append(Summary("AFTER MIP OFF", cur));

        // 第 2 步：设置为"压缩"但实际仍未压缩的，调整最大尺寸（最多 5 轮）
        int explicitNone = 0, noCandidate = 0;
        var attempts = new Dictionary<string, int>();
        var resized = new HashSet<string>();
        var originalMax = new Dictionary<string, int>();
        for (int round = 0; round < 5; round++)
        {
            var todo = new List<string>();
            foreach (string p in paths)
            {
                Info i;
                if (!cur.TryGetValue(p, out i) || !IsUncompressed(i.format)) continue;
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) continue;
                if (imp.textureCompression == TextureImporterCompression.Uncompressed) { if (round == 0) explicitNone++; continue; }
                todo.Add(p);
            }
            if (todo.Count == 0) break;
            log.AppendLine($"round {round}: {todo.Count} textures still uncompressed, adjusting max size");

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string p in todo)
                {
                    var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                    int w, h;
                    imp.GetSourceTextureWidthAndHeight(out w, out h);
                    int skip; attempts.TryGetValue(p, out skip);
                    int origMax;
                    if (!originalMax.TryGetValue(p, out origMax)) { origMax = imp.maxTextureSize; originalMax[p] = origMax; }
                    // 始终以原始上限为基准；失败过的候选用 skip 跳过
                    int m = FindMaxSize(w, h, origMax, skip);
                    attempts[p] = skip + 1;
                    if (m <= 0) { if (round == 0) noCandidate++; continue; }
                    imp.maxTextureSize = m;
                    imp.SaveAndReimport();
                    resized.Add(p);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
            cur = Scan(paths);
        }

        log.Append(Summary("AFTER", cur));
        log.AppendLine($"max size adjusted on {resized.Count} textures; explicit 'None' compression left alone: {explicitNone}; no candidate size: {noCandidate}");

        // 缩放幅度统计
        var shrink = new List<double>();
        foreach (string p in resized)
        {
            Info a, b;
            if (before.TryGetValue(p, out b) && cur.TryGetValue(p, out a) && b.w > 0) shrink.Add(1.0 - (double)a.w / b.w);
        }
        if (shrink.Count > 0)
            log.AppendLine($"shrink: avg {shrink.Average() * 100:F2}%  max {shrink.Max() * 100:F2}%");

        var left = cur.Where(kv => IsUncompressed(kv.Value.format)).OrderByDescending(kv => kv.Value.mb).Take(15);
        log.AppendLine("largest still-uncompressed:");
        foreach (var kv in left) log.AppendLine($"   {kv.Value.mb,6:F1} MB {kv.Value.w}x{kv.Value.h} {kv.Key}");

        Directory.CreateDirectory("Builds");
        File.WriteAllText("Builds/fix_report.txt", log.ToString());
        Debug.Log("[FrameFix]\n" + log);
        AssetDatabase.SaveAssets();
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }
}
