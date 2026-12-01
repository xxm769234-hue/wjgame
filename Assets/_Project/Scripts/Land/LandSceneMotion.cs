using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public static class LandSceneMotion
{
    private static readonly Dictionary<Sprite, Material> worldMaterials = new Dictionary<Sprite, Material>();
    private static readonly Dictionary<Sprite, Material> imageMaterials = new Dictionary<Sprite, Material>();
    private static Material defaultSpriteMaterial;
    private static readonly HashSet<string> AnimatedTerrains = new HashSet<string>
        { "Grassland", "Forest", "Ocean", "Mountain", "Volcano", "Snowfield" };
    private static readonly Dictionary<string, ContentRequest> pendingAnimations = new Dictionary<string, ContentRequest>();
    private static readonly Dictionary<string, LandSceneAnimation> animations = new Dictionary<string, LandSceneAnimation>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (Material material in worldMaterials.Values) if (material != null) Object.Destroy(material);
        foreach (Material material in imageMaterials.Values) if (material != null) Object.Destroy(material);
        if (defaultSpriteMaterial != null) Object.Destroy(defaultSpriteMaterial);
        defaultSpriteMaterial = null;
        worldMaterials.Clear();
        imageMaterials.Clear();
        animations.Clear();
        pendingAnimations.Clear();
    }

    public static Material ForImage(Sprite scene) => Resolve(scene, imageMaterials, "LandImage");

    public static void Apply(Image target, Sprite scene)
    {
        target.material = ForImage(scene);
        WhenReady(scene, "LandImage", () =>
        {
            if (target != null && target.sprite == scene) target.material = ForImage(scene);
        });
    }

    public static void Apply(SpriteRenderer target, Sprite scene)
    {
        if (defaultSpriteMaterial == null) defaultSpriteMaterial = new Material(Shader.Find("Sprites/Default"));
        target.sharedMaterial = Resolve(scene, worldMaterials, "LandSprite") ?? defaultSpriteMaterial;
        WhenReady(scene, "LandSprite", () =>
        {
            if (target != null && target.sprite == scene)
                target.sharedMaterial = Resolve(scene, worldMaterials, "LandSprite") ?? defaultSpriteMaterial;
        });
    }

    private static void WhenReady(Sprite scene, string shaderName, System.Action apply)
    {
        if (scene == null) return;
        ContentRequest animation = LoadAnimation(scene);
        if (animation != null) animation.completed += request => { if (request.asset != null) apply(); };
        string shaderKey = "LandMotion/" + shaderName;
        if (GameContent.Load<Shader>(shaderKey) == null)
            GameContent.LoadAsync<Shader>(shaderKey).completed += request => { if (request.asset != null) apply(); };
    }

    private static ContentRequest LoadAnimation(Sprite scene)
    {
        if (scene == null || !AnimatedTerrains.Contains(scene.name) || animations.ContainsKey(scene.name)) return null;
        if (pendingAnimations.TryGetValue(scene.name, out ContentRequest pending)) return pending;
        pending = GameContent.LoadAsync<LandSceneAnimation>("LandMotion/Clips/" + scene.name);
        pendingAnimations[scene.name] = pending;
        string key = scene.name;
        pending.completed += request =>
        {
            if (!pendingAnimations.TryGetValue(key, out ContentRequest current) || current != request) return;
            pendingAnimations.Remove(key);
            if (!(request.asset is LandSceneAnimation clip) || !clip.IsValid) return;
            animations[key] = clip;
            if (scene == null) return;
            ReleaseMaterial(worldMaterials, scene);
            ReleaseMaterial(imageMaterials, scene);
        };
        return pending;
    }

    private static void ReleaseMaterial(Dictionary<Sprite, Material> cache, Sprite scene)
    {
        if (cache.TryGetValue(scene, out Material material) && material != null) Object.Destroy(material);
        cache.Remove(scene);
    }

    private static Material Resolve(Sprite scene, Dictionary<Sprite, Material> cache, string shaderName)
    {
        if (scene == null) return null;
        if (cache.TryGetValue(scene, out var material) && material != null) return material;
        Shader shader = GameContent.Load<Shader>("LandMotion/" + shaderName);
        if (shader == null || !shader.isSupported) return null;
        animations.TryGetValue(scene.name, out LandSceneAnimation animation);
        if (animation == null && AnimatedTerrains.Contains(scene.name))
            animation = GameContent.Load<LandSceneAnimation>("LandMotion/Clips/" + scene.name);
        if (animation != null && animation.IsValid)
        {
            animations[scene.name] = animation;
            material = new Material(shader) { name = scene.name + " · " + shaderName };
            animation.Apply(material, scene);
            cache[scene] = material;
            return material;
        }
        var mask = GameContent.Load<Texture2D>("LandMotion/Masks/" + scene.name);
        if (mask != null)
        {
            material = new Material(shader) { name = scene.name + " · " + shaderName };
            material.SetTexture("_MotionMask", mask);
            cache[scene] = material;
        }
        return material;
    }
}
