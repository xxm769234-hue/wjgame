using System;
using System.Reflection;
using UnityEngine.UI;

// The imported home UI and the map have intentionally separate assemblies.
// Match the existing onboarding bridge without importing duplicate map types.
public static class PlayerFeatureBridge
{
    private static Type access;
    private static Type buttons;
    private static Type Access => access ?? (access = Type.GetType("PlayerFeatureAccess, WeijunGameProject"));
    private static Type Buttons => buttons ?? (buttons = Type.GetType("PlayerFeatureButton, WeijunGameProject"));
    private static MethodInfo Unlocked => Access?.GetMethod("IsUnlocked");
    private static MethodInfo Reason => Access?.GetMethod("LockedReason");
    private static MethodInfo Reload => Access?.GetMethod("Refresh");
    private static MethodInfo Observe => Access?.GetMethod("ObserveResponse");
    private static MethodInfo Bind => Buttons?.GetMethod("Bind");
    private static EventInfo Change => Access?.GetEvent("Changed");

    public static bool IsUnlocked(string code) => Unlocked != null && (bool)Unlocked.Invoke(null, new object[] { code });
    public static string LockedReason(string code) => Reason?.Invoke(null, new object[] { code }) as string ?? "功能状态暂不可用";
    public static void Refresh() => Reload?.Invoke(null, null);
    public static void ObserveResponse(int code, bool mutation, string token) => Observe?.Invoke(null, new object[] { code, mutation, token });
    public static void BindButton(Button button, string code) => Bind?.Invoke(null, new object[] { button, code });
    public static event Action Changed
    {
        add { Change?.AddEventHandler(null, value); }
        remove { Change?.RemoveEventHandler(null, value); }
    }
}
