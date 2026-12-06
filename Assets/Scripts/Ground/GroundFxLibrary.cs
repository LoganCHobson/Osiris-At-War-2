using UnityEngine;

[CreateAssetMenu(fileName = "FxLibrary", menuName = "Osiris/Ground Fx Library")]
public class GroundFxLibrary : ScriptableObject
{
    [Header("Guns")]
    public ParticleSystem muzzleSmall;
    public Material shieldMaterial;
    public ParticleSystem muzzleHeavy;
    public ParticleSystem impactDirt;
    public ParticleSystem impactSand;
    public ParticleSystem impactMetal;
    public ParticleSystem impactSoft;
    public ParticleSystem sparks;
    public Material boltFallback;

    [Header("Explosions")]
    public ParticleSystem blastSmall;
    public ParticleSystem blastMedium;
    public ParticleSystem blastLarge;
    public ParticleSystem blastHuge;
    public ParticleSystem blastEnergy;
    public ParticleSystem dustBurst;
    public ParticleSystem groundSmoke;

    [Header("Burning and trails")]
    public ParticleSystem fire;
    public ParticleSystem fireSmall;
    public ParticleSystem shellTrail;

    [Header("Craft")]
    public GameObject humanBomber;
    public GameObject avantiBomber;
    public Material engineTrail;
    public Material scorch;

    public static GroundFxLibrary Load() => Resources.Load<GroundFxLibrary>("Ground/FxLibrary");
}
