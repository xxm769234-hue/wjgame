using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 仅编辑器：按 Temp/ui_verify/request.txt 里的步骤自动进入 Play、切场景、点按钮、截图，用来核对 UI 实际效果。
/// 不修改、不保存任何场景。每行一条命令：
///   play                进入 Play Mode（当前打开的场景）
///   wait 秒数
///   load 场景名         Play 中用 SceneManager 加载（不影响编辑器里的场景）
///   click 物体名        调用场景里同名、激活的 Button.onClick
///   buttons            把当前所有激活按钮的层级路径写进日志
///   shot 文件名.png     截取 Game 视图到 Temp/ui_verify/
///   stop               退出 Play Mode
/// 进度写在 Temp/ui_verify/log.txt。也可以用菜单 Tools/UI/运行 UI 截图核对 手动触发。
/// </summary>
[InitializeOnLoad]
public static class UiVerifyCaptureTool
{
    private const string Dir = "Temp/ui_verify";
    private const string RequestFile = Dir + "/request.txt";
    private const string LogFile = Dir + "/log.txt";
    private const string IndexKey = "UiVerifyCapture.Index";
    private const string WaitKey = "UiVerifyCapture.WaitUntil";
    private const string RunningKey = "UiVerifyCapture.Running";

    static UiVerifyCaptureTool()
    {
        EditorApplication.update += Tick;
    }

    private static string burstPrefix;
    private static int burstLeft, burstIndex;
    private static double burstInterval, burstNext;

    private static void BurstTick()
    {
        if (burstLeft <= 0 || !EditorApplication.isPlaying) { EditorApplication.update -= BurstTick; return; }
        if (EditorApplication.timeSinceStartup < burstNext) return;
        burstNext = EditorApplication.timeSinceStartup + burstInterval;
        ScreenCapture.CaptureScreenshot($"{burstPrefix}_{burstIndex++:00}.png");
        burstLeft--;
    }

    [MenuItem("Tools/UI/运行 UI 截图核对")]
    private static void RunFromMenu()
    {
        Start();
    }

    private static void Start()
    {
        SessionState.SetInt(IndexKey, 0);
        SessionState.SetFloat(WaitKey, 0f);
        SessionState.SetBool(RunningKey, true);
        Log("开始执行 " + RequestFile);
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(RunningKey, false))
        {
            // 新请求：request.txt 存在且没有对应的 started 标记
            if (File.Exists(RequestFile) && !File.Exists(Dir + "/started"))
            {
                File.WriteAllText(Dir + "/started", DateTime.Now.ToString("O"));
                if (File.Exists(LogFile)) File.Delete(LogFile);
                Start();
            }
            return;
        }

        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying) return; // 切换中
        if (EditorApplication.timeSinceStartup < SessionState.GetFloat(WaitKey, 0f)) return;

        string[] lines = File.Exists(RequestFile) ? File.ReadAllLines(RequestFile) : new string[0];
        int index = SessionState.GetInt(IndexKey, 0);
        while (index < lines.Length && string.IsNullOrWhiteSpace(lines[index])) index++;
        if (index >= lines.Length)
        {
            SessionState.SetBool(RunningKey, false);
            Log("全部完成");
            File.WriteAllText(Dir + "/done", DateTime.Now.ToString("O"));
            return;
        }

        string line = lines[index].Trim();
        SessionState.SetInt(IndexKey, index + 1);
        string cmd = line.Split(' ')[0].ToLowerInvariant();
        string arg = line.Length > cmd.Length ? line.Substring(cmd.Length).Trim() : string.Empty;
        try
        {
            Execute(cmd, arg);
        }
        catch (Exception e)
        {
            Log($"[{index + 1}] {line} 失败：{e.Message}");
        }
    }

    private static void Execute(string cmd, string arg)
    {
        switch (cmd)
        {
            case "play":
                Log("进入 Play Mode");
                EditorApplication.isPlaying = true;
                WaitSeconds(1f);
                break;
            case "stop":
                Log("退出 Play Mode");
                EditorApplication.isPlaying = false;
                WaitSeconds(1f);
                break;
            case "wait":
                WaitSeconds(float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture));
                break;
            case "load":
                RequirePlay();
                Log("加载场景 " + arg);
                SceneManager.LoadScene(arg);
                WaitSeconds(1f);
                break;
            case "gameload":
                // 通过 GameContent 切场景（会触发翻页转场），并立即开始连拍
                RequirePlay();
                Log("GameContent 加载场景 " + arg);
                PageTurnTransition.DebugCaptureDir = System.IO.Path.GetFullPath(Dir + "/curl_" + arg.Replace(' ', '_'));
                GameContent.LoadScene(arg);
                WaitSeconds(4f);
                break;
            case "burst":
                // burst 前缀 帧数 间隔秒：在运行时用协程连续截取 Game 视图（不受编辑器 update 频率限制）
                RequirePlay();
                {
                    string[] parts = arg.Split(' ');
                    int count = parts.Length > 1 ? int.Parse(parts[1]) : 24;
                    float interval = parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 0.05f;
                    burstPrefix = System.IO.Path.GetFullPath(Dir + "/" + parts[0]);
                    burstLeft = count;
                    burstIndex = 0;
                    burstInterval = interval;
                    burstNext = 0;
                    EditorApplication.update -= BurstTick;
                    EditorApplication.update += BurstTick;
                    Log($"连拍 {parts[0]} ×{count} 间隔 {interval}s");
                    WaitSeconds(count * interval + 1f);
                }
                break;
            case "colortest":
                RequirePlay();
                {
                    var runner = new GameObject("ColorTest").AddComponent<UnityEngine.UI.Image>();   // 任意 MonoBehaviour 宿主
                    runner.enabled = false;
                    runner.StartCoroutine(PageTurnTransition.DebugColorTest(System.IO.Path.GetFullPath(Dir + "/colortest.txt")));
                    WaitSeconds(2f);
                }
                break;
            case "turncap":
                // 下一次翻页转场逐帧截图到 Temp/ui_verify/turn_<名字>/
                PageTurnTransition.DebugCaptureDir = System.IO.Path.GetFullPath(Dir + "/turn_" + arg);
                Log("翻页转场截图 → turn_" + arg);
                break;
            case "comiccap":
                // 下一次漫画格转场逐帧截图到 Temp/ui_verify/comic_<名字>/
                ComicPanelTransition.DebugCaptureDir = System.IO.Path.GetFullPath(Dir + "/comic_" + arg);
                Log("漫画格转场截图 → comic_" + arg);
                break;
            case "click":
                RequirePlay();
                Button button = FindButtons().FirstOrDefault(b => b.name == arg)
                    ?? FindButtons().FirstOrDefault(b => Path(b.transform).EndsWith(arg, StringComparison.Ordinal));
                if (button == null) { Log("找不到按钮 " + arg); break; }
                Log("点击 " + Path(button.transform));
                button.onClick.Invoke();
                WaitSeconds(0.8f);
                break;
            case "toggle":
                // toggle 物体名：把场景里第一个同名/路径结尾匹配的激活 Toggle 设为勾选
                RequirePlay();
                {
                    Toggle toggle = Resources.FindObjectsOfTypeAll<Toggle>()
                        .Where(t => t != null && t.gameObject.scene.IsValid() && t.isActiveAndEnabled)
                        .FirstOrDefault(t => t.name == arg || Path(t.transform).EndsWith(arg, StringComparison.Ordinal));
                    if (toggle == null)
                    {
                        var all = Resources.FindObjectsOfTypeAll<Toggle>().Where(t => t != null && t.gameObject.scene.IsValid() && t.isActiveAndEnabled);
                        Log("找不到 Toggle " + arg + "，现有：" + string.Join(", ", all.Select(t => Path(t.transform))));
                        break;
                    }
                    toggle.isOn = true;
                    Log("勾选 " + Path(toggle.transform));
                }
                break;
            case "hide":
                RequirePlay();
                {
                    Transform target = Resources.FindObjectsOfTypeAll<Transform>()
                        .Where(t => t != null && t.gameObject.scene.IsValid() && t.gameObject.activeInHierarchy)
                        .FirstOrDefault(t => t.name == arg || Path(t).EndsWith(arg, StringComparison.Ordinal));
                    if (target == null) { Log("找不到物体 " + arg); break; }
                    Log("临时隐藏 " + Path(target));
                    target.gameObject.SetActive(false);
                }
                break;
            case "showland":
                RequirePlay();
                {
                    LandSlotController[] slots = Resources.FindObjectsOfTypeAll<LandSlotController>()
                        .Where(s => s != null && s.gameObject.scene.IsValid()).ToArray();
                    LandSlotController slot = slots.FirstOrDefault(s => s.IsBuildingCompleted) ?? slots.FirstOrDefault(s => s.CurrentLand != null);
                    if (LandInfoPanel.Instance == null)
                    {
                        LandInfoPanel inactive = Resources.FindObjectsOfTypeAll<LandInfoPanel>().FirstOrDefault(p => p.gameObject.scene.IsValid());
                        if (inactive != null) inactive.gameObject.SetActive(true);
                    }
                    if (slot == null || LandInfoPanel.Instance == null)
                    {
                        Log($"没有地块或地块信息面板（地块 {slots.Length}，有地 {slots.Count(s => s.CurrentLand != null)}，面板 {(LandInfoPanel.Instance != null)}）");
                        break;
                    }
                    Log($"打开地块信息面板：{Path(slot.transform)}（共 {slots.Length} 块，已建成 {slots.Count(s => s.IsBuildingCompleted)} 块）");
                    LandInfoPanel.Instance.Show(slot);
                    WaitSeconds(1f);
                }
                break;
            case "buttons":
                var sb = new StringBuilder("当前激活按钮：\n");
                foreach (Button b in FindButtons()) sb.AppendLine("  " + Path(b.transform));
                Log(sb.ToString());
                break;
            case "shot":
                RequirePlay();
                string file = System.IO.Path.GetFullPath(System.IO.Path.Combine(Dir, arg));
                ScreenCapture.CaptureScreenshot(file);
                Log("截图 " + file);
                WaitSeconds(1f);
                break;
            default:
                Log("未知命令 " + cmd);
                break;
        }
    }

    private static void RequirePlay()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("需要先 play");
    }

    private static IEnumerable<Button> FindButtons()
    {
        return Resources.FindObjectsOfTypeAll<Button>()
            .Where(b => b != null && b.gameObject.scene.IsValid() && b.isActiveAndEnabled);
    }

    private static string Path(Transform t)
    {
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

    private static void WaitSeconds(float seconds)
    {
        SessionState.SetFloat(WaitKey, (float)EditorApplication.timeSinceStartup + seconds);
    }

    private static void Log(string message)
    {
        Directory.CreateDirectory(Dir);
        File.AppendAllText(LogFile, $"{DateTime.Now:HH:mm:ss} {message}\n");
    }
}
