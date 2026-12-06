using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public static partial class GroundWarSetup
{
    private const string RegimentFolder = "Assets/Resources/Ground/Regiments";
    private const string RosterPath = "Assets/Resources/Ground/GroundRoster.asset";
    private const string PrefabFolder = "Assets/Prefabs/UI/Ground";
    private const string MapScene = "Assets/Scenes/GalacticMap.unity";

    private enum SpecialSlot { None, Partisans, Beasts, Civilians }

    private struct RegimentSpec
    {
        public string id, name, description;
        public GroundRole role;
        public int cost, population, carry;
        public float buildTime, power, sight;
        public bool avanti, militia, hover, walker, mechanical, commander, beast, civilian, partisan, special;
        public GroundAbility[] abilities;
        public SpecialSlot slot;
    }

    private static GroundAbility[] A(params GroundAbility[] list) => list;

    private static readonly RegimentSpec[] Specs =
    {
        new RegimentSpec { id = "Human_ColonialMilitia", name = "Colonial Militia", description = "Planetary defence volunteers raised by every held world.", role = GroundRole.Infantry, power = 40f, militia = true, sight = 30f, abilities = A(GroundAbility.Entrench) },
        new RegimentSpec { id = "Human_MarineRifles", name = "Marine Rifle Company", description = "Line infantry trained for orbital drops.", role = GroundRole.Infantry, cost = 50, buildTime = 30f, power = 100f, population = 1, sight = 32f, abilities = A(GroundAbility.Grenade, GroundAbility.Smoke) },
        new RegimentSpec { id = "Human_HeavyArmour", name = "Heavy Armour Company", description = "Tracked battle tanks. Breaks infantry lines.", role = GroundRole.Armor, cost = 110, buildTime = 50f, power = 180f, population = 2, sight = 34f, abilities = A(GroundAbility.Overcharge, GroundAbility.Repair) },
        new RegimentSpec { id = "Human_FieldArtillery", name = "Field Artillery Battery", description = "Long guns that shell entrenched infantry.", role = GroundRole.Artillery, cost = 80, buildTime = 40f, power = 130f, population = 1, sight = 26f, abilities = A(GroundAbility.Barrage) },
        new RegimentSpec { id = "Human_SkimmerAPC", name = "Skimmer APC Flight", description = "Hover carriers that ferry two squads across water and rough ground.", role = GroundRole.Armor, cost = 90, buildTime = 38f, power = 110f, population = 1, sight = 34f, hover = true, carry = 2, abilities = A(GroundAbility.Unload, GroundAbility.Smoke) },
        new RegimentSpec { id = "Human_AtlasWalker", name = "Titan", description = "A piloted battle mech, three times a soldier's height. Heavy rifle, shoulder rockets, and it walks straight through cover.", role = GroundRole.Armor, cost = 240, buildTime = 80f, power = 320f, population = 3, sight = 44f, walker = true, abilities = A(GroundAbility.Barrage, GroundAbility.Emp) },
        new RegimentSpec { id = "Human_MechInfantry", name = "Mechanized Infantry", description = "Robotic soldiers. Costly, hard to kill and deadly accurate, but a step slower than flesh.", role = GroundRole.Infantry, cost = 120, buildTime = 45f, power = 170f, population = 1, sight = 34f, mechanical = true, abilities = A(GroundAbility.Grenade, GroundAbility.Overcharge) },
        new RegimentSpec { id = "Human_CommandStaff", name = "Field Command Staff", description = "A named Titan officer and bodyguard. Inspires every squad nearby.", role = GroundRole.Infantry, cost = 200, buildTime = 45f, power = 160f, population = 1, sight = 40f, commander = true, abilities = A(GroundAbility.Rally, GroundAbility.Grenade) },
        new RegimentSpec { id = "Human_Colonists", name = "Colonists", description = "Settlers and freed captives. They cannot fight.", role = GroundRole.Infantry, power = 5f, sight = 20f, civilian = true, special = true, slot = SpecialSlot.Civilians },
        new RegimentSpec { id = "Avanti_Levy", name = "Avanti Levy", description = "Oath-sworn planetary levies.", role = GroundRole.Infantry, power = 50f, avanti = true, militia = true, sight = 30f, abilities = A(GroundAbility.Charge) },
        new RegimentSpec { id = "Avanti_OathboundLegion", name = "Oathbound Legion", description = "Heavily armoured Avanti foot soldiers.", role = GroundRole.Infantry, cost = 60, buildTime = 36f, power = 115f, population = 1, avanti = true, sight = 32f, abilities = A(GroundAbility.Charge, GroundAbility.Grenade) },
        new RegimentSpec { id = "Avanti_WarstriderLance", name = "Warstrider Grav-Lance", description = "Hovering grav-tanks that glide over water and lava.", role = GroundRole.Armor, cost = 130, buildTime = 60f, power = 200f, population = 2, avanti = true, sight = 36f, hover = true, abilities = A(GroundAbility.Overcharge, GroundAbility.Emp) },
        new RegimentSpec { id = "Avanti_SiegeChoir", name = "Siege Choir", description = "Floating resonance cannons that bring down fortifications.", role = GroundRole.Artillery, cost = 95, buildTime = 48f, power = 140f, population = 1, avanti = true, sight = 26f, hover = true, abilities = A(GroundAbility.Barrage) },
        new RegimentSpec { id = "Avanti_VeilSkiff", name = "Veil Skiff", description = "A hover carrier that slips two squads behind enemy lines.", role = GroundRole.Armor, cost = 95, buildTime = 40f, power = 115f, population = 1, avanti = true, sight = 34f, hover = true, carry = 2, abilities = A(GroundAbility.Unload, GroundAbility.Smoke) },
        new RegimentSpec { id = "Avanti_OathWarband", name = "Oath Warband", description = "A named Avanti warlord and sworn guard. Their oath steels every warrior nearby.", role = GroundRole.Infantry, cost = 210, buildTime = 45f, power = 170f, population = 1, avanti = true, sight = 40f, commander = true, abilities = A(GroundAbility.Rally, GroundAbility.Charge) },
        new RegimentSpec { id = "Avanti_Partisans", name = "Avanti Partisans", description = "Civilians who took up arms. They never surrender.", role = GroundRole.Infantry, power = 45f, avanti = true, sight = 30f, partisan = true, special = true, slot = SpecialSlot.Partisans, abilities = A(GroundAbility.Grenade) },
        new RegimentSpec { id = "Native_Predators", name = "Native Predators", description = "Local wildlife that attacks anything nearby.", role = GroundRole.Infantry, power = 60f, sight = 22f, beast = true, special = true, slot = SpecialSlot.Beasts },
    };

    [MenuItem("Osiris/Ground War/Create Regiments")]
    public static void CreateRegiments()
    {
        Directory.CreateDirectory(RegimentFolder);
        AssetDatabase.Refresh();

        GroundRoster roster = AssetDatabase.LoadAssetAtPath<GroundRoster>(RosterPath);
        if (roster == null)
        {
            roster = ScriptableObject.CreateInstance<GroundRoster>();
            AssetDatabase.CreateAsset(roster, RosterPath);
        }

        foreach (RegimentSpec spec in Specs)
        {
            string path = $"{RegimentFolder}/{spec.id}.asset";
            RegimentType type = AssetDatabase.LoadAssetAtPath<RegimentType>(path);
            if (type == null)
            {
                type = ScriptableObject.CreateInstance<RegimentType>();
                type.cost = spec.cost;
                type.buildTime = spec.buildTime;
                type.power = spec.power;
                type.populationCost = spec.population;
                AssetDatabase.CreateAsset(type, path);
            }
            type.displayName = spec.name;
            type.description = spec.description;
            type.role = spec.role;
            type.avanti = spec.avanti;
            type.militia = spec.militia;
            type.trainable = !spec.special && !spec.militia;
            type.hover = spec.hover;
            type.walker = spec.walker;
            type.mechanical = spec.mechanical;
            type.cost = spec.cost;
            type.buildTime = spec.buildTime;
            type.power = spec.power;
            type.populationCost = spec.population;
            type.carryCapacity = spec.carry;
            type.commander = spec.commander;
            type.beast = spec.beast;
            type.civilian = spec.civilian;
            type.partisan = spec.partisan;
            type.sight = spec.sight > 0f ? spec.sight : 32f;
            type.abilities = spec.abilities ?? new GroundAbility[0];
            EditorUtility.SetDirty(type);

            switch (spec.slot)
            {
                case SpecialSlot.Partisans: roster.partisans = type; break;
                case SpecialSlot.Beasts: roster.beasts = type; break;
                case SpecialSlot.Civilians: roster.humanCivilians = type; break;
                default:
                    if (!roster.regiments.Contains(type)) roster.regiments.Add(type);
                    break;
            }
        }

        EditorUtility.SetDirty(roster);
        AssetDatabase.SaveAssets();
    }

    private const string DefenseHudPath = PrefabFolder + "/PlanetaryDefenseCanvas.prefab";
    private const string SpaceBattleScene = "Assets/Scenes/BattleScene.unity";

    [MenuItem("Osiris/Ground War/Build Planetary Defence HUD")]
    public static void BuildDefenseHud()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory(PrefabFolder);
        AssetDatabase.Refresh();

        GameObject root = new GameObject("PlanetaryDefenseCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        PlanetaryDefenseHud hud = root.AddComponent<PlanetaryDefenseHud>();

        RectTransform panel = Node("Panel", root.transform);
        panel.anchorMin = panel.anchorMax = new Vector2(1f, 0.5f);
        panel.pivot = new Vector2(1f, 0.5f);
        panel.anchoredPosition = new Vector2(-16f, 60f);
        panel.sizeDelta = new Vector2(320f, 190f);
        Fill(panel.gameObject, UIKit.PanelColor, true);
        VerticalLayoutGroup layout = Column(panel, 6f);
        layout.padding = new RectOffset(12, 12, 10, 12);
        hud.panel = panel.gameObject;

        RectTransform title = Node("Title", panel);
        Size(title, 28f);
        hud.title = Label(title, "Text", "Surface Defence Battery", 18f, UIKit.Accent, TextAlignmentOptions.MidlineLeft);
        hud.gaussButton = PillButton(panel, "Gauss", "Hypersonic Gauss Cannon", 15f, out hud.gaussLabel);
        Size(hud.gaussButton, 40f);
        hud.ionButton = PillButton(panel, "Ion", "Ion Cannon", 15f, out hud.ionLabel);
        Size(hud.ionButton, 40f);
        RectTransform hint = Node("Hint", panel);
        Size(hint, 40f);
        hud.hint = Label(hint, "Text", "", 12f, UIKit.MutedColor, TextAlignmentOptions.TopLeft, true);

        GameObject prefab = SavePrefab(root, DefenseHudPath);
        EditorSceneManager.OpenScene(SpaceBattleScene, OpenSceneMode.Single);
        if (Object.FindFirstObjectByType<PlanetaryDefenseHud>(FindObjectsInactive.Include) == null)
        {
            PrefabUtility.InstantiatePrefab(prefab);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }
    }

    public static void RunBatch()
    {
        CreateRegiments();
        BuildTransports();
        PlanetBuildPanelBuilder.Build();
        BuildGlobeView();
        BuildAssaultPrompt();
        BuildDefenseHud();
        GroundMapBaker.BakeAll();
        BuildGroundBattle();
    }

    private const string TransportMeshFolder = "Assets/Art/Models/Osiris/Transports";
    private const int ShipLayer = 7;

    [MenuItem("Osiris/Ground War/Build Troop Transports")]
    public static void BuildTransports()
    {
        Directory.CreateDirectory(TransportMeshFolder);
        AssetDatabase.Refresh();
        GroundRoster roster = AssetDatabase.LoadAssetAtPath<GroundRoster>(RosterPath);
        if (roster == null)
        {
            CreateRegiments();
            roster = AssetDatabase.LoadAssetAtPath<GroundRoster>(RosterPath);
        }

        roster.humanTransport = BuildTransport("Human", "Assets/Prefabs/Osiris/Human/Human_Corvette.prefab", "Assets/Prefabs/Osiris/Human/Human_Transport.prefab");
        roster.avantiTransport = BuildTransport("Avanti", "Assets/Prefabs/Osiris/Avanti/Avanti_Corvette.prefab", "Assets/Prefabs/Osiris/Avanti/Avanti_Transport.prefab");
        EditorUtility.SetDirty(roster);
        AssetDatabase.SaveAssets();
    }

    private static Ship BuildTransport(string faction, string referencePath, string outPath)
    {
        GameObject reference = AssetDatabase.LoadAssetAtPath<GameObject>(referencePath);
        Material material = null;
        float length = 30f;
        if (reference != null)
        {
            MeshRenderer referenceRenderer = reference.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.GetComponent<MeshFilter>() != null && r.GetComponentInParent<TurretController>() == null);
            if (referenceRenderer != null) material = referenceRenderer.sharedMaterial;
            Bounds bounds = new Bounds();
            bool any = false;
            foreach (MeshFilter filter in reference.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponentInParent<TurretController>() != null) continue;
                Bounds b = filter.sharedMesh.bounds;
                Vector3 size = Vector3.Scale(b.size, filter.transform.lossyScale);
                if (!any) { bounds = new Bounds(Vector3.zero, size); any = true; }
                else bounds.Encapsulate(new Bounds(Vector3.zero, size));
            }
            if (any) length = Mathf.Max(bounds.size.z, 4f) * 0.55f;
        }

        bool avanti = faction == "Avanti";
        Mesh mesh = avanti ? AvantiHull(length) : HumanHull(length);
        mesh.name = $"{faction}_TransportHull";
        string meshPath = $"{TransportMeshFolder}/{faction}_TransportHull.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        GameObject root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Picket.prefab");
        try
        {
            root.name = $"{faction}_Transport";
            Transform gfx = root.transform.Find("GFX");
            Transform hull = gfx.Find("Hull");

            foreach (TurretController turret in gfx.GetComponentsInChildren<TurretController>(true)) Object.DestroyImmediate(turret.gameObject);
            foreach (HangarHardpoint hangar in gfx.GetComponentsInChildren<HangarHardpoint>(true)) Object.DestroyImmediate(hangar.gameObject);
            foreach (Component c in hull.GetComponents<Component>())
            {
                if (c is MeshFilter || c is MeshRenderer || c is Collider) Object.DestroyImmediate(c);
            }
            for (int i = hull.childCount - 1; i >= 0; i--)
            {
                Transform child = hull.GetChild(i);
                if (child.GetComponentInChildren<HardpointHealth>(true) == null) Object.DestroyImmediate(child.gameObject);
            }
            Transform engines = gfx.Find("Engines");
            ParticleSystem[] flames = engines != null ? engines.GetComponentsInChildren<ParticleSystem>(true) : new ParticleSystem[0];
            gfx.localScale = Vector3.one;

            GameObject model = new GameObject($"{faction}_TransportHull");
            model.transform.SetParent(hull, false);
            model.layer = ShipLayer;
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = model.AddComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            model.AddComponent<MeshCollider>().sharedMesh = mesh;

            Bounds hullBounds = mesh.bounds;
            EngineHardpoint engine = gfx.GetComponentInChildren<EngineHardpoint>(true);
            if (engine != null)
            {
                engine.transform.localPosition = new Vector3(0f, hullBounds.center.y, hullBounds.min.z);
                foreach (ParticleSystem flame in flames)
                {
                    flame.transform.position = gfx.TransformPoint(new Vector3(0f, hullBounds.center.y, hullBounds.min.z));
                    flame.transform.localScale = Vector3.one * Mathf.Clamp(length * 0.08f, 1f, 3f);
                }
            }

            Transform healthBar = gfx.Find("HealthBar");
            if (healthBar != null) healthBar.localPosition = new Vector3(0f, hullBounds.max.y + 4f, 0f);

            NavMeshAgent agent = root.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.radius = Mathf.Max(hullBounds.extents.x, hullBounds.extents.z) * 0.46f;
                agent.speed = avanti ? 7.5f : 8f;
            }

            SpaceUnit unit = root.GetComponent<SpaceUnit>();
            if (unit != null) unit.shipType = ShipType.Corvette;

            Ship ship = root.GetComponent<Ship>();
            ship.displayName = "Troop Transport";
            ship.fleetRole = FleetRole.Screen;
            ship.cost = 0;
            ship.buildTime = 0f;
            ship.combatPower = 5f;
            ship.populationCost = 0;
            GameObject icon = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Ui/Picket Unit Icon.prefab");
            if (icon != null) ship.icon = icon;

            HardpointManager manager = root.GetComponent<HardpointManager>();
            if (manager != null) manager.hardpoints.Clear();
            if (root.GetComponentsInChildren<HardpointHealth>(true).Length == 0)
            {
                HardpointFactory.Create(root, "Cargo Hold", hullBounds.center, hullBounds.size * 0.8f);
            }
            HardpointHealth[] hardpoints = root.GetComponentsInChildren<HardpointHealth>(true);
            foreach (HardpointHealth hardpoint in hardpoints) hardpoint.maxHealth = Mathf.Round(120f / Mathf.Max(1, hardpoints.Length));

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            Debug.Log($"[Ground] {root.name}: length {length:F1}, {hardpoints.Length} hardpoints -> {outPath}");
            return saved.GetComponent<Ship>();
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Mesh Primitive(PrimitiveType type)
    {
        GameObject temp = GameObject.CreatePrimitive(type);
        Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(temp);
        return mesh;
    }

    private static CombineInstance Part(PrimitiveType type, Vector3 position, Vector3 scale, Vector3 euler = default)
    {
        return new CombineInstance { mesh = Primitive(type), transform = Matrix4x4.TRS(position, Quaternion.Euler(euler), scale) };
    }

    private static Mesh Combine(List<CombineInstance> parts)
    {
        Mesh mesh = new Mesh();
        mesh.CombineMeshes(parts.ToArray(), true, true);
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
        return mesh;
    }

    private static Mesh HumanHull(float l)
    {
        return Combine(new List<CombineInstance>
        {
            Part(PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(l * 0.34f, l * 0.26f, l * 0.7f)),
            Part(PrimitiveType.Cube, new Vector3(0f, l * 0.06f, l * 0.42f), new Vector3(l * 0.22f, l * 0.16f, l * 0.2f)),
            Part(PrimitiveType.Cube, new Vector3(l * 0.24f, -l * 0.02f, -l * 0.02f), new Vector3(l * 0.14f, l * 0.18f, l * 0.5f)),
            Part(PrimitiveType.Cube, new Vector3(-l * 0.24f, -l * 0.02f, -l * 0.02f), new Vector3(l * 0.14f, l * 0.18f, l * 0.5f)),
            Part(PrimitiveType.Cylinder, new Vector3(l * 0.1f, 0f, -l * 0.4f), new Vector3(l * 0.1f, l * 0.08f, l * 0.1f), new Vector3(90f, 0f, 0f)),
            Part(PrimitiveType.Cylinder, new Vector3(-l * 0.1f, 0f, -l * 0.4f), new Vector3(l * 0.1f, l * 0.08f, l * 0.1f), new Vector3(90f, 0f, 0f)),
        });
    }

    private static Mesh AvantiHull(float l)
    {
        return Combine(new List<CombineInstance>
        {
            Part(PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(l * 0.3f, l * 0.3f, l * 0.75f), new Vector3(0f, 0f, 45f)),
            Part(PrimitiveType.Cube, new Vector3(0f, 0f, l * 0.36f), new Vector3(l * 0.16f, l * 0.16f, l * 0.3f), new Vector3(0f, 0f, 45f)),
            Part(PrimitiveType.Cube, new Vector3(0f, l * 0.2f, -l * 0.2f), new Vector3(l * 0.04f, l * 0.22f, l * 0.3f)),
            Part(PrimitiveType.Cube, new Vector3(l * 0.24f, -l * 0.04f, -l * 0.16f), new Vector3(l * 0.26f, l * 0.03f, l * 0.28f), new Vector3(0f, 20f, 0f)),
            Part(PrimitiveType.Cube, new Vector3(-l * 0.24f, -l * 0.04f, -l * 0.16f), new Vector3(l * 0.26f, l * 0.03f, l * 0.28f), new Vector3(0f, -20f, 0f)),
            Part(PrimitiveType.Sphere, new Vector3(0f, 0f, -l * 0.38f), new Vector3(l * 0.16f, l * 0.16f, l * 0.1f)),
        });
    }

    private static GameObject SavePrefab(GameObject root, string path)
    {
        GameObject asset = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return asset;
    }

    private static RectTransform Node(string name, Transform parent)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        if (parent != null) rect.SetParent(parent, false);
        return rect;
    }

    private static RectTransform Anchored(string name, Transform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = Node(name, parent);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        return rect;
    }

    private static TMP_Text Label(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions alignment, bool wrap = false)
    {
        RectTransform rect = Node(name, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.richText = true;
        label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        label.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
        return label;
    }

    private static Image Fill(GameObject target, Color color, bool raycast)
    {
        Image image = target.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    private static Button PillButton(Transform parent, string name, string text, float fontSize, out TMP_Text label)
    {
        RectTransform rect = Node(name, parent);
        Image background = Fill(rect.gameObject, UIBits.ButtonIdle, true);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f, 1f);
        colors.pressedColor = new Color(2f, 2f, 2f, 1f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
        colors.colorMultiplier = 1.5f;
        button.colors = colors;
        label = Label(rect, "Label", text, fontSize, UIKit.TextColor, TextAlignmentOptions.Center, true);
        label.rectTransform.offsetMin = new Vector2(8f, 2f);
        label.rectTransform.offsetMax = new Vector2(-8f, -2f);
        return button;
    }

    private static LayoutElement Size(Component target, float height = -1f, float width = -1f, float flexibleWidth = -1f)
    {
        LayoutElement element = target.gameObject.GetComponent<LayoutElement>();
        if (element == null) element = target.gameObject.AddComponent<LayoutElement>();
        if (height >= 0f) element.preferredHeight = height;
        if (width >= 0f) element.preferredWidth = width;
        if (flexibleWidth >= 0f) element.flexibleWidth = flexibleWidth;
        return element;
    }

    private static void Place(Button button, Vector2 position, Vector2 size)
    {
        RectTransform rect = button.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static VerticalLayoutGroup Column(RectTransform rect, float spacing)
    {
        VerticalLayoutGroup layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return layout;
    }

    private static HorizontalLayoutGroup Strip(RectTransform rect, float spacing)
    {
        HorizontalLayoutGroup layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        return layout;
    }

    private static void Heading(Transform parent, string text)
    {
        RectTransform heading = Node(text, parent);
        Size(heading, 22f);
        Label(heading, "Text", text, 13f, UIKit.MutedColor, TextAlignmentOptions.MidlineLeft).characterSpacing = 6f;
    }

}
