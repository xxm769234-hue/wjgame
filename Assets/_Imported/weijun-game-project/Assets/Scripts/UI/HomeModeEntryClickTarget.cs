using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class HomeModeEntryClickTarget : MonoBehaviour, IPointerClickHandler,
    IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
{
    private Button target;

    public static void Bind(Button button)
    {
        if (button == null || button.transform.parent == null) return;
        Image card = button.transform.parent.GetComponent<Image>();
        if (card == null) return;
        card.raycastTarget = true;
        HomeModeEntryClickTarget receiver = card.GetComponent<HomeModeEntryClickTarget>();
        if (receiver == null) receiver = card.gameObject.AddComponent<HomeModeEntryClickTarget>();
        receiver.target = button;
        UiButtonSoundScope.Set(button.transform, UiButtonSoundKind.Navigation);
    }

    public void OnPointerClick(PointerEventData data)
    {
        if (target == null || !target.IsActive()) return;
        if (data.button == PointerEventData.InputButton.Left && target.IsInteractable())
            target.SendMessage("PlayButtonAudio", SendMessageOptions.DontRequireReceiver);
        target.OnPointerClick(data);
    }

    public void OnPointerDown(PointerEventData data)
    {
        if (target != null && target.IsActive()) target.OnPointerDown(data);
    }

    public void OnPointerUp(PointerEventData data)
    {
        if (target != null && target.IsActive()) target.OnPointerUp(data);
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (target != null && target.IsActive()) target.OnPointerEnter(data);
    }

    public void OnPointerExit(PointerEventData data)
    {
        if (target != null && target.IsActive()) target.OnPointerExit(data);
    }
}
