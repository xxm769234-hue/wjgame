using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class ScreenSpaceIconAspect : BaseMeshEffect
{
    private Matrix4x4 lastTransform;

    public static void Apply(Image image)
    {
        if (image == null || image.type != Image.Type.Simple) return;
        image.preserveAspect = true;
        if (image.GetComponent<ScreenSpaceIconAspect>() == null)
            image.gameObject.AddComponent<ScreenSpaceIconAspect>();
        image.SetVerticesDirty();
    }

    public static void ApplyTo(Transform root)
    {
        foreach (Image image in root.GetComponentsInChildren<Image>(true))
        {
            bool portrait = image.transform.parent != null && image.transform.parent.name == "BookAvatarPortrait";
            if (image.preserveAspect || image.name == "IconPatch" || image.name.EndsWith("Icon", System.StringComparison.Ordinal)
                || image.name == "ProductCrystal" || image.name == "BattleEnterButton"
                || image.name == "ManagementEnterButton" || portrait)
                Apply(image);
        }
    }

    private void LateUpdate()
    {
        if (graphic == null) return;
        Matrix4x4 current = graphic.rectTransform.localToWorldMatrix;
        if (current == lastTransform) return;
        lastTransform = current;
        graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vertices)
    {
        if (!IsActive() || vertices.currentVertCount == 0 || !(graphic is Image image)
            || image.type != Image.Type.Simple || image.overrideSprite == null) return;
        RectTransform rectangle = image.rectTransform;
        float scale = Mathf.Min(rectangle.TransformVector(Vector3.right).magnitude,
            rectangle.TransformVector(Vector3.up).magnitude);
        if (scale <= 0f) return;
        UIVertex vertex = default;
        vertices.PopulateUIVertex(ref vertex, 0);
        Vector3 minimum = vertex.position;
        Vector3 maximum = vertex.position;
        for (int index = 1; index < vertices.currentVertCount; index++)
        {
            vertices.PopulateUIVertex(ref vertex, index);
            minimum = Vector3.Min(minimum, vertex.position);
            maximum = Vector3.Max(maximum, vertex.position);
        }
        Vector3 center = (minimum + maximum) * .5f;
        Matrix4x4 correction = rectangle.worldToLocalMatrix * Matrix4x4.TRS(
            rectangle.TransformPoint(center), rectangle.rotation, Vector3.one * scale);
        for (int index = 0; index < vertices.currentVertCount; index++)
        {
            vertices.PopulateUIVertex(ref vertex, index);
            vertex.position = correction.MultiplyPoint3x4(vertex.position - center);
            vertices.SetUIVertex(vertex, index);
        }
    }
}
