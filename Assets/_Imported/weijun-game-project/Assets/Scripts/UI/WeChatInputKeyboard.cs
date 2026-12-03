using System;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Scripting;
using UnityEngine.UI;

public sealed class WeChatInputKeyboard : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    private Selectable input;
    private int nextSession;
    private int activeSession;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (WJ_KeyboardAvailable() == 0) return;

        WebGLInput.mobileKeyboardSupport = false;
        GameObject keyboard = new GameObject("WeChatInputKeyboard");
        DontDestroyOnLoad(keyboard);
        keyboard.AddComponent<WeChatInputKeyboard>();
    }

    private void LateUpdate()
    {
        EventSystem events = EventSystem.current;
        GameObject selected = events != null ? events.currentSelectedGameObject : null;
        if (input != null && selected == input.gameObject && input.IsActive() && input.IsInteractable())
            return;

        CloseKeyboard();
        if (selected == null) return;

        if (selected.TryGetComponent(out TMP_InputField tmp) && !tmp.readOnly && tmp.IsActive() && tmp.IsInteractable())
        {
            OpenKeyboard(tmp, tmp.text, tmp.characterLimit, tmp.multiLine, tmp.inputType == TMP_InputField.InputType.Password);
        }
        else if (selected.TryGetComponent(out InputField legacy) && !legacy.readOnly && legacy.IsActive() && legacy.IsInteractable())
        {
            OpenKeyboard(legacy, legacy.text, legacy.characterLimit, legacy.multiLine, legacy.inputType == InputField.InputType.Password);
        }
    }

    private void OpenKeyboard(Selectable field, string value, int limit, bool multiline, bool password)
    {
        input = field;
        activeSession = ++nextSession;
        WJ_KeyboardShow(gameObject.name, activeSession, password ? string.Empty : value, limit, multiline ? 1 : 0);
    }

    private void CloseKeyboard()
    {
        if (activeSession == 0) return;

        int session = activeSession;
        activeSession = 0;
        input = null;
        WJ_KeyboardHide(session);
    }

    [Preserve]
    public void OnKeyboardInput(string payload)
    {
        int separator = payload.IndexOf(':');
        if (separator < 0 || !int.TryParse(payload.Substring(0, separator), out int session)
            || session != activeSession || input == null || !input.IsActive() || !input.IsInteractable())
            return;

        string value = payload.Substring(separator + 1);
        if (input is TMP_InputField tmp && !tmp.readOnly)
        {
            if (!tmp.multiLine) value = value.Replace("\r", string.Empty).Replace("\n", string.Empty);
            if (tmp.characterLimit > 0 && value.Length > tmp.characterLimit)
                value = value.Substring(0, tmp.characterLimit);
            tmp.text = value;
        }
        else if (input is InputField legacy && !legacy.readOnly)
        {
            legacy.text = value;
        }
    }

    [Preserve]
    public void OnKeyboardClosed(string sessionText)
    {
        if (!int.TryParse(sessionText, out int session) || session != activeSession) return;

        Selectable previous = input;
        input = null;
        activeSession = 0;
        EventSystem events = EventSystem.current;
        if (previous != null && events != null && events.currentSelectedGameObject == previous.gameObject)
            events.SetSelectedGameObject(null);
    }

    private void OnDestroy() => CloseKeyboard();

    [DllImport("__Internal")]
    private static extern int WJ_KeyboardAvailable();

    [DllImport("__Internal")]
    private static extern void WJ_KeyboardShow(string receiver, int session, string text, int maxLength, int multiline);

    [DllImport("__Internal")]
    private static extern void WJ_KeyboardHide(int session);
#endif
}
