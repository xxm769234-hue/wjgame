using UnityEngine;
using UnityEngine.UI;
using System;
using TMPro;

public sealed partial class LandInfoPanel
{
    private RectTransform buildingActionConfirmation;
    private Button buildingActionConfirmButton;
    private string buildingActionKey;
    private int buildingActionInstance;
    private int buildingActionLevel;

    private void ShowBuildingActionConfirmation(string key, string title, string message, Action commit)
    {
        if (current == null || !HasOpenPanel || instantFinishBusy) return;
        EnsureInstantFinishPopup();
        HideInstantFinishPopup();
        HideBuildingActionConfirmation();
        buildingActionKey = key;
        buildingActionInstance = current.PlayerBuildingId;
        buildingActionLevel = current.BuildingLevel;
        buildingActionConfirmation = Instantiate(instantFinishPopup, panelRect);
        buildingActionConfirmation.name = "Building Action Confirmation";
        buildingActionConfirmation.Find("Instant Finish Title").GetComponent<TMP_Text>().text = title;
        buildingActionConfirmation.Find("Instant Finish Text").GetComponent<TMP_Text>().text = message;
        buildingActionConfirmButton = buildingActionConfirmation.Find("Instant Finish Confirm").GetComponent<Button>();
        buildingActionConfirmButton.name = "BuildingActionConfirm";
        buildingActionConfirmButton.onClick.RemoveAllListeners();
        buildingActionConfirmButton.GetComponentInChildren<TMP_Text>(true).text = "确认";
        buildingActionConfirmButton.interactable = true;
        buildingActionConfirmButton.onClick.AddListener(() =>
        {
            bool valid = IsBuildingConfirmationCurrent();
            HideBuildingActionConfirmation();
            if (valid) commit();
        });
        Button cancel = buildingActionConfirmation.Find("Instant Finish Cancel").GetComponent<Button>();
        cancel.name = "BuildingActionCancel";
        cancel.onClick.RemoveAllListeners();
        cancel.onClick.AddListener(HideBuildingActionConfirmation);
        cancel.interactable = true;
        cancel.GetComponentInChildren<TMP_Text>(true).text = "返回";
        buildingActionConfirmation.SetAsLastSibling();
        buildingActionConfirmation.gameObject.SetActive(true);
    }

    private bool IsBuildingConfirmationCurrent()
        => current != null && current.PlayerBuildingId == buildingActionInstance && current.BuildingLevel == buildingActionLevel
            && (buildingActionKey == "BUILDING_CANCEL" ? current.IsBuildingInProgress && current.BuildingRemainingSeconds > 0f
                : current.IsBuildingCompleted && (buildingActionKey != "BUILDING_DEMOLISH" || !current.HasResourceReady));

    private void HideBuildingActionConfirmation()
    {
        if (buildingActionConfirmation != null)
        {
            buildingActionConfirmation.gameObject.SetActive(false);
            Destroy(buildingActionConfirmation.gameObject);
        }
        buildingActionConfirmation = null;
        buildingActionConfirmButton = null;
        buildingActionKey = null;
    }

    public RectTransform ResolvePageGuideTarget(string key, long buildingId)
    {
        if (!HasOpenPanel || current == null || buildingId > 0 && current.PlayerBuildingId != buildingId) return null;
        if (buildingActionConfirmation != null && buildingActionConfirmation.gameObject.activeInHierarchy)
            return key == buildingActionKey && IsBuildingConfirmationCurrent()
                ? PlayerOnboardingGameplayBridge.PageButton(buildingActionConfirmButton) : null;
        switch (key)
        {
            case "BUILDING_MANAGEMENT": return panelRect;
            case "PRODUCTION_MANAGEMENT": return current.IsBuildingCompleted && productionText != null ? productionText.rectTransform : null;
            case "BUILDING_UPGRADE":
                if (current.BuildingStatus == BuildingRuntimeStatus.UPGRADING)
                    return PlayerOnboardingGameplayBridge.PageButton(completeActionButton)
                        ?? (buildingText != null ? buildingText.rectTransform : null);
                return PlayerOnboardingGameplayBridge.PageButton(upgradeButton);
            case "BUILDING_MOVE": return PlayerOnboardingGameplayBridge.PageButton(moveButton);
            case "BUILDING_DEMOLISH": return !current.HasResourceReady ? PlayerOnboardingGameplayBridge.PageButton(demolishButton) : null;
            case "BUILDING_INSTANT_FINISH":
                if (instantFinishBusy || !current.IsBuildingInProgress || current.BuildingRemainingSeconds <= 0f) return null;
                return PlayerOnboardingGameplayBridge.PageButton(instantFinishConfirmButton)
                    ?? PlayerOnboardingGameplayBridge.PageButton(instantFinishButton);
            case "PRODUCTION_RECIPE_SWITCH": return PlayerOnboardingGameplayBridge.PageButton(recipeButton);
            default: return null;
        }
    }

    public void DismissGuidePreview()
    {
        HideBuildingActionConfirmation();
        if (!instantFinishBusy && instantFinishCancelButton != null && instantFinishCancelButton.IsActive()
            && instantFinishCancelButton.IsInteractable()) instantFinishCancelButton.onClick.Invoke();
    }
}
