using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RolePortraitAnimation : BaseMeshEffect
{
    private Image target;
    private Sprite fallback;
    private RolePortraitSequence sequence;
    private string portraitKey;
    private int generation;
    private float elapsed;
    private int frame = -1;
    private bool loading;
    private RectTransform platform;
    private Matrix4x4 lastPlatformMatrix, lastImageMatrix;
    private Rect lastPlatformRect;

    public static void AlignToPlatform(Image image, RectTransform stage)
    {
        var animation = image != null ? image.GetComponent<RolePortraitAnimation>() : null;
        if (animation == null) return;
        animation.platform = stage;
        var aspect = image.GetComponent<ScreenSpaceIconAspect>();
        if (aspect != null) aspect.enabled = stage == null;
        image.SetVerticesDirty();
    }

    public static void Configure(Image image, string key, Sprite still)
    {
        var animation = image.GetComponent<RolePortraitAnimation>();
        if (string.IsNullOrEmpty(key))
        {
            if (animation != null) animation.Clear();
            image.sprite = still;
            return;
        }
        if (animation == null) animation = image.gameObject.AddComponent<RolePortraitAnimation>();
        if (animation.portraitKey == key && animation.target == image)
        {
            animation.ApplyFrame();
            return;
        }
        animation.Clear();
        animation.target = image;
        image.useSpriteMesh = false;
        image.overrideSprite = null;
        animation.fallback = still;
        image.sprite = still;
        image.enabled = still != null;
        animation.portraitKey = key;
        animation.enabled = true;
        animation.Load();
    }

    private void Load()
    {
        if (loading || sequence != null || string.IsNullOrEmpty(portraitKey) || !isActiveAndEnabled) return;
        loading = true;
        int version = ++generation;
        ContentRequest request = GameContent.LoadAsync<RolePortraitSequence>("UI/RolePortraitAnimations/" + portraitKey);
        void Complete(ContentRequest loaded)
        {
            if (this == null || version != generation || !isActiveAndEnabled) return;
            loading = false;
            sequence = loaded.asset as RolePortraitSequence;
            ApplyFrame();
        }
        if (request.isDone) Complete(request);
        else request.completed += Complete;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Load();
    }
    protected override void OnDisable()
    {
        base.OnDisable();
        generation++;
        loading = false;
        sequence = null;
        frame = -1;
        if (target != null) target.sprite = fallback;
    }

    private void Clear()
    {
        OnDisable();
        portraitKey = null;
        elapsed = 0f;
    }

    private void LateUpdate()
    {
        if (platform == null || target == null) return;
        if (lastPlatformMatrix == platform.localToWorldMatrix && lastImageMatrix == target.rectTransform.localToWorldMatrix
            && lastPlatformRect == platform.rect) return;
        lastPlatformMatrix = platform.localToWorldMatrix;
        lastImageMatrix = target.rectTransform.localToWorldMatrix;
        lastPlatformRect = platform.rect;
        target.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vertices)
    {
        if (!IsActive() || platform == null || target == null || target.sprite == null || vertices.currentVertCount == 0) return;
        UIVertex vertex = default;
        vertices.PopulateUIVertex(ref vertex, 0);
        Vector3 min = vertex.position, max = vertex.position;
        for (int index = 1; index < vertices.currentVertCount; index++)
        {
            vertices.PopulateUIVertex(ref vertex, index);
            min = Vector3.Min(min, vertex.position); max = Vector3.Max(max, vertex.position);
        }
        if (max.x <= min.x || max.y <= min.y) return;
        Sprite sprite = target.sprite;
        Vector4 padding = UnityEngine.Sprites.DataUtility.GetPadding(sprite);
        float width = platform.TransformVector(Vector3.right * platform.rect.width).magnitude;
        float height = platform.TransformVector(Vector3.up * platform.rect.height).magnitude;
        float scale = Mathf.Min(width * .96f / sprite.rect.width, height * .91f / sprite.rect.height) * 1.12f;
        Vector3 feet = platform.TransformPoint(new Vector3(platform.rect.center.x, Mathf.Lerp(platform.rect.yMin, platform.rect.yMax, .14f)));
        for (int index = 0; index < vertices.currentVertCount; index++)
        {
            vertices.PopulateUIVertex(ref vertex, index);
            float x = padding.x + (vertex.position.x - min.x) / (max.x - min.x) * (sprite.rect.width - padding.x - padding.z) - sprite.pivot.x;
            float y = padding.y + (vertex.position.y - min.y) / (max.y - min.y) * (sprite.rect.height - padding.y - padding.w) - sprite.pivot.y;
            vertex.position = target.rectTransform.InverseTransformPoint(feet + (platform.right * x + platform.up * y) * scale);
            vertices.SetUIVertex(vertex, index);
        }
    }

    private void Update()
    {
        if (sequence == null || !sequence.IsValid) return;
        elapsed = (elapsed + Time.unscaledDeltaTime) % sequence.duration;
        ApplyFrame();
    }

    private void ApplyFrame()
    {
        if (target == null || sequence == null || !sequence.IsValid) return;
        int next = Mathf.Min(sequence.frames.Length - 1, (int)(elapsed / sequence.duration * sequence.frames.Length));
        if (frame != next || target.sprite != sequence.frames[next]) target.sprite = sequence.frames[next];
        frame = next;
        target.enabled = true;
        target.preserveAspect = true;
        target.raycastTarget = false;
    }
}
