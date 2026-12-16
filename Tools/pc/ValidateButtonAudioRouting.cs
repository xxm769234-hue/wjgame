using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ValidateButtonAudioRouting
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly List<string> Checks = new List<string>();
    [Serializable] private sealed class Profile { public string outputDirectory; }
    [Serializable] private sealed class Report { public bool passed; public string[] checks; public string error; }

    public static void Run()
    {
        Exception failure = null;
        try
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/HomeScene.unity");
            Type bookType = Type.GetType("HomePageBookView, WeijunGameProject", true);
            Component book = Resources.FindObjectsOfTypeAll(bookType).Cast<Component>().Single(value => value.gameObject.scene == scene);
            bookType.GetMethod("CaptureReferences").Invoke(book, null);
            foreach (string property in new[] { "AvatarButton", "RoleButton", "BattleButton", "LotteryButton", "MailButton", "BagButton",
                "EquipmentButton", "ShopButton", "FriendsButton", "NoticeButton", "SettingsButton", "TaskButton", "DailySignButton", "EnterMapButton" })
            {
                Button button = (Button)bookType.GetProperty(property).GetValue(book);
                Check(button != null && UiButtonSoundScope.Resolve(button.transform) == UiButtonSoundKind.Navigation, "Actual homepage navigation: " + property);
            }
            Type panelType = Type.GetType("HomePageScenePanel, WeijunGameProject", true);
            Component[] panels = Resources.FindObjectsOfTypeAll(panelType).Cast<Component>().Where(value => value.gameObject.scene == scene).ToArray();
            int buttons = 0;
            foreach (Component panel in panels)
                foreach (Button button in panel.GetComponentsInChildren<Button>(true))
                {
                    Check(UiButtonSoundScope.Resolve(button.transform) == UiButtonSoundKind.Panel, "Actual panel control: " + panel.name + "/" + button.name);
                    buttons++;
                }
            Check(buttons > 50 && panels.Length >= 8, "Existing authored panels covered, including inactive controls");
            var moved = new GameObject("Reparented navigation", typeof(RectTransform));
            Button entry = (Button)bookType.GetProperty("BagButton").GetValue(book);
            entry.transform.SetParent(moved.transform, false);
            Check(UiButtonSoundScope.Resolve(entry.transform) == UiButtonSoundKind.Navigation, "Management reparenting retains homepage sound category");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Simulation management mode.unity");
            LandInfoPanel land = Resources.FindObjectsOfTypeAll<LandInfoPanel>().First(value => value.gameObject.scene.IsValid());
            foreach (Button button in land.GetComponentsInChildren<Button>(true))
                Check(UiButtonSoundScope.Resolve(button.transform) == UiButtonSoundKind.Panel, "Actual building panel: " + button.name);
        }
        catch (Exception error) { failure = error; Debug.LogException(error); }
        string output = Path.Combine(Path.GetDirectoryName(JsonUtility.FromJson<Profile>(File.ReadAllText("ProjectSettings/WindowsRelease.json")).outputDirectory), "Checks");
        File.WriteAllText(Path.Combine(output, "button-audio-routing.json"), JsonUtility.ToJson(new Report { passed = failure == null, checks = Checks.ToArray(), error = failure?.ToString() ?? "" }, true));
        if (failure != null) throw failure;
        ValidateButtonAudio.Run();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Checks.Add(message);
    }
}
