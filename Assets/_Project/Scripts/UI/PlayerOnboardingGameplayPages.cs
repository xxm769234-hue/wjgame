using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.UI;

public sealed partial class PlayerOnboardingGameplayBridge
{
    private static System.Reflection.MethodInfo observeBusinessResponse;

    public static void ObserveBusinessResponse(string path, string method, int code, string token)
    {
        if (observeBusinessResponse == null)
            observeBusinessResponse = System.Type.GetType("PlayerOnboardingManager, WeijunGameProject")
                ?.GetMethod("ObserveBusinessResponse", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        observeBusinessResponse?.Invoke(null, new object[] { path, method, code, token });
    }

    [Preserve]
    public static RectTransform ResolvePageTarget(string scene, string key, string stepJson, int playerId, string token)
    {
        if (!IsSessionCurrent(playerId, token)) return null;
        if (scene == "IDLE_ADVENTURE" && SceneManager.GetActiveScene().name == "Idle Adventure mode")
        {
            var adventure = FindFirstObjectByType<IdleAdventureModeController>();
            return adventure != null ? adventure.ResolveOnboardingPageTarget(key) : null;
        }
        if (scene != "HOME" || SceneManager.GetActiveScene().name != "Simulation management mode") return null;
        Step step = JsonUtility.FromJson<Step>(stepJson);
        if (string.IsNullOrEmpty(key)) return LandInfoPanel.Instance?.ResolvePageGuideTarget("BUILDING_MANAGEMENT", 0)
            ?? SimulationSceneSwitcher.Instance?.ResolvePageGuideTarget(false);
        if (key == "PRODUCTION_CONTINUOUS")
            return FindFirstObjectByType<ProductionWorkTimePanel>()?.ResolveContinuousGuideTarget();
        if (key == "PRODUCTION_COLLECT_ALL") return ResourceCollectionManager.Instance?.ResolvePageGuideTarget();
        if (key == "SCENE_SWITCH" || key == "SCENE_MANAGEMENT")
            return SimulationSceneSwitcher.Instance?.ResolvePageGuideTarget(key == "SCENE_SWITCH");
        return LandInfoPanel.Instance?.ResolvePageGuideTarget(key, step?.businessContext?.playerBuildingId ?? 0);
    }

    [Preserve]
    public static void DismissGuidePreview(string key)
    {
        if (key != null && key.StartsWith("BUILDING_", System.StringComparison.Ordinal)) LandInfoPanel.Instance?.DismissGuidePreview();
        if (key == "LAND_PURIFICATION" || key == "LAND_EXPANSION") LandSlotPurchasePanel.Instance?.DismissGuidePreview();
        if (key == "PRODUCTION_CONTINUOUS" || key == "PRODUCTION_SUPPLY") FindFirstObjectByType<ProductionWorkTimePanel>()?.DismissGuidePreview();
    }

    public static RectTransform PageButton(Button button)
        => button != null && button.IsActive() && button.IsInteractable() ? button.transform as RectTransform : null;
}
