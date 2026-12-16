using UnityEngine;

public enum UiButtonSoundKind
{
    Navigation,
    Panel
}

[DisallowMultipleComponent]
public sealed class UiButtonSoundScope : MonoBehaviour
{
    [SerializeField] private UiButtonSoundKind sound = UiButtonSoundKind.Panel;

    public static void Set(Transform target, UiButtonSoundKind kind)
    {
        if (target == null) return;
        UiButtonSoundScope scope = target.GetComponent<UiButtonSoundScope>();
        if (scope == null) scope = target.gameObject.AddComponent<UiButtonSoundScope>();
        scope.sound = kind;
    }

    public static UiButtonSoundKind Resolve(Transform target)
    {
        for (Transform current = target; current != null; current = current.parent)
            if (current.TryGetComponent(out UiButtonSoundScope scope) && scope.enabled) return scope.sound;
        return UiButtonSoundKind.Panel;
    }
}
