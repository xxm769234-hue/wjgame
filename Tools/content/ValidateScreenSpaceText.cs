using System;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor.Build;
using UnityEngine;

public static class ValidateScreenSpaceText
{
    public static int VerifySceneText(Transform root, Type aspectType)
    {
        int count = 0;
        foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>())
        {
            Check(text.GetComponent(aspectType) != null, "Homepage text must have aspect correction: " + text.name);
            text.ForceMeshUpdate();
            count += VerifyGlyphs(text);
        }
        return count;
    }

    public static void VerifyDynamicText(Transform root, Type aspectType)
    {
        GameObject parent = new GameObject("TextAspectProbeParent", typeof(RectTransform));
        parent.transform.SetParent(root, false);
        GameObject child = new GameObject("TextAspectProbe", typeof(RectTransform), typeof(TextMeshProUGUI));
        child.transform.SetParent(parent.transform, false);
        TextMeshProUGUI text = child.GetComponent<TextMeshProUGUI>();
        text.font = root.GetComponentsInChildren<TextMeshProUGUI>().First(label => label.font != null && label != text).font;
        text.rectTransform.sizeDelta = new Vector2(450f, 140f);
        text.rectTransform.anchoredPosition = new Vector2(30f, 40f);
        text.fontSize = 32f;
        text.enableWordWrapping = false;
        MethodInfo apply = aspectType.GetMethod("Apply");
        apply.Invoke(null, new object[] { text });
        Behaviour aspect = (Behaviour)text.GetComponent(aspectType);
        foreach (Vector3 scale in new[] { new Vector3(2f, 1f, 1f), new Vector3(.75f, 1.25f, 1f), Vector3.one })
        {
            parent.transform.localScale = scale;
            foreach (TextAlignmentOptions alignment in new[] { TextAlignmentOptions.TopLeft, TextAlignmentOptions.Center, TextAlignmentOptions.BottomRight })
            {
                text.alignment = alignment;
                foreach (string content in new[] { "角色 ABC 100", "昵称 88888\n任务 25", "<b>任务</b> <u>Lv.12</u>", "" })
                {
                    text.text = content;
                    aspect.enabled = false;
                    text.ForceMeshUpdate();
                    Vector3 originalAnchor = RenderedAnchor(text);
                    Vector3[] corners = new Vector3[4];
                    text.rectTransform.GetWorldCorners(corners);
                    aspect.enabled = true;
                    Vector3[] previous = null;
                    for (int repeat = 0; repeat < 3; repeat++)
                    {
                        apply.Invoke(null, new object[] { text });
                        text.ForceMeshUpdate();
                        int count = VerifyGlyphs(text);
                        Check(content.Length == 0 || count > 0, "Dynamic text must render visible glyphs.");
                        Check(Vector3.Distance(originalAnchor, RenderedAnchor(text)) < .01f, "Text alignment anchor must not move.");
                        Vector3[] vertices = text.mesh.vertices;
                        if (previous != null)
                            for (int index = 0; index < vertices.Length; index++)
                                Check(Vector3.Distance(previous[index], vertices[index]) < .001f, "Repeated text rebuild must not accumulate correction.");
                        previous = vertices;
                        Vector3[] currentCorners = new Vector3[4];
                        text.rectTransform.GetWorldCorners(currentCorners);
                        for (int index = 0; index < corners.Length; index++)
                            Check(Vector3.Distance(corners[index], currentCorners[index]) < .001f, "Text rectangle must remain unchanged.");
                    }
                }
            }
        }
        text.text = "旋转 ABC 100";
        child.transform.localRotation = Quaternion.Euler(0f, 0f, 27f);
        parent.transform.localScale = new Vector3(1.6f, .8f, 1f);
        text.ForceMeshUpdate();
        Check(VerifyGlyphs(text) > 0, "Rotated text must preserve glyph proportions.");
        UnityEngine.Object.DestroyImmediate(parent);
    }

    private static int VerifyGlyphs(TextMeshProUGUI text)
    {
        int count = 0;
        TMP_TextInfo info = text.textInfo;
        for (int index = 0; index < info.characterCount; index++)
        {
            TMP_CharacterInfo character = info.characterInfo[index];
            if (!character.isVisible) continue;
            Mesh mesh = character.materialReferenceIndex == 0 ? text.canvasRenderer.GetMesh()
                : info.meshInfo[character.materialReferenceIndex].mesh;
            Vector3[] vertices = mesh.vertices;
            Vector2[] textureScales = mesh.uv2;
            int first = character.vertexIndex;
            float expectedScale = character.vertex_BL.uv2.y * Mathf.Min(text.transform.TransformVector(Vector3.right).magnitude,
                text.transform.TransformVector(Vector3.up).magnitude) / text.transform.TransformVector(Vector3.up).magnitude;
            Check(Mathf.Abs(textureScales[first].y - expectedScale) < .0001f, "Glyph SDF scale must not accumulate correction: " + text.name);
            Vector3 horizontal = text.transform.TransformVector(vertices[first + 2] - vertices[first + 1]);
            Vector3 vertical = text.transform.TransformVector(vertices[first + 1] - vertices[first]);
            Vector3 originalHorizontal = character.vertex_TR.position - character.vertex_TL.position;
            Vector3 originalVertical = character.vertex_TL.position - character.vertex_BL.position;
            float expected = originalHorizontal.magnitude / originalVertical.magnitude;
            Check(Mathf.Abs(horizontal.magnitude / vertical.magnitude / expected - 1f) < .002f,
                "Rendered glyph must retain its original aspect: " + text.name + "/" + character.character);
            Check(Mathf.Abs(Vector3.Dot(horizontal.normalized, vertical.normalized)
                - Vector3.Dot(originalHorizontal.normalized, originalVertical.normalized)) < .002f,
                "Parent transform must not shear a glyph: " + text.name);
            count++;
        }
        return count;
    }

    private static Vector3 RenderedAnchor(TextMeshProUGUI text)
    {
        bool found = false;
        Vector3 minimum = Vector3.zero, maximum = Vector3.zero;
        for (int material = 0; material < text.textInfo.materialCount; material++)
        {
            TMP_MeshInfo mesh = text.textInfo.meshInfo[material];
            for (int index = 0; index < mesh.vertexCount; index++)
            {
                Vector3 point = text.transform.TransformPoint(mesh.vertices[index]);
                if (!found) { minimum = maximum = point; found = true; }
                minimum = Vector3.Min(minimum, point);
                maximum = Vector3.Max(maximum, point);
            }
        }
        Vector3 anchor = (minimum + maximum) * .5f;
        if (text.horizontalAlignment == HorizontalAlignmentOptions.Left) anchor.x = minimum.x;
        else if (text.horizontalAlignment == HorizontalAlignmentOptions.Right) anchor.x = maximum.x;
        if (text.verticalAlignment == VerticalAlignmentOptions.Top) anchor.y = maximum.y;
        else if (text.verticalAlignment == VerticalAlignmentOptions.Bottom) anchor.y = minimum.y;
        return anchor;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new BuildFailedException(message);
    }
}
