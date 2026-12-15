using System;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class CharacterIdleImage : MonoBehaviour
{
    private const string FemaleStarterIdle = "RoleCharacterIdle/StarterFemale";
    private const string MaleStarterIdle = "RoleCharacterIdle/StarterMale";
    private const float RoleGroundFromTop = 0.89f;
    private const float RoleBodyHeight = 0.78f;

    private Image target;
    private CharacterIdleSequence sequence;
    private ContentRequest previewRequest;
    private Action previewReady;
    private Sprite[] croppedFrames;
    private Vector2? originalPreviewPosition;
    private Vector3 originalPreviewScale;
    private float elapsed;
    private int frameIndex;
    public BattleActorAnimation BattlePlayback { private get; set; }

    public int FrameIndex => frameIndex;
    public CharacterIdleSequence Sequence => sequence;

    public static bool TryApply(Image image, params string[] keys)
    {
        if (image == null) return false;
        CharacterAppearanceCatalog.Entry appearance = CharacterAppearanceCatalog.Find(keys);
        if (appearance == null)
        {
            Stop(image);
            return false;
        }
        CharacterIdleSequence animation = appearance.LoadIdle();
        if (animation != null && animation.FrameCount > 0)
        {
            CharacterIdleImage player = Play(image, animation);
            player.RestorePreviewTransform();
        }
        else
        {
            Stop(image);
            image.sprite = appearance.portrait;
        }
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        return image.sprite != null;
    }

    [UnityEngine.Scripting.Preserve]
    public static bool TryApplyRolePreview(Image image, string starterGender, string[] keys, Action onReady)
    {
        if (image == null) return false;

        string resource = CharacterAppearanceCatalog.Find(keys)?.roleIdleResource;
        if (resource == FemaleStarterIdle && starterGender == "MALE")
            resource = MaleStarterIdle;
        if (string.IsNullOrEmpty(resource))
        {
            Stop(image);
            return false;
        }

        CharacterIdleSequence animation = GameContent.Load<CharacterIdleSequence>(resource);
        if (animation != null) return ApplyRoleSequence(image, animation);

        ContentRequest request = GameContent.LoadAsync<CharacterIdleSequence>(resource);
        CharacterIdleImage pending = image.GetComponent<CharacterIdleImage>();
        if (pending != null && pending.previewRequest == request)
        {
            pending.previewReady = onReady;
            return false;
        }
        Stop(image);
        if (pending == null) pending = image.gameObject.AddComponent<CharacterIdleImage>();
        pending.previewRequest = request;
        pending.previewReady = onReady;
        request.completed += result =>
        {
            if (pending == null || pending.previewRequest != result) return;
            Action ready = pending.previewReady;
            pending.previewRequest = null;
            pending.previewReady = null;
            if (image != null && image.gameObject.activeInHierarchy
                && result.asset is CharacterIdleSequence loaded && ApplyRoleSequence(image, loaded)) ready?.Invoke();
        };
        return false;
    }

    private static bool ApplyRoleSequence(Image image, CharacterIdleSequence animation)
    {
        if (animation.FrameCount == 0 || animation.FrameAt(0) == null)
        {
            Stop(image);
            return false;
        }
        CharacterIdleImage player = Play(image, animation);
        player.previewRequest = null;
        player.previewReady = null;
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        player.AlignRolePreview(image.sprite.rect.size);
        return true;
    }

    private static CharacterIdleImage Play(Image image, CharacterIdleSequence animation)
    {
        CharacterIdleImage player = image.GetComponent<CharacterIdleImage>();
        if (player == null) player = image.gameObject.AddComponent<CharacterIdleImage>();
        player.target = image;
        if (player.sequence != animation)
        {
            player.ReleaseCroppedFrames();
            player.sequence = animation;
            player.elapsed = 0f;
            player.frameIndex = 0;
            Rect crop = animation.FrameCrop;
            if (crop.width > 0f && crop.height > 0f && (crop.width < 1f || crop.height < 1f))
                player.croppedFrames = new Sprite[animation.FrameCount];
        }
        player.enabled = true;
        image.sprite = player.GetFrame();
        return player;
    }

    public static void Stop(Image image)
    {
        if (image == null) return;
        CharacterIdleImage player = image.GetComponent<CharacterIdleImage>();
        if (player == null) return;
        player.previewRequest = null;
        player.previewReady = null;
        player.enabled = false;
        player.BattlePlayback = null;
        player.RestorePreviewTransform();
        if (player.croppedFrames != null) image.sprite = null;
        player.ReleaseCroppedFrames();
        player.sequence = null;
        player.elapsed = 0f;
        player.frameIndex = 0;
    }

    private void AlignRolePreview(Vector2 spriteSize)
    {
        RectTransform preview = target.rectTransform;
        Rect bounds = preview.rect;
        float fit = Mathf.Min(bounds.width / spriteSize.x, bounds.height / spriteSize.y);
        if (fit <= 0f || sequence.BodyHeight <= 0f) return;

        Vector2 fittedSize = spriteSize * fit;
        Vector2 fittedMin = bounds.min + Vector2.Scale(bounds.size - fittedSize, preview.pivot);
        Vector2 feet = fittedMin + Vector2.Scale(fittedSize, new Vector2(0.5f, sequence.GroundLine));
        Vector2 platform = new Vector2(bounds.center.x, bounds.yMax - bounds.height * RoleGroundFromTop);
        float scale = bounds.height * RoleBodyHeight / (fittedSize.y * sequence.BodyHeight);

        if (!originalPreviewPosition.HasValue)
        {
            originalPreviewPosition = preview.anchoredPosition;
            originalPreviewScale = preview.localScale;
        }
        preview.localScale = new Vector3(originalPreviewScale.x * scale, originalPreviewScale.y * scale, originalPreviewScale.z);
        preview.anchoredPosition = originalPreviewPosition.Value
            + Vector2.Scale(platform - feet * scale, (Vector2)originalPreviewScale);
    }

    private void RestorePreviewTransform()
    {
        if (!originalPreviewPosition.HasValue) return;
        target.rectTransform.anchoredPosition = originalPreviewPosition.Value;
        target.rectTransform.localScale = originalPreviewScale;
        originalPreviewPosition = null;
    }

    private void Update()
    {
        if (target == null || !target.enabled) return;
        if (BattlePlayback != null && (BattlePlayback.Paused || BattlePlayback.HitStopped || BattlePlayback.IsPlayingDeath || BattlePlayback.IsDead)) return;
        Advance(Time.unscaledDeltaTime);
    }

    private void Advance(float deltaTime)
    {
        if (sequence == null || sequence.FrameCount == 0 || deltaTime <= 0f) return;
        elapsed = Mathf.Repeat(elapsed + deltaTime, sequence.Duration);
        int nextFrame = Mathf.Min(sequence.FrameCount - 1, Mathf.FloorToInt(elapsed * sequence.FrameRate));
        if (nextFrame == frameIndex) return;
        frameIndex = nextFrame;
        target.sprite = GetFrame();
    }

    private Sprite GetFrame()
    {
        Sprite frame = sequence.FrameAt(frameIndex);
        if (frame == null || croppedFrames == null) return frame;
        if (croppedFrames[frameIndex] != null) return croppedFrames[frameIndex];

        Rect crop = sequence.FrameCrop;
        Rect source = frame.rect;
        Rect rect = new Rect(source.x + crop.x * source.width, source.y + crop.y * source.height,
            crop.width * source.width, crop.height * source.height);
        Sprite cropped = Sprite.Create(frame.texture, rect, new Vector2(0.5f, 0.5f),
            frame.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        croppedFrames[frameIndex] = cropped;
        return cropped;
    }

    private void OnDestroy()
    {
        ReleaseCroppedFrames();
    }

    private void ReleaseCroppedFrames()
    {
        if (croppedFrames == null) return;
        foreach (Sprite frame in croppedFrames)
            if (frame != null) Destroy(frame);
        croppedFrames = null;
    }
}
