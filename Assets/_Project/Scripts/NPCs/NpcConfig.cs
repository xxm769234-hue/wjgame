using UnityEngine;

[CreateAssetMenu(fileName = "NpcConfig", menuName = "Game/NPC Config")]
public sealed class NpcConfig : ScriptableObject
{
    [Header("Identity")]
    public int npcId;
    public string npcName = "居民";
    public string role = "居民";
    [TextArea] public string description;

    [Header("Visual")]
    public Sprite npcSprite;
    public Color fallbackColor = new Color(0.34f, 0.66f, 0.96f, 1f);
    [Min(0.01f)] public float visualScale = 0.85f;
    public Vector2 visualOffset = new Vector2(0.85f, 0.15f);

    [Header("Residence")]
    public string requiredBuildingType;
    [Min(0f)] public float produceBonusRate;
    public bool canAssign = true;
    public string disabledReason;

    public string ProductionBonusLabel => produceBonusRate > 0f
        ? $"产量加成 +{produceBonusRate * 100f:0.##}%" : "无额外增产";
}
