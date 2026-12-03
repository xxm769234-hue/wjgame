using UnityEngine;

public sealed class CharacterIdleSequence : ScriptableObject
{
    [SerializeField] private float frameRate = 24f;
    [SerializeField] private Sprite[] frames;
    [SerializeField] private Rect frameCrop = new Rect(0f, 0f, 1f, 1f);
    [SerializeField, Range(0f, 1f)] private float groundLine;
    [SerializeField, Range(0f, 1f)] private float bodyHeight;

    public float FrameRate => Mathf.Max(1f, frameRate);
    public int FrameCount => frames != null ? frames.Length : 0;
    public float Duration => FrameCount / FrameRate;
    public Rect FrameCrop => frameCrop;
    public float GroundLine => groundLine;
    public float BodyHeight => bodyHeight;

    public Sprite FrameAt(int index)
    {
        return FrameCount > 0 ? frames[Mathf.Clamp(index, 0, FrameCount - 1)] : null;
    }
}
