using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Keep editor Play and player builds on the same login entry point.</summary>
[InitializeOnLoad]
public static class ProjectStartupPolicy
{
    public const string LaunchScenePath = "Assets/_Project/Scenes/Launch.unity";

    static ProjectStartupPolicy()
    {
        EditorApplication.delayCall += ConfigurePlayEntry;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void ConfigurePlayEntry()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        // Unity restores the developer's open scenes when Play ends.
        // Do not open/save scenes here: they may contain unsaved work.
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(LaunchScenePath);
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingEditMode)
            return;

        SceneAsset launch = AssetDatabase.LoadAssetAtPath<SceneAsset>(LaunchScenePath);
        if (launch == null)
        {
            EditorApplication.isPlaying = false;
            Debug.LogError("[ProjectStartup] 无法启动：登录场景缺失，请恢复 " + LaunchScenePath);
            return;
        }

        // Reapply immediately before Play, including when domain reload is disabled.
        EditorSceneManager.playModeStartScene = launch;
    }

    [MenuItem("Tools/Project/Validate Startup")]
    public static void ValidateStartup()
    {
        ValidateBuildScenes(EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray());
        ConfigurePlayEntry();
        Debug.Log("[ProjectStartup] 启动配置通过：Play 与构建均从 Launch 登录页进入。");
    }

    internal static void ValidateBuildScenes(string[] scenes)
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(LaunchScenePath) == null)
            throw new BuildFailedException("[ProjectStartup] 登录场景缺失：" + LaunchScenePath);

        string first = scenes != null && scenes.Length > 0 ? scenes[0] : null;
        if (string.IsNullOrEmpty(first)
            || !string.Equals(first.Replace('\\', '/'), LaunchScenePath, StringComparison.Ordinal))
        {
            throw new BuildFailedException("[ProjectStartup] 构建已阻止：第一个场景必须是 "
                + LaunchScenePath + "。当前首场景：" + (first ?? "<空>")
                + "。请检查 Build Settings 或自定义 BuildPlayerOptions.scenes。");
        }
    }
}

/// <summary>Validate the actual options, including custom scripts and CI builds.</summary>
public sealed class ProjectStartupBuildProcessor : BuildPlayerProcessor
{
    public override int callbackOrder => -10000;

    public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
    {
        ProjectStartupPolicy.ValidateBuildScenes(buildPlayerContext.BuildPlayerOptions.scenes);
    }
}
