using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// 仅用于一次性统计打包体积，统计完可删除。
public static class BuildSizeReport
{
    static double MB(ulong b) => b / 1048576.0;

    [MenuItem("Tools/Build Size Report (Windows64)")]
    public static void BuildWindows64()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string outDir = Path.Combine(projectRoot, "Builds", "Windows64");
        Directory.CreateDirectory(outDir);
        string exePath = Path.Combine(outDir, "BookDream.exe");

        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        Debug.Log("[BuildSizeReport] scenes: " + string.Join(", ", scenes));

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None,
        };

        BuildReport report;
        try
        {
            report = BuildPipeline.BuildPlayer(options);
        }
        catch (Exception e)
        {
            Debug.LogError("[BuildSizeReport] Build threw: " + e);
            throw;
        }

        BuildSummary s = report.summary;
        Debug.Log($"[BuildSizeReport] result={s.result} totalSize={MB(s.totalSize):F2} MB time={s.totalTime} errors={s.totalErrors} warnings={s.totalWarnings}");

        // 按源资源扩展名归类
        var byExt = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        foreach (PackedAssets packed in report.packedAssets)
        {
            foreach (PackedAssetInfo info in packed.contents)
            {
                string ext = "(unknown)";
                string path = info.sourceAssetPath;
                if (!string.IsNullOrEmpty(path))
                {
                    ext = Path.GetExtension(path);
                    if (string.IsNullOrEmpty(ext)) ext = "(no ext)";
                }
                ulong cur;
                byExt.TryGetValue(ext, out cur);
                byExt[ext] = cur + (ulong)info.packedSize;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine($"  \"result\": \"{s.result}\",");
        sb.AppendLine($"  \"totalSizeMB\": {MB(s.totalSize):F2},");
        sb.AppendLine($"  \"totalTimeSeconds\": {s.totalTime.TotalSeconds:F1},");
        sb.AppendLine($"  \"errors\": {s.totalErrors},");
        sb.AppendLine($"  \"warnings\": {s.totalWarnings},");
        sb.AppendLine($"  \"outputPath\": \"{exePath.Replace("\\", "/")}\",");
        sb.AppendLine("  \"byExtensionMB\": {");
        sb.AppendLine(string.Join(",\n", byExt.OrderByDescending(kv => kv.Value)
            .Select(kv => $"    \"{kv.Key}\": {MB(kv.Value):F2}")));
        sb.AppendLine("  },");
        sb.AppendLine("  \"files\": [");
        sb.AppendLine(string.Join(",\n", report.GetFiles()
            .OrderByDescending(f => f.size)
            .Select(f => $"    {{ \"path\": \"{f.path.Replace("\\", "/")}\", \"role\": \"{f.role}\", \"sizeMB\": {MB(f.size):F2} }}")));
        sb.AppendLine("  ]");
        sb.AppendLine("}");

        string jsonPath = Path.Combine(outDir, "BuildReport.json");
        File.WriteAllText(jsonPath, sb.ToString(), new UTF8Encoding(false));
        Debug.Log("[BuildSizeReport] report written to " + jsonPath);

        Debug.Log("[BuildSizeReport] size by extension (MB):");
        foreach (var kv in byExt.OrderByDescending(kv => kv.Value))
            Debug.Log($"[BuildSizeReport]   {kv.Key,-12} {MB(kv.Value),10:F2}");

        if (Application.isBatchMode)
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }
}
