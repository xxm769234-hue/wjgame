using UnityEngine;

public sealed class RolePortraitSequence : ScriptableObject
{
    public Sprite[] frames;
    public float duration = 4.458333f;
    public bool IsValid => frames != null && frames.Length > 1 && duration > 0f;
}
