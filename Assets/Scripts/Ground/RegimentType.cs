using UnityEngine;

public enum GroundRole { Infantry, Armor, Artillery }

public enum GroundAbility { None, Grenade, Smoke, Entrench, Overcharge, Barrage, Charge, Repair, Emp, Rally, Unload }

[CreateAssetMenu(fileName = "Regiment", menuName = "Osiris/Regiment")]
public class RegimentType : ScriptableObject
{
    public string displayName;
    [TextArea] public string description;
    public GroundRole role = GroundRole.Infantry;
    [Min(0)] public int cost = 150;
    [Min(0f)] public float buildTime = 15f;
    [Min(0f)] public float power = 100f;
    [Min(0)] public int populationCost = 1;

    [Tooltip("Fielded by empires that fly Avanti hulls; otherwise by human empires.")]
    public bool avanti;
    [Tooltip("Raised by planets on their own to hold their sectors. Never trained or embarked.")]
    public bool militia;
    [Min(0)] public int eraFrom;

    [Header("Ground battle")]
    public GameObject modelPrefab;
    [Min(1)] public int squadSize = 6;
    [Min(1f)] public float modelHealth = 60f;
    [Min(0f)] public float damage = 6f;
    [Min(0.1f)] public float fireInterval = 1f;
    [Min(1f)] public float range = 22f;
    [Min(0.5f)] public float speed = 5f;
    [Range(0f, 0.9f)] public float armor;
    [Min(0f)] public float splash;
    public float formationSpacing = 1.6f;
    [Min(5f)] public float sight = 32f;
    public GroundAbility[] abilities = new GroundAbility[0];

    [Header("Kind")]
    public bool trainable = true;
    public bool hover;
    public bool walker;
    public bool mechanical;
    [Min(0)] public int carryCapacity;
    public bool commander;
    public bool beast;
    public bool civilian;
    public bool partisan;
    [Range(0f, 2f)] public float shield;

    public bool Vehicle => role != GroundRole.Infantry;
    public bool CanGarrison => role == GroundRole.Infantry && !beast && !civilian;

    public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
}
