using UnityEngine;

public sealed class LandSceneAnimation : ScriptableObject
{
    public Texture2D atlas;
    public int columns;
    public int rows;
    public int frameCount;
    public float duration;
    public Vector2 cellSize;
    public Vector2 frameSize;

    public bool IsValid => atlas != null && columns > 0 && rows > 0 && frameCount > 1
        && frameCount <= columns * rows && duration > 0f;

    public void Apply(Material material, Sprite scene)
    {
        material.EnableKeyword("LAND_FRAME_ANIMATION");
        material.SetTexture("_AnimationAtlas", atlas);
        material.SetVector("_AnimationLayout", new Vector4(columns, rows, frameCount, duration));
        Vector2 importedCell = new Vector2(atlas.width / (float)columns, atlas.height / (float)rows);
        Vector2 importedFrame = new Vector2(importedCell.x * frameSize.x / cellSize.x,
            importedCell.y * frameSize.y / cellSize.y);
        material.SetVector("_AnimationCell", new Vector4(importedCell.x, importedCell.y, importedFrame.x, importedFrame.y));
        Rect rect = scene.textureRect;
        material.SetVector("_SceneUVRect", new Vector4(rect.x / scene.texture.width, rect.y / scene.texture.height,
            rect.width / scene.texture.width, rect.height / scene.texture.height));
    }
}
