using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public static partial class GroundWarSetup
{
    private const string GroundMaterialFolder = "Assets/Art/Materials/Ground";
    private const string GroundMeshFolder = "Assets/Art/Models/Ground";
    private const string GroundPrefabFolder = "Assets/Prefabs/Ground";
    private const string GroundScenePath = "Assets/Scenes/GroundBattle.unity";
    private const string HudPath = PrefabFolder + "/GroundHudCanvas.prefab";
    private const string PromptPath = PrefabFolder + "/GroundAssaultPromptCanvas.prefab";

    private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

    [MenuItem("Osiris/Ground War/Build Ground Battle Scene")]
    public static void BuildGroundBattle()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory(GroundMaterialFolder);
        Directory.CreateDirectory(GroundMeshFolder);
        Directory.CreateDirectory(GroundPrefabFolder);
        Directory.CreateDirectory(PrefabFolder);
        AssetDatabase.Refresh();
        materials.Clear();

        GroundRoster roster = AssetDatabase.LoadAssetAtPath<GroundRoster>(RosterPath);
        if (roster == null)
        {
            CreateRegiments();
            roster = AssetDatabase.LoadAssetAtPath<GroundRoster>(RosterPath);
        }
        ConfigureRegiments(roster);

        GameObject[] props = new GameObject[System.Enum.GetValues(typeof(GroundPropKind)).Length];
        foreach (GroundPropKind kind in System.Enum.GetValues(typeof(GroundPropKind))) props[(int)kind] = BuildProp(kind);
        ObjectiveStructure[] objectives = new ObjectiveStructure[System.Enum.GetValues(typeof(ObjectiveKind)).Length];
        foreach (ObjectiveKind kind in System.Enum.GetValues(typeof(ObjectiveKind))) objectives[(int)kind] = BuildObjective(kind);
        StrategicPoint point = BuildStrategicPoint();
        Squad squad = BuildSquadRoot();
        GameObject hud = BuildHud();

        BuildScene(props, objectives, point, squad, hud);
        AssetDatabase.SaveAssets();
        Debug.Log("[Ground] Ground battle scene built at " + GroundScenePath);
    }

    [MenuItem("Osiris/Ground War/Build Assault Prompt")]
    public static void BuildAssaultPrompt()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory(PrefabFolder);
        AssetDatabase.Refresh();
        GameObject prompt = SavePrefab(BuildPromptCanvas(), PromptPath);
        EditorSceneManager.OpenScene(MapScene, OpenSceneMode.Single);
        if (Object.FindFirstObjectByType<GroundAssaultPrompt>(FindObjectsInactive.Include) == null)
        {
            PrefabUtility.InstantiatePrefab(prompt);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }
    }

    private struct Combat
    {
        public int size;
        public float health, damage, interval, range, speed, armor, splash, spacing;
    }

    private static Combat CombatFor(RegimentType type)
    {
        if (type.civilian) return new Combat { size = 6, health = 25f, damage = 0f, interval = 1f, range = 4f, speed = 4.4f, spacing = 1.5f };
        if (type.beast) return new Combat { size = 3, health = 220f, damage = 18f, interval = 1.4f, range = 4f, speed = 7f, armor = 0.2f, spacing = 2.4f };
        if (type.partisan) return new Combat { size = 4, health = 55f, damage = 5f, interval = 1f, range = 20f, speed = 5.6f, spacing = 2f };
        if (type.commander)
            return type.avanti
                ? new Combat { size = 3, health = 200f, damage = 11f, interval = 1f, range = 24f, speed = 5f, armor = 0.3f, spacing = 2.2f }
                : new Combat { size = 3, health = 160f, damage = 9f, interval = 1f, range = 26f, speed = 5.6f, armor = 0.25f, spacing = 1.8f };
        if (type.carryCapacity > 0) return new Combat { size = 1, health = type.avanti ? 340f : 320f, damage = 12f, interval = 1.2f, range = 22f, speed = 9f, armor = 0.3f, spacing = 6f };
        if (type.walker) return new Combat { size = 1, health = 1500f, damage = 46f, interval = 1.3f, range = 38f, speed = 4.6f, armor = 0.6f, splash = 4f, spacing = 4.5f };
        if (type.mechanical) return new Combat { size = 4, health = 150f, damage = 8f, interval = 1f, range = 27f, speed = 4.5f, armor = 0.3f, spacing = 1.9f };
        switch (type.role)
        {
            case GroundRole.Armor:
                return type.hover
                    ? new Combat { size = 2, health = 380f, damage = 34f, interval = 2f, range = 30f, speed = 8f, armor = 0.4f, splash = 3f, spacing = 6f }
                    : new Combat { size = 2, health = 420f, damage = 34f, interval = 2.2f, range = 30f, speed = 6.5f, armor = 0.5f, splash = 3f, spacing = 5.5f };
            case GroundRole.Artillery:
                return new Combat { size = 2, health = 160f, damage = type.avanti ? 58f : 55f, interval = 4.5f, range = 55f, speed = type.hover ? 5f : 3.8f, armor = 0.15f, splash = 6f, spacing = 5f };
            default:
                if (type.militia)
                    return type.avanti
                        ? new Combat { size = 4, health = 70f, damage = 5f, interval = 1f, range = 20f, speed = 4.8f, armor = 0.1f, spacing = 2f }
                        : new Combat { size = 5, health = 45f, damage = 4f, interval = 1f, range = 20f, speed = 5.2f, spacing = 1.6f };
                return type.avanti
                    ? new Combat { size = 4, health = 110f, damage = 8f, interval = 1f, range = 22f, speed = 4.8f, armor = 0.2f, spacing = 2f }
                    : new Combat { size = 6, health = 60f, damage = 5f, interval = 1f, range = 22f, speed = 5.5f, spacing = 1.6f };
        }
    }

    private static void ConfigureRegiments(GroundRoster roster)
    {
        IEnumerable<RegimentType> all = roster.regiments.Concat(new[] { roster.partisans, roster.beasts, roster.humanCivilians }).Where(r => r != null).Distinct();
        foreach (RegimentType type in all)
        {
            Combat combat = CombatFor(type);
            type.squadSize = combat.size;
            type.modelHealth = combat.health;
            type.damage = combat.damage;
            type.fireInterval = combat.interval;
            type.range = combat.range;
            type.speed = combat.speed;
            type.armor = combat.armor;
            type.splash = combat.splash;
            type.formationSpacing = combat.spacing;
            type.modelPrefab = BuildUnitModel(type);
            EditorUtility.SetDirty(type);
        }
    }

    private static Material Mat(string name, System.Action<Material> setup)
    {
        if (materials.TryGetValue(name, out Material cached)) return cached;
        string path = $"{GroundMaterialFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = material == null;
        if (created) material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        setup(material);
        if (created) AssetDatabase.CreateAsset(material, path);
        else EditorUtility.SetDirty(material);
        materials[name] = material;
        return material;
    }

    private static Material Lit(string name, Color color, float smoothness = 0.2f, float metallic = 0f) => Mat(name, m =>
    {
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
    });

    private static Material Emissive(string name, Color color, Color emission) => Mat(name, m =>
    {
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.6f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", emission);
    });

    private static Material Transparent(string name, Color color) => Mat(name, m =>
    {
        m.shader = Shader.Find("Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
    });

    private static Material Opaque(string name, Color color) => Mat(name, m =>
    {
        m.shader = Shader.Find("Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", color);
    });

    private static Material PaintMat => Lit("GroundPaint", Color.white, 0.35f, 0.1f);
    private static Material MetalMat => Lit("GroundMetal", new Color(0.3f, 0.31f, 0.33f), 0.45f, 0.6f);
    private static Material StoneMat => Lit("GroundStone", new Color(0.45f, 0.42f, 0.38f), 0.1f);

    private static CombineInstance Ring(float inner, float outer, float y)
    {
        const int segments = 48;
        Vector3[] vertices = new Vector3[segments * 2];
        int[] triangles = new int[segments * 6];
        for (int i = 0; i < segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            vertices[i * 2] = direction * inner + Vector3.up * y;
            vertices[i * 2 + 1] = direction * outer + Vector3.up * y;
            int a = i * 2, b = (i * 2 + 2) % (segments * 2);
            triangles[i * 6] = a; triangles[i * 6 + 1] = b; triangles[i * 6 + 2] = a + 1;
            triangles[i * 6 + 3] = a + 1; triangles[i * 6 + 4] = b; triangles[i * 6 + 5] = b + 1;
        }
        Mesh mesh = new Mesh { vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return new CombineInstance { mesh = mesh, transform = Matrix4x4.identity };
    }

    private static Mesh SaveMesh(string name, List<CombineInstance> parts)
    {
        Mesh mesh = Combine(parts);
        mesh.name = name;
        string path = $"{GroundMeshFolder}/{name}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static GameObject Piece(Transform parent, string name, Mesh mesh, Material material, int layer = 0)
    {
        GameObject go = new GameObject(name) { layer = layer };
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return go;
    }

    private static CombineInstance C(PrimitiveType type, float x, float y, float z, float sx, float sy, float sz, float rx = 0f, float ry = 0f, float rz = 0f) =>
        Part(type, new Vector3(x, y, z), new Vector3(sx, sy, sz), new Vector3(rx, ry, rz));

    private static GameObject BuildUnitModel(RegimentType type)
    {
        string name = $"Unit_{type.name}";
        List<CombineInstance> paint = new List<CombineInstance>(), metal = new List<CombineInstance>(), glow = new List<CombineInstance>();
        const PrimitiveType Cube = PrimitiveType.Cube, Sphere = PrimitiveType.Sphere, Cyl = PrimitiveType.Cylinder, Cap = PrimitiveType.Capsule;

        if (type.beast)
        {
            paint.Add(C(Sphere, 0, 1.3f, 0, 1.3f, 1f, 2.4f));
            paint.Add(C(Sphere, 0, 1.6f, 1.4f, 0.8f, 0.7f, 0.9f));
            metal.Add(C(Cube, 0, 1.45f, 1.95f, 0.5f, 0.15f, 0.5f, 20f));
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? 0.5f : -0.5f, sz = i < 2 ? 0.8f : -0.8f;
                paint.Add(C(Cyl, sx, 0.5f, sz, 0.28f, 0.5f, 0.28f));
            }
            paint.Add(C(Cyl, 0, 1.4f, -1.6f, 0.15f, 0.8f, 0.15f, -60f));
        }
        else if (type.civilian)
        {
            paint.Add(C(Cap, 0, 0.85f, 0, 0.45f, 0.8f, 0.4f));
            metal.Add(C(Sphere, 0, 1.6f, 0, 0.32f, 0.32f, 0.32f));
            paint.Add(C(Cube, 0, 0.9f, -0.32f, 0.4f, 0.45f, 0.2f));
        }
        else if (type.partisan)
        {
            paint.Add(C(Cap, 0, 1.15f, 0, 0.55f, 1.1f, 0.5f));
            paint.Add(C(Sphere, 0, 2.2f, -0.05f, 0.5f, 0.55f, 0.5f));
            metal.Add(C(Cyl, 0.45f, 1.35f, 0.2f, 0.06f, 1.1f, 0.06f, 15f));
        }
        else if (type.commander)
        {
            if (type.avanti)
            {
                paint.Add(C(Cap, 0, 1.4f, 0, 0.75f, 1.35f, 0.65f));
                metal.Add(C(Cube, 0, 2.2f, 0, 1.5f, 0.3f, 0.6f));
                metal.Add(C(Cube, 0, 3.05f, 0, 0.12f, 0.7f, 0.65f));
                metal.Add(C(Cube, 0.65f, 1.6f, 0.25f, 0.08f, 1.8f, 0.12f, 20f));
                paint.Add(C(Cube, 0, 1.3f, -0.4f, 1f, 2f, 0.06f, -8f));
            }
            else
            {
                paint.Add(C(Cap, 0, 1f, 0, 0.6f, 0.95f, 0.5f));
                metal.Add(C(Sphere, 0, 1.95f, 0, 0.42f, 0.38f, 0.44f));
                metal.Add(C(Cube, 0, 1.4f, -0.32f, 0.55f, 0.65f, 0.3f));
                paint.Add(C(Cube, 0, 1.1f, -0.42f, 0.8f, 1.6f, 0.05f, -6f));
                metal.Add(C(Cyl, -0.1f, 2.6f, -0.45f, 0.04f, 0.9f, 0.04f));
            }
            glow.Add(C(Sphere, 0, type.avanti ? 3.6f : 2.5f, 0, 0.18f, 0.18f, 0.18f));
        }
        else if (type.carryCapacity > 0)
        {
            if (type.avanti)
            {
                paint.Add(C(Cube, 0, 1.6f, 0, 2.4f, 0.9f, 4.4f, 0, 0, 0));
                paint.Add(C(Cube, 0, 2.2f, 0.6f, 1.4f, 0.5f, 2.2f, 8f));
                metal.Add(C(Cube, 1.3f, 1.4f, -0.2f, 0.4f, 0.4f, 3.4f, 0, 6f, 0));
                metal.Add(C(Cube, -1.3f, 1.4f, -0.2f, 0.4f, 0.4f, 3.4f, 0, -6f, 0));
            }
            else
            {
                paint.Add(C(Cube, 0, 1.7f, 0, 2.6f, 1.3f, 4.6f));
                paint.Add(C(Cube, 0, 2.5f, 1.3f, 1.8f, 0.5f, 1.4f));
                metal.Add(C(Cube, 1.45f, 1.2f, 1.4f, 0.5f, 0.5f, 1.2f));
                metal.Add(C(Cube, -1.45f, 1.2f, 1.4f, 0.5f, 0.5f, 1.2f));
                metal.Add(C(Cube, 1.45f, 1.2f, -1.4f, 0.5f, 0.5f, 1.2f));
                metal.Add(C(Cube, -1.45f, 1.2f, -1.4f, 0.5f, 0.5f, 1.2f));
            }
            glow.Add(C(Cyl, 0.8f, 0.85f, 1.3f, 0.9f, 0.05f, 0.9f));
            glow.Add(C(Cyl, -0.8f, 0.85f, 1.3f, 0.9f, 0.05f, 0.9f));
            glow.Add(C(Cyl, 0.8f, 0.85f, -1.3f, 0.9f, 0.05f, 0.9f));
            glow.Add(C(Cyl, -0.8f, 0.85f, -1.3f, 0.9f, 0.05f, 0.9f));
        }
        else if (type.walker)
        {
            metal.Add(C(Cube, 0, 3.2f, 0, 1.3f, 0.5f, 0.8f));
            for (int leg = 0; leg < 2; leg++)
            {
                float sx = leg == 0 ? 1f : -1f;
                metal.Add(C(Sphere, 0.75f * sx, 3.1f, 0, 0.6f, 0.6f, 0.6f));
                metal.Add(C(Cube, 0.8f * sx, 2.55f, 0.15f, 0.55f, 1.2f, 0.65f, -12f));
                paint.Add(C(Cube, 0.82f * sx, 2.6f, 0.5f, 0.5f, 0.9f, 0.2f, -12f));
                metal.Add(C(Sphere, 0.82f * sx, 1.9f, 0.3f, 0.5f, 0.5f, 0.5f));
                paint.Add(C(Cube, 0.82f * sx, 1.95f, 0.55f, 0.5f, 0.55f, 0.25f));
                metal.Add(C(Cube, 0.85f * sx, 1.05f, 0.15f, 0.5f, 1.4f, 0.6f, 8f));
                paint.Add(C(Cube, 0.85f * sx, 1.1f, 0.47f, 0.52f, 1.1f, 0.2f, 8f));
                metal.Add(C(Cube, 0.85f * sx, 0.18f, 0.3f, 0.75f, 0.36f, 1.3f));
            }
            paint.Add(C(Cube, 0, 4.1f, 0.05f, 1.9f, 1.5f, 1.5f));
            paint.Add(C(Cube, 0, 4.5f, 0.72f, 1.7f, 0.8f, 0.35f, -20f));
            metal.Add(C(Cube, 0, 3.85f, 0.82f, 1.1f, 0.9f, 0.12f));
            metal.Add(C(Cube, 0, 4.2f, -0.85f, 1.4f, 1.2f, 0.5f));
            metal.Add(C(Cube, 0, 5.05f, 0.25f, 0.6f, 0.35f, 0.5f));
            for (int arm = 0; arm < 2; arm++)
            {
                float sx = arm == 0 ? 1f : -1f;
                paint.Add(C(Cube, 1.25f * sx, 4.75f, 0, 0.75f, 0.55f, 1f, 0f, 0f, -12f * sx));
                metal.Add(C(Sphere, 1.2f * sx, 4.5f, 0, 0.55f, 0.55f, 0.55f));
                metal.Add(C(Cube, 1.3f * sx, 3.95f, 0.05f, 0.4f, 1f, 0.4f));
                metal.Add(C(Sphere, 1.3f * sx, 3.4f, 0.1f, 0.38f, 0.38f, 0.38f));
                paint.Add(C(Cube, 1.3f * sx, 3.1f, 0.4f, 0.45f, 0.45f, 0.95f));
                metal.Add(C(Cube, 1.3f * sx, 3.05f, 0.95f, 0.35f, 0.35f, 0.3f));
            }
            metal.Add(C(Cube, 1.3f, 3.05f, 1.35f, 0.35f, 0.5f, 1.6f));
            metal.Add(C(Cyl, 1.3f, 3.1f, 2.6f, 0.24f, 0.55f, 0.24f, 90f));
            metal.Add(C(Cube, 1.3f, 2.65f, 1.25f, 0.22f, 0.4f, 0.35f));
            paint.Add(C(Cube, 1.3f, 3.35f, 1.2f, 0.3f, 0.12f, 1.1f));
            metal.Add(C(Cube, -1.3f, 5.2f, -0.1f, 0.6f, 0.45f, 0.75f));
            for (int tube = 0; tube < 4; tube++) glow.Add(C(Cube, -1.3f + (tube % 2 == 0 ? -0.14f : 0.14f), 5.2f + (tube < 2 ? 0.1f : -0.1f), 0.28f, 0.16f, 0.14f, 0.03f));
            glow.Add(C(Cube, 0, 4.25f, 0.9f, 0.8f, 0.08f, 0.03f));
            glow.Add(C(Cube, 0, 5.07f, 0.51f, 0.4f, 0.07f, 0.03f));
            glow.Add(C(Cube, 0, 4.2f, -1.11f, 0.6f, 0.5f, 0.03f));
        }
        else if (type.mechanical)
        {
            paint.Add(C(Cube, 0, 1.4f, 0, 0.62f, 0.72f, 0.4f));
            paint.Add(C(Cube, 0.4f, 1.66f, 0, 0.3f, 0.18f, 0.42f, 0f, 0f, -12f));
            paint.Add(C(Cube, -0.4f, 1.66f, 0, 0.3f, 0.18f, 0.42f, 0f, 0f, 12f));
            metal.Add(C(Cube, 0, 0.98f, 0, 0.46f, 0.2f, 0.3f));
            metal.Add(C(Cube, 0.17f, 0.5f, 0, 0.16f, 0.88f, 0.18f));
            metal.Add(C(Cube, -0.17f, 0.5f, 0, 0.16f, 0.88f, 0.18f));
            metal.Add(C(Cube, 0.41f, 1.28f, 0.12f, 0.13f, 0.7f, 0.13f, -20f));
            metal.Add(C(Cube, -0.41f, 1.28f, 0.12f, 0.13f, 0.7f, 0.13f, -20f));
            metal.Add(C(Cube, 0, 1.94f, 0.02f, 0.3f, 0.3f, 0.32f));
            metal.Add(C(Cube, 0, 1.4f, -0.28f, 0.42f, 0.5f, 0.18f));
            metal.Add(C(Cube, 0.24f, 1.18f, 0.55f, 0.11f, 0.15f, 1.05f));
            glow.Add(C(Cube, 0, 1.96f, 0.19f, 0.24f, 0.06f, 0.02f));
        }
        else if (type.hover && type.role == GroundRole.Armor)
        {
            paint.Add(C(Cube, 0, 1.5f, 0, 2.4f, 0.7f, 4f, 0, 0, 0));
            paint.Add(C(Cube, 0, 2.15f, -0.3f, 1.4f, 0.7f, 1.8f, 0, 45f, 0));
            metal.Add(C(Cube, 1.2f, 1.4f, 0.4f, 0.3f, 0.5f, 3.2f, 0, 8f, 0));
            metal.Add(C(Cube, -1.2f, 1.4f, 0.4f, 0.3f, 0.5f, 3.2f, 0, -8f, 0));
            metal.Add(C(Cyl, 0.35f, 2.2f, 1.6f, 0.2f, 1.2f, 0.2f, 90f));
            metal.Add(C(Cyl, -0.35f, 2.2f, 1.6f, 0.2f, 1.2f, 0.2f, 90f));
            glow.Add(C(Cyl, 0, 0.95f, 1.1f, 1.6f, 0.05f, 1.2f));
            glow.Add(C(Cyl, 0, 0.95f, -1.1f, 1.6f, 0.05f, 1.2f));
        }
        else if (type.role == GroundRole.Armor && !type.avanti)
        {
            paint.Add(C(Cube, 0, 0.8f, 0, 2.6f, 0.9f, 3.8f));
            paint.Add(C(Cube, 0, 1.55f, -0.2f, 1.6f, 0.7f, 1.8f));
            metal.Add(C(Cube, 1.4f, 0.45f, 0, 0.6f, 0.9f, 4f));
            metal.Add(C(Cube, -1.4f, 0.45f, 0, 0.6f, 0.9f, 4f));
            metal.Add(C(Cyl, 0, 1.6f, 1.6f, 0.25f, 1.3f, 0.25f, 90f));
        }
        else if (type.role == GroundRole.Armor)
        {
            paint.Add(C(Cube, 0, 3.3f, 0, 1.6f, 1.6f, 2.4f, 0, 0, 45f));
            paint.Add(C(Cube, 0, 4.4f, -0.3f, 0.2f, 0.9f, 1.4f));
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? 1f : -1f, sz = i < 2 ? 1f : -1f;
                metal.Add(C(Cyl, sx * 1.15f, 1.5f, sz * 0.9f, 0.3f, 1.6f, 0.3f, sz * -12f, 0, sx * 14f));
            }
            metal.Add(C(Cyl, 0.5f, 3.2f, 1.7f, 0.3f, 1.1f, 0.3f, 90f));
            metal.Add(C(Cyl, -0.5f, 3.2f, 1.7f, 0.3f, 1.1f, 0.3f, 90f));
        }
        else if (type.role == GroundRole.Artillery && !type.avanti)
        {
            paint.Add(C(Cube, 0, 0.6f, -0.3f, 2f, 0.6f, 2.4f));
            paint.Add(C(Cube, 0, 1.2f, 0.1f, 1f, 0.6f, 1.2f));
            metal.Add(C(Cyl, 1.15f, 0.55f, -0.3f, 1.1f, 0.12f, 1.1f, 0, 0, 90f));
            metal.Add(C(Cyl, -1.15f, 0.55f, -0.3f, 1.1f, 0.12f, 1.1f, 0, 0, 90f));
            metal.Add(C(Cyl, 0, 2.1f, 1.4f, 0.3f, 1.6f, 0.3f, 55f));
        }
        else if (type.role == GroundRole.Artillery)
        {
            float lift = type.hover ? 0.9f : 0f;
            paint.Add(C(Cube, 0, 0.5f + lift, 0, 2f, 0.6f, 2f, 0, 45f, 0));
            paint.Add(C(Sphere, 0, 2.2f + lift, 0.5f, 1.6f, 1.6f, 0.5f, -30f));
            metal.Add(C(Cyl, 0.7f, 1.3f + lift, 0, 0.2f, 0.9f, 0.2f));
            metal.Add(C(Cyl, -0.7f, 1.3f + lift, 0, 0.2f, 0.9f, 0.2f));
            metal.Add(C(Cyl, 0, 2.4f + lift, 1.1f, 0.25f, 0.6f, 0.25f, 60f));
            if (type.hover) glow.Add(C(Cyl, 0, 0.55f, 0, 1.8f, 0.05f, 1.8f));
        }
        else if (type.avanti)
        {
            paint.Add(C(Cap, 0, 1.25f, 0, 0.6f, 1.2f, 0.55f));
            metal.Add(C(Cube, 0, 1.95f, 0, 1.15f, 0.25f, 0.5f));
            metal.Add(C(Cube, 0, 2.65f, 0, 0.1f, 0.5f, 0.55f));
            metal.Add(C(Cyl, 0.5f, 1.45f, 0.2f, 0.07f, 1.4f, 0.07f, 10f));
            if (type.militia) paint.Add(C(Cube, -0.45f, 1.3f, 0.15f, 0.12f, 0.9f, 0.6f));
        }
        else
        {
            paint.Add(C(Cap, 0, 0.9f, 0, 0.5f, 0.85f, 0.45f));
            metal.Add(C(Sphere, 0, 1.75f, 0, 0.38f, 0.34f, 0.4f));
            metal.Add(C(Cube, 0.22f, 1.1f, 0.38f, 0.08f, 0.1f, 0.9f));
            if (!type.militia) metal.Add(C(Cube, 0, 1.15f, -0.3f, 0.45f, 0.55f, 0.25f));
        }

        GameObject root = new GameObject(name);
        Material skin = type.beast ? Lit("GroundBeastHide", new Color(0.36f, 0.3f, 0.24f), 0.15f) : PaintMat;
        Piece(root.transform, type.beast ? "Hide" : "Paint", SaveMesh(name + "_Paint", paint), skin);
        Piece(root.transform, "Metal", SaveMesh(name + "_Metal", metal), type.beast ? Lit("GroundBone", new Color(0.85f, 0.8f, 0.68f), 0.3f) : MetalMat);
        if (glow.Count > 0)
        {
            Color tone = type.avanti ? new Color(0.4f, 1f, 0.92f) : new Color(1f, 0.86f, 0.68f);
            GameObject light = Piece(root.transform, "Glow", SaveMesh(name + "_Glow", glow), Emissive(type.avanti ? "GroundHoverAvanti" : "GroundHoverHuman", tone, tone * 2.2f));
            light.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
        return SavePrefab(root, $"{GroundPrefabFolder}/{name}.prefab");
    }

    private static GameObject BuildProp(GroundPropKind kind)
    {
        string name = $"Prop_{kind}";
        int layer = LayerMask.NameToLayer("Ground");
        List<CombineInstance> body = new List<CombineInstance>(), accent = new List<CombineInstance>();
        string accentName = "Metal";
        Material accentMat = MetalMat;
        const PrimitiveType Cube = PrimitiveType.Cube, Sphere = PrimitiveType.Sphere, Cyl = PrimitiveType.Cylinder;

        switch (kind)
        {
            case GroundPropKind.Rock:
                body.Add(C(Sphere, 0, 0.25f, 0, 1.3f, 0.8f, 1f, 10f, 20f, 5f));
                body.Add(C(Sphere, 0.45f, 0.15f, 0.3f, 0.6f, 0.45f, 0.55f));
                break;
            case GroundPropKind.Boulders:
                body.Add(C(Sphere, -0.4f, 0.25f, 0, 0.8f, 0.7f, 0.8f));
                body.Add(C(Sphere, 0.45f, 0.2f, 0.25f, 0.65f, 0.55f, 0.6f));
                body.Add(C(Sphere, 0.1f, 0.2f, -0.5f, 0.55f, 0.5f, 0.6f));
                break;
            case GroundPropKind.Spire:
                body.Add(C(Cyl, 0, 0.9f, 0, 0.75f, 0.9f, 0.7f));
                body.Add(C(Cyl, 0.05f, 2.1f, 0, 0.5f, 0.6f, 0.48f, 4f));
                body.Add(C(Cyl, 0.1f, 2.9f, 0, 0.28f, 0.4f, 0.26f, 8f));
                break;
            case GroundPropKind.Ruin:
                body.Add(C(Cube, 0, 0.6f, 0, 2.2f, 1.2f, 0.3f));
                body.Add(C(Cube, -1f, 0.9f, 0.6f, 0.3f, 1.8f, 1.4f));
                body.Add(C(Cube, 0.7f, 1.35f, 0, 0.8f, 0.5f, 0.3f));
                body.Add(C(Cube, 0.6f, 0.15f, 0.8f, 1f, 0.3f, 0.8f, 0, 25f, 0));
                accent.Add(C(Cube, 0.2f, 1.3f, 0.2f, 0.08f, 1.2f, 0.08f, 20f, 0, 15f));
                break;
            case GroundPropKind.Wreck:
                accent.Add(C(Cube, 0, 0.45f, 0, 0.9f, 0.6f, 2f, 8f, 0, 18f));
                accent.Add(C(Cube, 0.6f, 0.3f, -0.9f, 0.5f, 0.15f, 0.9f, 0, 30f, -10f));
                accent.Add(C(Cyl, -0.2f, 0.5f, 1f, 0.3f, 0.3f, 0.3f, 80f));
                body.Add(C(Sphere, 0, 0.05f, 0, 1.6f, 0.2f, 2.4f));
                break;
            case GroundPropKind.Tree:
                body.Add(C(Cyl, 0, 0.8f, 0, 0.22f, 0.8f, 0.22f));
                accent.Add(C(Sphere, 0, 2f, 0, 1.4f, 1.6f, 1.4f));
                accent.Add(C(Sphere, 0.3f, 2.8f, 0.1f, 0.9f, 1f, 0.9f));
                accentName = "Foliage";
                accentMat = Lit("GroundFoliage", new Color(0.2f, 0.35f, 0.15f), 0.05f);
                break;
            case GroundPropKind.Crystal:
                accent.Add(C(Cube, 0, 1f, 0, 0.4f, 2f, 0.4f, 8f, 45f, 6f));
                accent.Add(C(Cube, 0.4f, 0.6f, 0.2f, 0.3f, 1.2f, 0.3f, -15f, 30f, -20f));
                accent.Add(C(Cube, -0.35f, 0.5f, -0.2f, 0.25f, 1f, 0.25f, 20f, 10f, 25f));
                body.Add(C(Sphere, 0, 0.05f, 0, 1.2f, 0.3f, 1.2f));
                accentName = "Glow";
                accentMat = Emissive("GroundCrystal", new Color(0.6f, 0.8f, 1f), new Color(0.3f, 0.5f, 0.9f));
                break;
        }

        GameObject root = new GameObject(name) { layer = layer };
        Mesh bodyMesh = SaveMesh(name + "_Body", body);
        Piece(root.transform, "Body", bodyMesh, StoneMat, layer).AddComponent<MeshCollider>().sharedMesh = bodyMesh;
        if (accent.Count > 0)
        {
            Mesh accentMesh = SaveMesh(name + "_" + accentName, accent);
            Piece(root.transform, accentName, accentMesh, accentMat, layer).AddComponent<MeshCollider>().sharedMesh = accentMesh;
        }
        NavMeshModifier modifier = root.AddComponent<NavMeshModifier>();
        modifier.overrideArea = true;
        modifier.area = 1;
        root.AddComponent<CoverProp>();
        if (kind == GroundPropKind.Ruin)
        {
            GroundGarrison garrison = root.AddComponent<GroundGarrison>();
            garrison.capacity = 1;
            garrison.protection = GroundBattleRules.GarrisonProtection;
            garrison.firePorts = true;
        }
        return SavePrefab(root, $"{GroundPrefabFolder}/{name}.prefab");
    }

    private static ObjectiveStructure BuildObjective(ObjectiveKind kind)
    {
        string name = $"Objective_{kind}";
        int layer = LayerMask.NameToLayer("Ground");
        List<CombineInstance> paint = new List<CombineInstance>(), metal = new List<CombineInstance>();
        const PrimitiveType Cube = PrimitiveType.Cube, Cyl = PrimitiveType.Cylinder, Sphere = PrimitiveType.Sphere;
        float radius = 5f;
        Vector3 footprint = new Vector3(8f, 4f, 8f);

        switch (kind)
        {
            case ObjectiveKind.Headquarters:
                paint.Add(C(Cube, 0, 3f, 0, 12f, 6f, 10f));
                paint.Add(C(Cube, 0, 7f, -1f, 7f, 2f, 6f));
                metal.Add(C(Cyl, 4.5f, 6f, 3f, 2.4f, 6f, 2.4f));
                metal.Add(C(Cyl, 4.5f, 13.5f, 3f, 0.2f, 1.5f, 0.2f));
                metal.Add(C(Sphere, -3.5f, 8.6f, -1f, 2.4f, 1f, 2.4f));
                radius = 8f;
                footprint = new Vector3(13f, 8f, 11f);
                break;
            case ObjectiveKind.Barracks:
                paint.Add(C(Cube, 0, 1.75f, 0, 10f, 3.5f, 5f));
                metal.Add(C(Cube, 0, 3.7f, 0, 10.4f, 0.4f, 5.4f));
                metal.Add(C(Cube, 0, 1.2f, 2.6f, 2f, 2.4f, 0.2f));
                radius = 6f;
                footprint = new Vector3(10.5f, 4f, 5.5f);
                break;
            case ObjectiveKind.LandingPad:
                metal.Add(C(Cyl, 0, 0.15f, 0, 16f, 0.15f, 16f));
                paint.Add(C(Cyl, 0, 0.32f, 0, 10f, 0.02f, 10f));
                metal.Add(C(Cube, 7.5f, 1.5f, 7.5f, 0.6f, 3f, 0.6f));
                metal.Add(C(Cube, -7.5f, 1.5f, 7.5f, 0.6f, 3f, 0.6f));
                metal.Add(C(Cube, 7.5f, 1.5f, -7.5f, 0.6f, 3f, 0.6f));
                metal.Add(C(Cube, -7.5f, 1.5f, -7.5f, 0.6f, 3f, 0.6f));
                radius = 8f;
                break;
            case ObjectiveKind.Crane:
                metal.Add(C(Cube, 0, 7f, 0, 1.2f, 14f, 1.2f));
                metal.Add(C(Cube, 0, 14f, 3f, 1f, 1f, 12f));
                metal.Add(C(Cube, 0, 13f, 9f, 0.1f, 2f, 0.1f));
                metal.Add(C(Cube, 0, 0.5f, 0, 4f, 1f, 4f));
                paint.Add(C(Cube, 0, 12.6f, -1.6f, 2f, 1.8f, 2f));
                radius = 4f;
                footprint = new Vector3(4f, 3f, 4f);
                break;
            case ObjectiveKind.Factory:
                paint.Add(C(Cube, 0, 2.5f, 0, 9f, 5f, 8f));
                paint.Add(C(Cube, -2f, 5.6f, 0, 4f, 1.2f, 8f));
                metal.Add(C(Cyl, 2.5f, 6f, 2.2f, 1.2f, 4f, 1.2f));
                metal.Add(C(Cyl, 2.5f, 6f, -2.2f, 1.2f, 4f, 1.2f));
                metal.Add(C(Cyl, -4.8f, 1.5f, 0, 2.5f, 1.5f, 2.5f));
                radius = 6f;
                footprint = new Vector3(9.5f, 6f, 8.5f);
                break;
            case ObjectiveKind.Airfield:
                paint.Add(C(Cyl, 0, 1.2f, 0, 8f, 5f, 6f, 90f));
                metal.Add(C(Cube, 0, 0.3f, 0, 9f, 0.6f, 10.4f));
                metal.Add(C(Cube, 0, 0.05f, -11f, 34f, 0.1f, 5f));
                paint.Add(C(Cube, 0, 0.12f, -11f, 30f, 0.04f, 0.4f));
                metal.Add(C(Cube, 6.5f, 3.5f, 4.5f, 1.4f, 7f, 1.4f));
                paint.Add(C(Cube, 6.5f, 7.6f, 4.5f, 3f, 1.6f, 3f));
                metal.Add(C(Cyl, 6.5f, 9f, 4.5f, 0.1f, 1.2f, 0.1f));
                radius = 7f;
                footprint = new Vector3(10.5f, 5f, 9f);
                break;
            case ObjectiveKind.Camp:
                metal.Add(C(Cube, 0, 1.6f, 7f, 14f, 3.2f, 0.2f));
                metal.Add(C(Cube, 0, 1.6f, -7f, 14f, 3.2f, 0.2f));
                metal.Add(C(Cube, 7f, 1.6f, 0, 0.2f, 3.2f, 14f));
                metal.Add(C(Cube, -7f, 1.6f, 2.5f, 0.2f, 3.2f, 9f));
                metal.Add(C(Cube, 6.6f, 4.5f, 6.6f, 1.2f, 0.8f, 1.2f));
                metal.Add(C(Cube, 6.6f, 2.2f, 6.6f, 0.3f, 4.4f, 0.3f));
                metal.Add(C(Cube, -6.6f, 4.5f, -6.6f, 1.2f, 0.8f, 1.2f));
                metal.Add(C(Cube, -6.6f, 2.2f, -6.6f, 0.3f, 4.4f, 0.3f));
                paint.Add(C(Cube, -2.5f, 1.1f, 2.5f, 4f, 2.2f, 3f));
                paint.Add(C(Cube, 2.5f, 1.1f, -2f, 4f, 2.2f, 3f));
                radius = 9f;
                break;
            case ObjectiveKind.Gun:
                paint.Add(C(Cyl, 0, 0.75f, 0, 5f, 0.75f, 5f));
                paint.Add(C(Cube, 0, 2.2f, 0, 2.6f, 1.6f, 3f));
                metal.Add(C(Cyl, 0.5f, 4.2f, 2.6f, 0.6f, 3f, 0.6f, 60f));
                metal.Add(C(Cyl, -0.5f, 4.2f, 2.6f, 0.6f, 3f, 0.6f, 60f));
                radius = 4f;
                footprint = new Vector3(5f, 3f, 5f);
                break;
        }

        GameObject root = new GameObject(name) { layer = layer };
        ObjectiveStructure structure = root.AddComponent<ObjectiveStructure>();
        structure.kind = kind;
        structure.radius = radius;

        GameObject intact = new GameObject("Intact") { layer = layer };
        intact.transform.SetParent(root.transform, false);
        GameObject paintPiece = Piece(intact.transform, "Paint", SaveMesh(name + "_Paint", paint), PaintMat, layer);
        Piece(intact.transform, "Metal", SaveMesh(name + "_Metal", metal), MetalMat, layer);
        structure.intact = intact;
        structure.paint = new Renderer[] { paintPiece.GetComponent<Renderer>() };

        if (kind != ObjectiveKind.LandingPad && kind != ObjectiveKind.Camp)
        {
            GameObject marker = Piece(root.transform, "Marker", SaveMesh("Objective_Marker", new List<CombineInstance>
            {
                C(Cyl, 0, 0, 0, 0.5f, 3f, 0.5f),
                C(Sphere, 0, -3.6f, 0, 1.4f, 1.4f, 1.4f)
            }), Emissive("GroundObjectiveMarker", new Color(1f, 0.3f, 0.2f), new Color(2.4f, 0.5f, 0.3f)), layer);
            marker.transform.localPosition = new Vector3(0f, footprint.y + 9f, 0f);
            marker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            marker.SetActive(false);
            structure.marker = marker;

            BoxCollider box = intact.AddComponent<BoxCollider>();
            box.size = footprint;
            box.center = new Vector3(0f, footprint.y * 0.5f, 0f);
            NavMeshModifier modifier = intact.AddComponent<NavMeshModifier>();
            modifier.overrideArea = true;
            modifier.area = 1;

            List<CombineInstance> rubble = new List<CombineInstance>();
            System.Random rng = new System.Random((int)kind * 17 + 3);
            for (int i = 0; i < 9; i++)
            {
                float rx = ((float)rng.NextDouble() - 0.5f) * footprint.x, rz = ((float)rng.NextDouble() - 0.5f) * footprint.z;
                float s = 0.8f + (float)rng.NextDouble() * 1.8f;
                rubble.Add(C(Cube, rx, s * 0.3f, rz, s, s * 0.6f, s * 0.9f, (float)rng.NextDouble() * 40f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 30f));
            }
            GameObject rubbleRoot = new GameObject("Rubble") { layer = layer };
            rubbleRoot.transform.SetParent(root.transform, false);
            Piece(rubbleRoot.transform, "Debris", SaveMesh(name + "_Rubble", rubble), Lit("GroundScorched", new Color(0.12f, 0.11f, 0.1f), 0.05f), layer);
            rubbleRoot.SetActive(false);
            structure.rubble = rubbleRoot;
        }
        return SavePrefab(root, $"{GroundPrefabFolder}/{name}.prefab").GetComponent<ObjectiveStructure>();
    }

    private static StrategicPoint BuildStrategicPoint()
    {
        const PrimitiveType Cube = PrimitiveType.Cube, Cyl = PrimitiveType.Cylinder;
        GameObject root = new GameObject("StrategicPoint");
        StrategicPoint point = root.AddComponent<StrategicPoint>();
        Piece(root.transform, "Base", SaveMesh("Point_Base", new List<CombineInstance>
        {
            C(Cyl, 0, 0.15f, 0, 4f, 0.15f, 4f),
            C(Cyl, 0, 2.6f, 0, 0.15f, 2.6f, 0.15f)
        }), MetalMat);
        GameObject ring = Piece(root.transform, "PaintRing", SaveMesh("Point_Ring", new List<CombineInstance>
        {
            Ring(2.1f, 2.5f, 0.32f)
        }), PaintMat);
        GameObject flag = Piece(root.transform, "PaintFlag", SaveMesh("Point_Flag", new List<CombineInstance>
        {
            C(Cube, 0.85f, 0f, 0, 1.6f, 1f, 0.06f)
        }), PaintMat);
        flag.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        point.flag = flag.transform;
        point.paint = new Renderer[] { ring.GetComponent<Renderer>(), flag.GetComponent<Renderer>() };
        return SavePrefab(root, $"{GroundPrefabFolder}/StrategicPoint.prefab").GetComponent<StrategicPoint>();
    }

    private static Squad BuildSquadRoot()
    {
        GameObject root = new GameObject("Squad");
        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.baseOffset = 0f;
        agent.height = 2f;
        agent.radius = 1f;
        Squad squad = root.AddComponent<Squad>();

        GameObject ring = Piece(root.transform, "SelectionRing", SaveMesh("Squad_Ring", new List<CombineInstance>
        {
            Ring(2.55f, 3f, 0.2f)
        }), Transparent("GroundSelection", new Color(0.45f, 1f, 0.55f, 0.75f)));
        ring.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        squad.selectionRing = ring;

        GameObject bar = new GameObject("HealthBar");
        bar.transform.SetParent(root.transform, false);
        bar.transform.localScale = new Vector3(2.2f, 0.22f, 1f);
        Mesh quad = Primitive(PrimitiveType.Quad);
        GameObject back = Piece(bar.transform, "Back", quad, Opaque("GroundBarBack", new Color(0.05f, 0.05f, 0.05f)));
        back.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        GameObject fill = Piece(bar.transform, "Fill", quad, Opaque("GroundBarFill", new Color(0.35f, 0.95f, 0.45f)));
        fill.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        fill.transform.localPosition = new Vector3(0f, 0f, -0.01f);
        squad.healthBar = bar.transform;
        squad.healthFill = fill.transform;
        BuildSquadStatus(squad, bar.transform);
        return SavePrefab(root, $"{GroundPrefabFolder}/Squad.prefab").GetComponent<Squad>();
    }

    private static GameObject BuildFxPrefab(string name, PrimitiveType type, Material material)
    {
        GameObject root = new GameObject(name);
        GameObject piece = Piece(root.transform, "Body", Primitive(type), material);
        piece.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return SavePrefab(root, $"{GroundPrefabFolder}/{name}.prefab");
    }

    private static GameObject BuildDropPod()
    {
        GameObject root = new GameObject("DropPod");
        Piece(root.transform, "Paint", SaveMesh("DropPod_Paint", new List<CombineInstance>
        {
            C(PrimitiveType.Capsule, 0, 1.6f, 0, 1.4f, 1.6f, 1.4f),
        }), PaintMat);
        Piece(root.transform, "Metal", SaveMesh("DropPod_Metal", new List<CombineInstance>
        {
            C(PrimitiveType.Cube, 0.9f, 0.6f, 0, 0.15f, 1.2f, 0.8f),
            C(PrimitiveType.Cube, -0.9f, 0.6f, 0, 0.15f, 1.2f, 0.8f),
            C(PrimitiveType.Cube, 0, 0.6f, 0.9f, 0.8f, 1.2f, 0.15f),
            C(PrimitiveType.Cube, 0, 0.6f, -0.9f, 0.8f, 1.2f, 0.15f),
        }), MetalMat);
        return SavePrefab(root, $"{GroundPrefabFolder}/DropPod.prefab");
    }

    private static GameObject BuildHud()
    {
        RectTransform markerRoot = Node("MinimapMarker", null);
        markerRoot.sizeDelta = new Vector2(12f, 12f);
        Fill(markerRoot.gameObject, Color.white, false);
        RectTransform markerPrefab = SavePrefab(markerRoot.gameObject, PrefabFolder + "/GroundMinimapMarker.prefab").GetComponent<RectTransform>();

        GameObject root = new GameObject("GroundHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        GroundHud hud = root.AddComponent<GroundHud>();
        GroundSelection selection = root.AddComponent<GroundSelection>();

        BuildBattlePanel(root.transform, hud);

        RectTransform result = Node("ResultPanel", root.transform);
        result.anchorMin = result.anchorMax = new Vector2(0.5f, 0.5f);
        result.sizeDelta = new Vector2(600f, 300f);
        Fill(result.gameObject, UIKit.PanelColor, true);
        RectTransform resultTitle = Anchored("Title", result, new Vector2(0f, 0.72f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -12f));
        hud.resultTitle = Label(resultTitle, "Text", "Victory", 36f, UIKit.Accent, TextAlignmentOptions.Center);
        RectTransform resultDetail = Anchored("Detail", result, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), new Vector2(24f, 0f), new Vector2(-24f, 0f));
        hud.resultDetail = Label(resultDetail, "Text", "", 17f, UIKit.TextColor, TextAlignmentOptions.Center, true);
        hud.returnButton = PillButton(result, "Return", "Return to the galaxy", 17f, out _);
        BottomButton(hud.returnButton, new Vector2(-8f, 22f), new Vector2(1f, 0f), new Vector2(250f, 44f));
        hud.replayButton = PillButton(result, "Replay", "Watch replay", 17f, out _);
        BottomButton(hud.replayButton, new Vector2(8f, 22f), new Vector2(0f, 0f), new Vector2(200f, 44f));
        hud.resultPanel = result.gameObject;

        RectTransform briefing = Node("BriefingPanel", root.transform);
        briefing.anchorMin = briefing.anchorMax = new Vector2(0.5f, 0.5f);
        briefing.sizeDelta = new Vector2(980f, 600f);
        Fill(briefing.gameObject, UIKit.PanelColor, true);
        RectTransform briefTitle = Anchored("Title", briefing, new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -60f), new Vector2(-24f, -12f));
        hud.briefingTitle = Label(briefTitle, "Text", "Briefing", 28f, UIKit.Accent, TextAlignmentOptions.MidlineLeft);
        RectTransform briefText = Anchored("Text", briefing, Vector2.zero, Vector2.one, new Vector2(24f, 84f), new Vector2(-400f, -70f));
        hud.briefingText = Label(briefText, "Body", "", 16f, UIKit.TextColor, TextAlignmentOptions.TopLeft, true);
        RectTransform map = Node("Minimap", briefing);
        map.anchorMin = map.anchorMax = new Vector2(1f, 1f);
        map.pivot = new Vector2(1f, 1f);
        map.anchoredPosition = new Vector2(-24f, -70f);
        map.sizeDelta = new Vector2(350f, 350f);
        RawImage minimap = map.gameObject.AddComponent<RawImage>();
        minimap.raycastTarget = false;
        hud.minimap = minimap;
        hud.markerPrefab = markerPrefab;
        RectTransform zones = Node("LandingZones", briefing);
        zones.anchorMin = zones.anchorMax = new Vector2(1f, 1f);
        zones.pivot = new Vector2(1f, 1f);
        zones.anchoredPosition = new Vector2(-24f, -430f);
        zones.sizeDelta = new Vector2(350f, 40f);
        Strip(zones, 6f);
        hud.zoneButtons = new Button[3];
        hud.zoneLabels = new TMP_Text[3];
        for (int i = 0; i < 3; i++) hud.zoneButtons[i] = PillButton(zones, $"Zone{i + 1}", $"Zone {i + 1}", 14f, out hud.zoneLabels[i]);
        hud.startButton = PillButton(briefing, "Start", "Begin the landing", 18f, out hud.startLabel);
        BottomButton(hud.startButton, new Vector2(-24f, 22f), new Vector2(1f, 0f), new Vector2(350f, 46f), new Vector2(1f, 0f));
        hud.briefingPanel = briefing.gameObject;

        RectTransform replay = Node("ReplayPanel", root.transform);
        replay.anchorMin = replay.anchorMax = new Vector2(0.5f, 0f);
        replay.pivot = new Vector2(0.5f, 0f);
        replay.anchoredPosition = new Vector2(0f, 16f);
        replay.sizeDelta = new Vector2(820f, 120f);
        Fill(replay.gameObject, UIKit.PanelColor, true);
        RectTransform replayHead = Anchored("Head", replay, new Vector2(0f, 1f), Vector2.one, new Vector2(16f, -40f), new Vector2(-16f, -8f));
        hud.replayTitle = Label(replayHead, "Title", "Replay", 18f, UIKit.Accent, TextAlignmentOptions.MidlineLeft);
        hud.replayTime = Label(replayHead, "Time", "0:00 / 0:00", 15f, UIKit.TextColor, TextAlignmentOptions.MidlineRight);
        RectTransform sliderArea = Anchored("Timeline", replay, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(16f, -12f), new Vector2(-16f, 8f));
        hud.replaySlider = TimelineSlider(sliderArea);
        RectTransform replayButtons = Anchored("Buttons", replay, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 8f), new Vector2(-16f, 44f));
        Strip(replayButtons, 8f);
        hud.playButton = PillButton(replayButtons, "Play", "Pause", 14f, out hud.playLabel);
        hud.speedButton = PillButton(replayButtons, "Speed", "1x", 14f, out hud.speedLabel);
        hud.exitReplayButton = PillButton(replayButtons, "Exit", "Leave replay", 14f, out _);
        hud.replayPanel = replay.gameObject;

        RectTransform box = Node("SelectionBox", root.transform);
        Image boxImage = Fill(box.gameObject, new Color(0.4f, 1f, 0.5f, 0.15f), false);
        Outline outline = box.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.4f, 1f, 0.5f, 0.8f);
        boxImage.raycastTarget = false;
        selection.selectionBox = box;

        return SavePrefab(root, HudPath);
    }

    private static readonly Color HudPanel = new Color(0.025f, 0.035f, 0.055f, 0.84f);
    private static readonly Color HudButtonColor = new Color(0.1f, 0.13f, 0.18f, 0.96f);
    private static readonly Color HudEdge = new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.35f);
    private static readonly Color HudMuted = new Color(0.7f, 0.76f, 0.84f, 0.75f);

    private static Sprite Rounded() => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

    private static Image HudFill(GameObject target, Color color, bool raycast)
    {
        Image image = Fill(target, color, raycast);
        image.sprite = Rounded();
        image.type = Image.Type.Sliced;
        return image;
    }

    private static RectTransform HudCard(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, bool accentBar)
    {
        RectTransform card = Node(name, parent);
        card.anchorMin = card.anchorMax = anchor;
        card.pivot = anchor;
        card.anchoredPosition = position;
        card.sizeDelta = size;
        HudFill(card.gameObject, HudPanel, true);
        Outline edge = card.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(1f, 1f, 1f, 0.06f);
        edge.effectDistance = new Vector2(1f, -1f);
        if (accentBar)
        {
            RectTransform bar = Anchored("Accent", card, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 6f), new Vector2(4f, -6f));
            Fill(bar.gameObject, UIKit.Accent, false);
        }
        return card;
    }

    private static Button HudButton(Transform parent, string name, string text, float fontSize, out TMP_Text label, out Image cooldown)
    {
        RectTransform rect = Node(name, parent);
        Image background = HudFill(rect.gameObject, HudButtonColor, true);
        Outline edge = rect.gameObject.AddComponent<Outline>();
        edge.effectColor = HudEdge;
        edge.effectDistance = new Vector2(1f, -1f);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.45f, 1.4f, 1.3f, 1f);
        colors.pressedColor = new Color(1.9f, 1.6f, 1.1f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.55f, 0.55f, 0.58f, 1f);
        colors.colorMultiplier = 1.5f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        RectTransform overlay = Anchored("Cooldown", rect, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
        cooldown = Fill(overlay.gameObject, new Color(0f, 0f, 0f, 0.6f), false);
        cooldown.type = Image.Type.Filled;
        cooldown.fillMethod = Image.FillMethod.Vertical;
        cooldown.fillOrigin = (int)Image.OriginVertical.Top;
        cooldown.fillAmount = 0f;
        label = Label(rect, "Label", text, fontSize, Color.white, TextAlignmentOptions.Center, true);
        label.rectTransform.offsetMin = new Vector2(8f, 4f);
        label.rectTransform.offsetMax = new Vector2(-8f, -4f);
        label.fontStyle = FontStyles.Bold;
        label.lineSpacing = -8f;
        return button;
    }

    private static TMP_Text Stat(Transform parent, string name, string caption, out TMP_Text value)
    {
        RectTransform cell = Node(name, parent);
        TMP_Text title = Label(cell, "Caption", caption, 11f, HudMuted, TextAlignmentOptions.Top);
        title.characterSpacing = 6f;
        title.rectTransform.offsetMax = new Vector2(0f, -6f);
        value = Label(cell, "Value", "-", 22f, Color.white, TextAlignmentOptions.Bottom);
        value.fontStyle = FontStyles.Bold;
        value.rectTransform.offsetMin = new Vector2(0f, 4f);
        return title;
    }

    private static Image Bar(Transform parent, string name, string caption, Color color, float y)
    {
        RectTransform row = Anchored(name, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, y - 14f), new Vector2(0f, y));
        TMP_Text title = Label(row, "Caption", caption, 11f, HudMuted, TextAlignmentOptions.MidlineLeft);
        title.rectTransform.anchorMax = new Vector2(0f, 1f);
        title.rectTransform.offsetMax = new Vector2(70f, 0f);
        title.characterSpacing = 4f;
        RectTransform track = Anchored("Track", row, Vector2.zero, Vector2.one, new Vector2(74f, 3f), new Vector2(0f, -3f));
        Fill(track.gameObject, new Color(1f, 1f, 1f, 0.08f), false);
        RectTransform fillRect = Anchored("Fill", track, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image fill = Fill(fillRect.gameObject, color, false);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillAmount = 1f;
        return fill;
    }

    internal static void BuildBattlePanel(Transform root, GroundHud hud)
    {
        RectTransform battle = Anchored("BattlePanel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        battle.SetAsFirstSibling();
        hud.battlePanel = battle.gameObject;

        RectTransform mission = HudCard("MissionCard", battle, new Vector2(0f, 1f), new Vector2(18f, -18f), new Vector2(500f, 118f), true);
        RectTransform missionText = Anchored("Text", mission, Vector2.zero, Vector2.one, new Vector2(20f, 10f), new Vector2(-14f, -10f));
        VerticalLayoutGroup missionLayout = Column(missionText, 2f);
        missionLayout.childAlignment = TextAnchor.UpperLeft;
        hud.titleText = HudLine(missionText, "Title", 21f, UIKit.Accent, 30f);
        hud.titleText.fontStyle = FontStyles.Bold;
        hud.objectiveText = HudLine(missionText, "Objective", 16f, Color.white, 40f);
        hud.objectiveText.textWrappingMode = TextWrappingModes.Normal;
        hud.objectiveText.alignment = TextAlignmentOptions.TopLeft;
        hud.conditionsText = HudLine(missionText, "Conditions", 13f, HudMuted, 20f);

        RectTransform stats = HudCard("Resources", battle, new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(560f, 62f), false);
        RectTransform statRow = Anchored("Row", stats, Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f));
        Strip(statRow, 0f);
        Stat(statRow, "Requisition", "REQUISITION", out hud.requisitionText);
        Stat(statRow, "Points", "POINTS HELD", out hud.pointsText);
        Stat(statRow, "Reserves", "RESERVES", out hud.reservesText);
        Stat(statRow, "Clock", "TIME", out hud.clockText);

        hud.retreatButton = HudButton(battle, "Retreat", "Retreat to orbit", 14f, out hud.retreatLabel, out _);
        RectTransform retreat = hud.retreatButton.GetComponent<RectTransform>();
        retreat.anchorMin = retreat.anchorMax = retreat.pivot = new Vector2(1f, 1f);
        retreat.anchoredPosition = new Vector2(-18f, -84f);
        retreat.sizeDelta = new Vector2(190f, 40f);

        RectTransform selection = HudCard("SelectionCard", battle, Vector2.zero, new Vector2(18f, 18f), new Vector2(560f, 232f), true);
        RectTransform head = Anchored("Header", selection, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -40f), new Vector2(-14f, -10f));
        hud.selectionHeader = Label(head, "Text", "", 18f, Color.white, TextAlignmentOptions.MidlineLeft);
        hud.selectionHeader.fontStyle = FontStyles.Bold;
        RectTransform bars = Anchored("Bars", selection, new Vector2(0f, 1f), Vector2.one, new Vector2(20f, -82f), new Vector2(-14f, -42f));
        hud.selectionBars = bars.gameObject;
        hud.selectionHealth = Bar(bars, "Health", "STRENGTH", new Color(0.4f, 0.85f, 0.45f), 0f);
        hud.selectionMorale = Bar(bars, "Morale", "MORALE", new Color(0.4f, 0.7f, 1f), -20f);
        hud.selectionText = Label(selection, "List", "", 13f, HudMuted, TextAlignmentOptions.TopLeft, true);
        hud.selectionText.rectTransform.offsetMin = new Vector2(20f, 94f);
        hud.selectionText.rectTransform.offsetMax = new Vector2(-14f, -86f);
        RectTransform orders = Anchored("Orders", selection, Vector2.zero, new Vector2(1f, 0f), new Vector2(18f, 10f), new Vector2(-12f, 46f));
        Strip(orders, 6f);
        hud.abilityButtons = new Button[2];
        hud.abilityLabels = new TMP_Text[2];
        hud.abilityButtons[0] = HudButton(orders, "Ability1", "Ability (B)", 13f, out hud.abilityLabels[0], out _);
        hud.abilityButtons[1] = HudButton(orders, "Ability2", "Ability (N)", 13f, out hud.abilityLabels[1], out _);
        hud.exitButton = HudButton(orders, "Exit", "Exit (U)", 13f, out hud.exitLabel, out _);
        hud.evacuateButton = HudButton(orders, "Evacuate", "Evacuate (J)", 13f, out hud.evacuateLabel, out _);
        RectTransform commands = Anchored("Commands", selection, Vector2.zero, new Vector2(1f, 0f), new Vector2(18f, 52f), new Vector2(-12f, 88f));
        Strip(commands, 6f);
        hud.guardButton = HudButton(commands, "Guard", "Guard (G)", 13f, out hud.guardLabel, out _);
        hud.priorityButton = HudButton(commands, "PriorityMove", "Priority move (F)", 13f, out hud.priorityLabel, out _);

        GameObject window = AssetDatabase.LoadAssetAtPath<GameObject>(ReinforcementWindowPath);
        if (window != null)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(window, battle);
            RectTransform placed = instance.GetComponent<RectTransform>();
            placed.anchorMin = placed.anchorMax = placed.pivot = new Vector2(0f, 1f);
            placed.anchoredPosition = new Vector2(18f, -150f);
            ReinforcementPanel shared = instance.GetComponent<ReinforcementPanel>();
            GroundReinforcementPanel reserves = instance.AddComponent<GroundReinforcementPanel>();
            reserves.iconContainer = shared.iconContainer;
            reserves.iconPrefab = BuildReserveIcon();
        }

        RectTransform support = HudCard("SupportCard", battle, new Vector2(1f, 0f), new Vector2(-18f, 18f), new Vector2(860f, 132f), false);
        RectTransform supportHead = Anchored("Header", support, new Vector2(0f, 1f), Vector2.one, new Vector2(14f, -28f), new Vector2(-14f, -6f));
        TMP_Text supportTitle = Label(supportHead, "Text", "COMMAND & FLEET SUPPORT", 11f, HudMuted, TextAlignmentOptions.MidlineLeft);
        supportTitle.characterSpacing = 6f;
        RectTransform supportRow = Anchored("Row", support, Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -32f));
        Strip(supportRow, 8f);
        hud.strikeButton = HudButton(supportRow, "OrbitalStrike", "Orbital strike", 14f, out hud.strikeLabel, out hud.strikeFill);
        hud.bombingButton = HudButton(supportRow, "BombingRun", "Bombing run", 14f, out hud.bombingLabel, out hud.bombingFill);
        hud.strafeButton = HudButton(supportRow, "Strafe", "Strafing run", 14f, out hud.strafeLabel, out hud.strafeFill);
        hud.bombardButton = HudButton(supportRow, "Bombardment", "Bombardment", 14f, out hud.bombardLabel, out hud.bombardFill);
    }

    private const string ReinforcementWindowPath = "Assets/Prefabs/Ui/ReinforcementWindow.prefab";
    private const string ShipIconTemplatePath = "Assets/Prefabs/Ui/Osiris/Human_Corvette Icon.prefab";

    private static GroundReserveIcon BuildReserveIcon()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ShipIconTemplatePath);
        IconShipRef ship = root.GetComponent<IconShipRef>();
        TMP_Text badge = ship.badge;
        if (ship.heightLabel != null) Object.DestroyImmediate(ship.heightLabel.transform.parent.gameObject);
        Object.DestroyImmediate(ship);
        GroundReserveIcon icon = root.AddComponent<GroundReserveIcon>();
        icon.badge = badge;
        Image art = root.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null);
        if (art != null)
        {
            art.sprite = null;
            art.color = new Color(0.1f, 0.14f, 0.2f, 0.95f);
            icon.frame = art;
        }
        Transform face = art != null ? art.transform : root.transform;
        icon.glyph = Label(face, "Glyph", "INF", 30f, new Color(0.56f, 0.72f, 0.91f), TextAlignmentOptions.Center);
        icon.glyph.fontStyle = FontStyles.Bold;
        icon.glyph.rectTransform.offsetMin = new Vector2(4f, 30f);
        icon.glyph.rectTransform.offsetMax = new Vector2(-4f, -12f);
        icon.nameLabel = Label(face, "Name", "", 12f, Color.white, TextAlignmentOptions.Center);
        icon.nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
        icon.nameLabel.overflowMode = TextOverflowModes.Ellipsis;
        icon.nameLabel.rectTransform.offsetMin = new Vector2(4f, 16f);
        icon.nameLabel.rectTransform.offsetMax = new Vector2(-4f, -70f);
        icon.costLabel = Label(face, "Cost", "", 12f, new Color(1f, 0.74f, 0.32f), TextAlignmentOptions.Center);
        icon.costLabel.rectTransform.offsetMin = new Vector2(4f, 2f);
        icon.costLabel.rectTransform.offsetMax = new Vector2(-4f, -84f);
        root.name = "GroundReserveIcon";
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/GroundReserveIcon.prefab");
        PrefabUtility.UnloadPrefabContents(root);
        return saved.GetComponent<GroundReserveIcon>();
    }

    private static void BottomButton(Button button, Vector2 position, Vector2 pivot, Vector2 size, Vector2? anchor = null)
    {
        RectTransform rect = button.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = anchor ?? new Vector2(0.5f, 0f);
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static Slider TimelineSlider(RectTransform area)
    {
        Slider slider = area.gameObject.AddComponent<Slider>();
        RectTransform track = Anchored("Track", area, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f), Vector2.zero, Vector2.zero);
        Fill(track.gameObject, new Color(0.08f, 0.09f, 0.11f, 0.9f), true);
        RectTransform fillArea = Anchored("FillArea", area, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f), Vector2.zero, Vector2.zero);
        RectTransform fill = Anchored("Fill", fillArea, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
        Fill(fill.gameObject, UIKit.Accent, false);
        RectTransform handleArea = Anchored("HandleArea", area, Vector2.zero, Vector2.one, new Vector2(6f, 0f), new Vector2(-6f, 0f));
        RectTransform handle = Node("Handle", handleArea);
        handle.sizeDelta = new Vector2(12f, 0f);
        handle.anchorMin = new Vector2(0f, 0f);
        handle.anchorMax = new Vector2(0f, 1f);
        Image handleImage = Fill(handle.gameObject, Color.white, true);
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        return slider;
    }

    private static TMP_Text HudLine(Transform parent, string name, float size, Color color, float height)
    {
        RectTransform line = Node(name, parent);
        Size(line, height);
        return Label(line, "Text", "", size, color, TextAlignmentOptions.MidlineLeft);
    }

    private static GameObject BuildPromptCanvas()
    {
        GameObject root = new GameObject("GroundAssaultPromptCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        GroundAssaultPrompt prompt = root.AddComponent<GroundAssaultPrompt>();

        RectTransform panel = Node("Panel", root.transform);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(640f, 230f);
        Fill(panel.gameObject, UIKit.PanelColor, true);
        prompt.panel = panel.gameObject;
        RectTransform title = Anchored("Title", panel, new Vector2(0f, 0.68f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -10f));
        prompt.titleText = Label(title, "Text", "", 22f, UIKit.Accent, TextAlignmentOptions.Center, true);
        RectTransform detail = Anchored("Detail", panel, new Vector2(0f, 0.32f), new Vector2(1f, 0.68f), new Vector2(20f, 0f), new Vector2(-20f, 0f));
        prompt.detailText = Label(detail, "Text", "", 16f, UIKit.TextColor, TextAlignmentOptions.Center, true);

        prompt.fightButton = PillButton(panel, "Fight", "Take command", 17f, out _);
        RectTransform fight = prompt.fightButton.GetComponent<RectTransform>();
        fight.anchorMin = fight.anchorMax = new Vector2(0.5f, 0f);
        fight.pivot = new Vector2(1f, 0f);
        fight.anchoredPosition = new Vector2(-8f, 20f);
        fight.sizeDelta = new Vector2(220f, 44f);

        prompt.autoResolveButton = PillButton(panel, "AutoResolve", "Auto-resolve", 17f, out _);
        RectTransform auto = prompt.autoResolveButton.GetComponent<RectTransform>();
        auto.anchorMin = auto.anchorMax = new Vector2(0.5f, 0f);
        auto.pivot = new Vector2(0f, 0f);
        auto.anchoredPosition = new Vector2(8f, 20f);
        auto.sizeDelta = new Vector2(220f, 44f);
        return root;
    }

    private static void BuildScene(GameObject[] props, ObjectiveStructure[] objectives, StrategicPoint point, Squad squad, GameObject hud)
    {
        Material terrain = Lit("GroundTerrain", Color.white, 0.08f);
        Material water = Lit("GroundWater", new Color(0.06f, 0.25f, 0.45f), 0.92f, 0.1f);
        Material lava = Emissive("GroundLava", new Color(1f, 0.35f, 0.05f), new Color(2f, 0.6f, 0.1f));
        Material sky = AssetDatabase.LoadAssetAtPath<Material>($"{GroundMaterialFolder}/GroundSky.mat");
        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, $"{GroundMaterialFolder}/GroundSky.mat");
        }
        Material clouds = Transparent("GroundClouds", new Color(1f, 1f, 1f, 0.85f));
        Material tracer = AssetDatabase.LoadAssetAtPath<Material>($"{GroundMaterialFolder}/GroundTracer.mat");
        if (tracer == null)
        {
            tracer = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(tracer, $"{GroundMaterialFolder}/GroundTracer.mat");
        }
        GameObject blast = BuildFxPrefab("GroundBlast", PrimitiveType.Sphere, Transparent("GroundBlast", new Color(1f, 0.62f, 0.25f, 0.55f)));
        GameObject beam = BuildFxPrefab("OrbitalBeam", PrimitiveType.Cylinder, Transparent("GroundBeam", new Color(0.7f, 0.9f, 1f, 0.5f)));
        GameObject pod = BuildDropPod();
        GroundSmoke smoke = BuildSmokePrefab();
        GameObject warning = BuildWarningPrefab();
        GameObject bomber = BuildBomberPrefab();
        GameObject lightning = BuildLightningPrefab();
        GameObject bunker = BuildBunkerPrefab();
        GameObject wreck = BuildWreckPrefab();
        GameObject zoneMarker = BuildZoneMarkerPrefab();
        GameObject[] weather = BuildWeatherPrefabs();

        Faction attacker = null, defender = null;
        List<Faction> factions = AssetDatabase.FindAssets("t:Faction").Select(g => AssetDatabase.LoadAssetAtPath<Faction>(AssetDatabase.GUIDToAssetPath(g))).Where(f => f != null && !f.isNeutral).ToList();
        attacker = factions.FirstOrDefault(f => f.isPlayerFaction) ?? factions.FirstOrDefault();
        if (attacker != null) defender = factions.FirstOrDefault(f => f != attacker && f.IsAvanti != attacker.IsAvanti) ?? factions.FirstOrDefault(f => f != attacker);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject sunObject = new GameObject("Sun");
        Light sun = sunObject.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.shadows = LightShadows.Soft;
        sun.intensity = 1.3f;
        sunObject.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        RenderSettings.sun = sun;

        GameObject rig = new GameObject("CameraRig");
        RTSCameraController controller = rig.AddComponent<RTSCameraController>();
        GameObject cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        cameraObject.transform.SetParent(rig.transform, false);
        cameraObject.transform.localPosition = new Vector3(0f, 45f, -38f);
        cameraObject.transform.localRotation = Quaternion.Euler(50f, 0f, 0f);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.farClipPlane = 1500f;
        camera.nearClipPlane = 0.3f;
        camera.clearFlags = CameraClearFlags.Skybox;
        UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = true;
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cameraObject.AddComponent<AudioListener>();
        SerializedObject rigData = new SerializedObject(controller);
        Set(rigData, "cameraTransform", cameraObject.transform);
        SetBool(rigData, "moveWithKeyboad", true);
        SetBool(rigData, "moveWithEdgeScrolling", true);
        SetBool(rigData, "moveWithMouseDrag", false);
        SetFloat(rigData, "minZoom", 14f);
        SetFloat(rigData, "maxZoom", 90f);
        SetFloat(rigData, "zoomSpeed", 25f);
        SetFloat(rigData, "normalSpeed", 1f);
        SetFloat(rigData, "fastSpeed", 2f);
        SetFloat(rigData, "movementSensitivity", 2f);
        SetFloat(rigData, "edgeSize", 40f);
        Set(rigData, "cursorArrowUp", Cursor("92e4ace040027e5458d43229c9131806"));
        Set(rigData, "cursorArrowDown", Cursor("17fafc9ab021d6547aab1b7cd95eba22"));
        Set(rigData, "cursorArrowLeft", Cursor("cf000c3efeb66ba4195b5b919a320fb0"));
        Set(rigData, "cursorArrowRight", Cursor("783584260d4822641a0d0207575b0a14"));
        rigData.ApplyModifiedPropertiesWithoutUndo();

        GameObject events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        events.transform.SetAsLastSibling();

        GameObject battleObject = new GameObject("GroundBattle");
        GroundBattleManager manager = battleObject.AddComponent<GroundBattleManager>();
        NavMeshSurface surface = battleObject.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        GameObject world = new GameObject("World");
        world.transform.SetParent(battleObject.transform, false);
        GameObject units = new GameObject("Units");
        units.transform.SetParent(battleObject.transform, false);
        GroundFx fx = new GameObject("Effects").AddComponent<GroundFx>();
        fx.transform.SetParent(battleObject.transform, false);
        fx.tracerMaterial = tracer;
        fx.blastPrefab = blast;
        fx.beamPrefab = beam;
        fx.dropPodPrefab = pod;
        fx.smokePrefab = smoke;
        fx.warningPrefab = warning;
        fx.bomberPrefab = bomber;
        fx.lightningPrefab = lightning;

        manager.surface = surface;
        manager.sun = sun;
        manager.lookProfile = GroundLookProfile();
        manager.worldRoot = world.transform;
        manager.unitRoot = units.transform;
        manager.terrainMaterial = terrain;
        manager.waterMaterial = water;
        manager.lavaMaterial = lava;
        manager.skyMaterial = sky;
        manager.cloudMaterial = clouds;
        manager.squadPrefab = squad;
        manager.pointPrefab = point;
        manager.propPrefabs = props;
        manager.objectivePrefabs = objectives;
        manager.bunkerPrefab = bunker;
        manager.wreckPrefab = wreck;
        manager.zoneMarkerPrefab = zoneMarker;
        manager.weatherPrefabs = weather;
        manager.previewAttacker = attacker;
        manager.previewDefender = defender;

        GameObject hudInstance = (GameObject)PrefabUtility.InstantiatePrefab(hud);
        GameObject speed = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Ui/SpeedControlsCanvas.prefab");
        if (speed != null) PrefabUtility.InstantiatePrefab(speed);
        GameObject cursors = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CursorRelatedStuff/CursorManager.prefab");
        if (cursors != null) PrefabUtility.InstantiatePrefab(cursors);
        GameObject marker = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CursorRelatedStuff/GroundMarker.prefab");
        if (marker != null)
        {
            GameObject markerInstance = (GameObject)PrefabUtility.InstantiatePrefab(marker);
            markerInstance.SetActive(false);
            hudInstance.GetComponent<GroundSelection>().clickMarker = markerInstance.GetComponent<Animator>();
        }
        BuildSelectionPreviews(hudInstance.GetComponent<GroundSelection>());
        RenderSettings.skybox = sky;

        EditorSceneManager.SaveScene(scene, GroundScenePath);
        List<EditorBuildSettingsScene> build = EditorBuildSettings.scenes.ToList();
        if (!build.Any(s => s.path == GroundScenePath))
        {
            build.Add(new EditorBuildSettingsScene(GroundScenePath, true));
            EditorBuildSettings.scenes = build.ToArray();
        }
    }

    internal static VolumeProfile GroundLookProfile()
    {
        const string path = "Assets/Settings/PostProcessing/GroundLook.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        Tonemapping tonemapping = Component<Tonemapping>(profile);
        tonemapping.mode.Override(TonemappingMode.ACES);
        Bloom bloom = Component<Bloom>(profile);
        bloom.threshold.Override(1f);
        bloom.intensity.Override(0.65f);
        bloom.scatter.Override(0.7f);
        bloom.highQualityFiltering.Override(true);
        ColorAdjustments grade = Component<ColorAdjustments>(profile);
        grade.postExposure.Override(0.4f);
        grade.contrast.Override(10f);
        grade.saturation.Override(6f);
        WhiteBalance balance = Component<WhiteBalance>(profile);
        balance.temperature.Override(4f);
        ShadowsMidtonesHighlights tones = Component<ShadowsMidtonesHighlights>(profile);
        tones.shadows.Override(new Vector4(0.96f, 0.99f, 1.05f, -0.04f));
        tones.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0.02f));
        Vignette vignette = Component<Vignette>(profile);
        vignette.intensity.Override(0.24f);
        vignette.smoothness.Override(0.45f);
        foreach (VolumeComponent component in profile.components)
            if (!AssetDatabase.Contains(component)) AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    private static T Component<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (!profile.TryGet(out T component))
        {
            component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        }
        component.active = true;
        return component;
    }

    private static Texture2D Cursor(string guid) => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));

    private static void Set(SerializedObject data, string field, Object value)
    {
        SerializedProperty property = data.FindProperty(field);
        if (property != null) property.objectReferenceValue = value;
    }

    private static void SetBool(SerializedObject data, string field, bool value)
    {
        SerializedProperty property = data.FindProperty(field);
        if (property != null) property.boolValue = value;
    }

    private static void SetFloat(SerializedObject data, string field, float value)
    {
        SerializedProperty property = data.FindProperty(field);
        if (property != null) property.floatValue = value;
    }
}
