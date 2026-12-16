using TMPro;
using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(TextMeshProUGUI))]
public sealed class ScreenSpaceTextAspect : MonoBehaviour
{
    private TextMeshProUGUI label;
    private Matrix4x4 lastTransform;

    public static void Apply(TMP_Text text)
    {
        if (!(text is TextMeshProUGUI)) return;
        ScreenSpaceTextAspect aspect = text.GetComponent<ScreenSpaceTextAspect>();
        if (aspect == null) aspect = text.gameObject.AddComponent<ScreenSpaceTextAspect>();
        aspect.RefreshTransform();
    }

    public static void ApplyTo(Transform root)
    {
        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true)) Apply(text);
    }

    private void OnEnable()
    {
        label = GetComponent<TextMeshProUGUI>();
        label.OnPreRenderText += CorrectGeometry;
        RequestRebuild();
    }

    private void OnDisable()
    {
        if (label == null) return;
        label.OnPreRenderText -= CorrectGeometry;
        RequestRebuild();
    }

    private void LateUpdate()
    {
        RefreshTransform();
    }

    private void RefreshTransform()
    {
        if (label == null || !isActiveAndEnabled || label.rectTransform.localToWorldMatrix == lastTransform) return;
        RequestRebuild();
    }

    private void RequestRebuild()
    {
        label.havePropertiesChanged = true;
        label.SetVerticesDirty();
    }

    private void CorrectGeometry(TMP_TextInfo textInfo)
    {
        RectTransform rectangle = label.rectTransform;
        lastTransform = rectangle.localToWorldMatrix;
        float verticalScale = rectangle.TransformVector(Vector3.up).magnitude;
        float scale = Mathf.Min(rectangle.TransformVector(Vector3.right).magnitude, verticalScale);
        if (scale <= 0f) return;
        Vector3 minimum = new Vector3(float.PositiveInfinity, float.PositiveInfinity, 0f);
        Vector3 maximum = new Vector3(float.NegativeInfinity, float.NegativeInfinity, 0f);
        bool found = false;
        for (int material = 0; material < textInfo.materialCount; material++)
        {
            TMP_MeshInfo mesh = textInfo.meshInfo[material];
            for (int index = 0; index < mesh.vertexCount; index++)
            {
                minimum = Vector3.Min(minimum, mesh.vertices[index]);
                maximum = Vector3.Max(maximum, mesh.vertices[index]);
                found = true;
            }
        }
        if (!found) return;
        Vector3 anchor = (minimum + maximum) * .5f;
        if (label.horizontalAlignment == HorizontalAlignmentOptions.Left) anchor.x = minimum.x;
        else if (label.horizontalAlignment == HorizontalAlignmentOptions.Right) anchor.x = maximum.x;
        if (label.verticalAlignment == VerticalAlignmentOptions.Top) anchor.y = maximum.y;
        else if (label.verticalAlignment == VerticalAlignmentOptions.Bottom) anchor.y = minimum.y;
        Matrix4x4 correction = rectangle.worldToLocalMatrix * Matrix4x4.TRS(
            rectangle.TransformPoint(anchor), rectangle.rotation, Vector3.one * scale);
        float sdfScale = scale / verticalScale;
        for (int material = 0; material < textInfo.materialCount; material++)
        {
            TMP_MeshInfo mesh = textInfo.meshInfo[material];
            for (int index = 0; index < mesh.vertexCount; index++)
            {
                mesh.vertices[index] = correction.MultiplyPoint3x4(mesh.vertices[index] - anchor);
                mesh.uvs2[index].y *= sdfScale;
            }
        }
    }
}
