using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class UiButtonAudioTarget : MonoBehaviour, IPointerUpHandler, ISubmitHandler
{
    private Button button;
    private bool submitEnabled;
    private int submitFrame = -1;
    private UiButtonSoundKind submitSound;

    internal void CaptureSubmitState(Button owner)
    {
        button = owner;
        submitEnabled = owner.IsActive() && owner.IsInteractable();
        submitFrame = Time.frameCount;
        submitSound = UiButtonSoundScope.Resolve(owner.transform);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (button == null || !button.IsActive() || !button.IsInteractable()
            || eventData.button != PointerEventData.InputButton.Left || !eventData.eligibleForClick
            || eventData.dragging || eventData.pointerPress != gameObject) return;
        GameObject releasedOver = ExecuteEvents.GetEventHandler<IPointerClickHandler>(eventData.pointerCurrentRaycast.gameObject);
        if (releasedOver == gameObject) UiButtonAudio.PlayClick(UiButtonSoundScope.Resolve(transform));
    }

    public void OnSubmit(BaseEventData eventData)
    {
        if (submitEnabled && submitFrame == Time.frameCount) UiButtonAudio.PlayClick(submitSound);
    }

    [UnityEngine.Scripting.Preserve]
    public void PlayButtonAudio()
    {
        UiButtonAudio.PlayClick(UiButtonSoundScope.Resolve(transform));
    }
}
