using System;

/* WORK_TIME_MODELS */

public sealed class GameObject
{
    public bool activeInHierarchy = true;
    public void SetActive(bool active) { activeInHierarchy = active; }
}

public static class Time { public static int frameCount = 30; }
public static class PlayerOnboardingGameplayBridge
{
    public static int notifications;
    public static void NotifyBusinessSucceeded() { notifications++; }
    public static void NotifyActionSucceeded(string actionKey) { if (actionKey == "OPEN_SUPPLY") notifications++; }
}

public sealed class BackendGameService
{
    public static BackendGameService Instance;
    public bool IsAuthenticated = true;
    public string Token = "test-session";
    public int previews, consumes, inventories, productions;
    public ProductionWorkTimeRequest previewRequest, consumeRequest;
    public string key;
    public Action<BackendResult<ProductionWorkTimePreviewResponse>> previewCallback;
    public Action<BackendResult<ProductionWorkTimeConsumeResponse>> consumeCallback;
    public void PreviewProductionWorkTime(ProductionWorkTimeRequest request, Action<BackendResult<ProductionWorkTimePreviewResponse>> callback)
    {
        previews++;
        previewRequest = request;
        previewCallback = callback;
    }
    public void ConsumeProductionWorkTime(ProductionWorkTimeRequest request, string idempotencyKey, Action<BackendResult<ProductionWorkTimeConsumeResponse>> callback)
    {
        consumes++;
        consumeRequest = request;
        key = idempotencyKey;
        consumeCallback = callback;
    }
    public void RefreshInventory() { inventories++; }
    public void RefreshProductions() { productions++; }
    public void AcceptPreview(bool allowed = true)
    {
        previewCallback(new BackendResult<ProductionWorkTimePreviewResponse>(true, 200, "", new ProductionWorkTimePreviewResponse
        {
            canConsume = allowed, unavailableReason = allowed ? "" : "库存不足", itemId = previewRequest.itemId,
            requestedQuantity = previewRequest.quantity, requestedWorkSeconds = previewRequest.quantity * 900
        }));
    }
}

public sealed class WorkTimePanelHarness
{
    private bool continuousMode, stateRequestRunning, workTimeRequestRunning, policyRequestRunning, policyConfirmationReady;
    private ProductionFuelResponse selectedFuel;
    private long selectedQuantity;
    private ProductionWorkStateResponse workState;
    private ProductionWorkTimeRequest workTimePreviewRequest;
    private ProductionWorkTimePreviewResponse workTimePreview;
    private string workTimeIdempotencyKey = "";
    private int policySessionRevision;
    private string status;
    private int stateRefreshes;
    private GameObject popupObject = new GameObject(), modalRoot = new GameObject();
    private static WorkTimePanelHarness activeModal;
    private static int blockedThroughFrame;
    private void SetStatus(string message) { status = message; }
    private void RefreshUi() { }
    private void LoadWorkState() { stateRefreshes++; }
    private void PreviewContinuousPolicy(bool enabled) { }
    private void ConfirmContinuousPolicy() { }
    private static string FormatDuration(long seconds) { return seconds.ToString(); }

/* WORK_TIME_METHODS */

    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }
    private static WorkTimePanelHarness Ready()
    {
        BackendGameService.Instance = new BackendGameService();
        var panel = new WorkTimePanelHarness();
        panel.selectedFuel = new ProductionFuelResponse { itemId = 12, maxConsumableQuantity = 15, ownedQuantity = 15, workSecondsPerItem = 900 };
        panel.selectedQuantity = 15;
        panel.workState = new ProductionWorkStateResponse { configVersion = 8, fuels = new[] { panel.selectedFuel } };
        activeModal = panel;
        return panel;
    }
    public static void Main()
    {
        WorkTimePanelHarness panel = Ready();
        BackendGameService service = BackendGameService.Instance;
        panel.ConfirmWorkTime();
        Check(service.previews == 1 && service.consumes == 0 && panel.workTimeRequestRunning, "Direct confirm waits for server validation before consuming");
        panel.ConfirmWorkTime();
        panel.PreviewWorkTime();
        Check(service.previews == 1, "Repeated clicks cannot submit duplicate previews");
        panel.ClosePopup();
        Check(panel.popupObject.activeInHierarchy, "In-flight request keeps modal open and blocked");
        service.AcceptPreview();
        Check(service.consumes == 1 && service.consumeRequest.quantity == 15 && service.consumeRequest.itemId == 12
            && service.consumeRequest.expectedConfigVersion == 8, "Successful validation consumes the exact selected request once");
        Check(Guid.TryParse(service.key, out _), "Consumption includes an idempotency key");
        panel.ConfirmWorkTime();
        Check(service.consumes == 1, "Repeated confirmation while consuming is ignored");
        service.consumeCallback(new BackendResult<ProductionWorkTimeConsumeResponse>(true, 200, "", new ProductionWorkTimeConsumeResponse { grantedWorkSeconds = 13500, workState = panel.workState }));
        Check(!panel.popupObject.activeInHierarchy && !panel.modalRoot.activeInHierarchy, "Confirmed success closes both popup and blocker");
        Check(blockedThroughFrame == Time.frameCount && activeModal == null, "Closing frame remains guarded against click-through");
        Check(service.inventories == 1 && service.productions == 1 && PlayerOnboardingGameplayBridge.notifications == 1, "Success refreshes resources and notifies onboarding once");

        panel = Ready(); service = BackendGameService.Instance;
        panel.PreviewWorkTime(); service.AcceptPreview();
        Check(service.consumes == 0 && panel.popupObject.activeInHierarchy, "Preview-only never spends resources");
        panel.ConfirmWorkTime();
        Check(service.previews == 1 && service.consumes == 1, "Existing preview can be confirmed without another preview");
        string originalKey = service.key;
        service.consumeCallback(new BackendResult<ProductionWorkTimeConsumeResponse>(false, 0, 0, "timeout", null));
        Check(panel.popupObject.activeInHierarchy && panel.status == "timeout", "Unconfirmed failure remains visible with an explanation");
        panel.ConfirmWorkTime();
        Check(service.consumes == 2 && service.key == originalKey, "Retry after uncertain result reuses idempotency key");
        service.consumeCallback(new BackendResult<ProductionWorkTimeConsumeResponse>(false, 409, 7805, "库存变化", null));
        Check(panel.workTimePreview == null && panel.stateRefreshes == 1, "Server conflict invalidates preview and reloads state");

        panel = Ready(); service = BackendGameService.Instance;
        panel.ConfirmWorkTime(); service.AcceptPreview(false);
        Check(service.consumes == 0 && panel.status == "库存不足" && panel.popupObject.activeInHierarchy, "Rejected preview displays reason without spending or closing");
        panel.ConfirmWorkTime();
        service.previewCallback(new BackendResult<ProductionWorkTimePreviewResponse>(false, 503, "网络错误", null));
        Check(service.consumes == 0 && panel.status == "网络错误", "Preview network failure is actionable and never consumes");

        panel = Ready(); service = BackendGameService.Instance;
        panel.PreviewWorkTime(); service.AcceptPreview();
        panel.selectedQuantity = 2;
        panel.ClearPreviewAfterSelectionChange(); panel.ConfirmWorkTime(); service.AcceptPreview();
        Check(service.previews == 2 && service.consumeRequest.quantity == 2, "Selection change revalidates the new quantity");

        panel = Ready(); service = BackendGameService.Instance;
        panel.ConfirmWorkTime(); service.Token = "different-session"; service.AcceptPreview();
        Check(service.consumes == 0, "Response from previous login cannot consume on another account");
        panel = Ready(); service = BackendGameService.Instance;
        panel.ConfirmWorkTime(); panel.policySessionRevision++; service.AcceptPreview();
        Check(service.consumes == 0, "Stale session revision cannot advance confirmation");
        panel = Ready(); service = BackendGameService.Instance;
        panel.selectedFuel = null; panel.ConfirmWorkTime();
        Check(service.previews == 0 && panel.status == "请选择补充物品和数量", "Missing selection gives feedback");
        panel = Ready(); service = BackendGameService.Instance;
        service.IsAuthenticated = false; panel.ConfirmWorkTime();
        Check(service.previews == 0 && panel.status == "请先登录账号", "Unauthenticated confirmation cannot consume");
        panel = Ready(); service = BackendGameService.Instance;
        panel.stateRequestRunning = true; panel.ConfirmWorkTime();
        Check(service.previews == 0, "Confirmation waits for state loading");
        panel.stateRequestRunning = false; panel.policyRequestRunning = true; panel.ConfirmWorkTime();
        Check(service.previews == 0, "Confirmation waits for ongoing supply state request");
        Console.WriteLine("Work time checks passed: " + checks);
    }
}
