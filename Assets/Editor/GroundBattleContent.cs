using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

public static partial class GroundWarSetup
{
    private static Material ParticleMat(string name, Color color, bool additive = false)
    {
        string path = $"{GroundMaterialFolder}/{name}.mat";
        if (materials.TryGetValue(name, out Material cached)) return cached;
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = material == null;
        if (created) material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", additive ? 2f : 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        material.SetColor("_BaseColor", color);
        Texture2D soft = name.Contains("Smoke") ? AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/JMO Assets/WarFX/Desktop/Textures/Smoke/WFX_T_SmokeLoopAlpha.tga") : null;
        if (soft == null) soft = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
        if (soft != null) material.SetTexture("_BaseMap", soft);
        if (created) AssetDatabase.CreateAsset(material, path);
        else EditorUtility.SetDirty(material);
        materials[name] = material;
        return material;
    }

    private struct ParticleSpec
    {
        public Color color;
        public float rate, lifetime, speed, sizeMin, sizeMax, height, area, depth, stretch;
        public Vector3 drift;
        public bool additive, down;
        public int max;
    }

    private static ParticleSystem AddParticles(GameObject host, string materialName, ParticleSpec spec)
    {
        ParticleSystem system = host.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = system.main;
        main.loop = true;
        main.prewarm = spec.down;
        main.duration = 5f;
        main.startLifetime = spec.lifetime;
        main.startSpeed = spec.speed;
        main.startSize = new ParticleSystem.MinMaxCurve(spec.sizeMin, spec.sizeMax);
        main.startColor = spec.color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = spec.max > 0 ? spec.max : 4000;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = spec.rate;

        ParticleSystem.ShapeModule shape = system.shape;
        if (spec.down)
        {
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, spec.height, 0f);
            shape.rotation = new Vector3(90f, 0f, 0f);
            shape.scale = new Vector3(spec.area, spec.area, 1f);
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, spec.height, 0f);
            shape.scale = new Vector3(spec.area, spec.depth, spec.area);
            shape.randomDirectionAmount = 1f;
        }

        if (spec.drift != Vector3.zero)
        {
            ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = spec.drift.x;
            velocity.y = spec.drift.y;
            velocity.z = spec.drift.z;
        }

        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = ParticleMat(materialName, Color.white, spec.additive);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (spec.stretch > 0f)
        {
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = spec.stretch;
            renderer.velocityScale = 0.02f;
        }
        return system;
    }

    private static GameObject[] BuildWeatherPrefabs()
    {
        System.Array kinds = System.Enum.GetValues(typeof(GroundWeather));
        GameObject[] prefabs = new GameObject[kinds.Length];
        foreach (GroundWeather weather in kinds)
        {
            ParticleSpec? spec = null;
            ParticleSpec? second = null;
            switch (weather)
            {
                case GroundWeather.Rain:
                    spec = new ParticleSpec { color = new Color(0.75f, 0.82f, 0.9f, 0.45f), rate = 1600f, lifetime = 1.6f, speed = 42f, sizeMin = 0.08f, sizeMax = 0.12f, height = 60f, area = 260f, stretch = 6f, down = true, drift = new Vector3(3f, 0f, 0f), max = 5000 };
                    break;
                case GroundWeather.Storm:
                    spec = new ParticleSpec { color = new Color(0.7f, 0.78f, 0.88f, 0.55f), rate = 2800f, lifetime = 1.4f, speed = 50f, sizeMin = 0.09f, sizeMax = 0.14f, height = 60f, area = 260f, stretch = 7f, down = true, drift = new Vector3(14f, 0f, 4f), max = 8000 };
                    break;
                case GroundWeather.DustStorm:
                    spec = new ParticleSpec { color = new Color(0.72f, 0.56f, 0.38f, 0.1f), rate = 110f, lifetime = 9f, speed = 1f, sizeMin = 28f, sizeMax = 46f, height = 12f, depth = 14f, area = 260f, drift = new Vector3(16f, 0f, 3f), max = 1200 };
                    second = new ParticleSpec { color = new Color(0.8f, 0.62f, 0.4f, 0.5f), rate = 900f, lifetime = 3f, speed = 1f, sizeMin = 0.1f, sizeMax = 0.25f, height = 4f, depth = 8f, area = 260f, drift = new Vector3(30f, 0f, 6f), stretch = 3f, max = 4000 };
                    break;
                case GroundWeather.Snow:
                    spec = new ParticleSpec { color = new Color(1f, 1f, 1f, 0.85f), rate = 1100f, lifetime = 11f, speed = 5f, sizeMin = 0.2f, sizeMax = 0.45f, height = 55f, area = 260f, down = true, drift = new Vector3(2f, 0f, 1f), max = 12000 };
                    break;
                case GroundWeather.AshFall:
                    spec = new ParticleSpec { color = new Color(0.22f, 0.2f, 0.19f, 0.8f), rate = 800f, lifetime = 12f, speed = 4f, sizeMin = 0.18f, sizeMax = 0.4f, height = 55f, area = 260f, down = true, drift = new Vector3(1.5f, 0f, 1f), max = 10000 };
                    second = new ParticleSpec { color = new Color(1f, 0.5f, 0.15f, 0.9f), rate = 60f, lifetime = 6f, speed = 1f, sizeMin = 0.15f, sizeMax = 0.3f, height = 3f, depth = 6f, area = 260f, drift = new Vector3(0f, 2.5f, 0f), additive = true, max = 600 };
                    break;
                case GroundWeather.ToxicFog:
                    spec = new ParticleSpec { color = new Color(0.45f, 0.62f, 0.22f, 0.22f), rate = 90f, lifetime = 14f, speed = 0.5f, sizeMin = 16f, sizeMax = 28f, height = 3f, depth = 4f, area = 260f, drift = new Vector3(1.5f, 0f, 0.8f), max = 1500 };
                    break;
            }
            if (spec == null) continue;
            string name = $"Weather_{weather}";
            GameObject root = new GameObject(name);
            AddParticles(root, $"GroundWeather_{weather}", spec.Value);
            if (second != null)
            {
                GameObject extra = new GameObject("Detail");
                extra.transform.SetParent(root.transform, false);
                AddParticles(extra, $"GroundWeather_{weather}_Detail", second.Value);
            }
            prefabs[(int)weather] = SavePrefab(root, $"{GroundPrefabFolder}/{name}.prefab");
        }
        return prefabs;
    }

    private static GroundSmoke BuildSmokePrefab()
    {
        GameObject root = new GameObject("SmokeScreen");
        GroundSmoke smoke = root.AddComponent<GroundSmoke>();
        ParticleSystem particles = AddParticles(root, "GroundSmokeScreen", new ParticleSpec
        {
            color = new Color(0.62f, 0.62f, 0.6f, 0.32f), rate = 30f, lifetime = 6f, speed = 0.6f, sizeMin = 6f, sizeMax = 10f, height = 2.5f, depth = 3f, area = 12f, drift = new Vector3(0.4f, 0.6f, 0.2f), max = 400
        });
        ParticleSystem.MainModule main = particles.main;
        main.playOnAwake = false;
        smoke.particles = particles;
        return SavePrefab(root, $"{GroundPrefabFolder}/SmokeScreen.prefab").GetComponent<GroundSmoke>();
    }

    private static GameObject BuildWarningPrefab()
    {
        GameObject root = new GameObject("StrikeWarning");
        GameObject disc = Piece(root.transform, "Disc", Primitive(PrimitiveType.Cylinder), Transparent("GroundWarning", new Color(1f, 0.2f, 0.1f, 0.3f)));
        disc.transform.localScale = new Vector3(1f, 0.02f, 1f);
        disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return SavePrefab(root, $"{GroundPrefabFolder}/StrikeWarning.prefab");
    }

    private static GameObject BuildBomberPrefab()
    {
        const PrimitiveType Cube = PrimitiveType.Cube, Cyl = PrimitiveType.Cylinder;
        GameObject root = new GameObject("Bomber");
        Piece(root.transform, "Paint", SaveMesh("Bomber_Paint", new List<CombineInstance>
        {
            C(Cube, 0, 0, 0, 2.2f, 1f, 9f),
            C(Cube, 0, 0, -0.5f, 14f, 0.25f, 3f),
            C(Cube, 0, 1.2f, -3.8f, 0.25f, 2.2f, 1.6f),
        }), PaintMat).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
        Piece(root.transform, "Metal", SaveMesh("Bomber_Metal", new List<CombineInstance>
        {
            C(Cyl, 3.5f, -0.5f, 0.2f, 0.8f, 1.6f, 0.8f, 90f),
            C(Cyl, -3.5f, -0.5f, 0.2f, 0.8f, 1.6f, 0.8f, 90f),
            C(Cube, 0, 0, -0.5f, 4.5f, 0.2f, 1.6f, 0, 0, 0),
        }), MetalMat);
        GameObject glow = Piece(root.transform, "Glow", SaveMesh("Bomber_Glow", new List<CombineInstance>
        {
            C(Cyl, 3.5f, -0.5f, -1.45f, 0.55f, 0.05f, 0.55f, 90f),
            C(Cyl, -3.5f, -0.5f, -1.45f, 0.55f, 0.05f, 0.55f, 90f),
        }), Emissive("GroundEngineGlow", new Color(1f, 0.6f, 0.3f), new Color(3f, 1.4f, 0.5f)));
        glow.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return SavePrefab(root, $"{GroundPrefabFolder}/Bomber.prefab");
    }

    private static GameObject BuildLightningPrefab()
    {
        GameObject root = new GameObject("LightningBolt");
        GameObject bolt = Piece(root.transform, "Bolt", SaveMesh("Lightning_Bolt", new List<CombineInstance>
        {
            C(PrimitiveType.Cylinder, 0, 10f, 0, 0.35f, 10f, 0.35f, 0, 0, 4f),
            C(PrimitiveType.Cylinder, 1.2f, 28f, 0, 0.3f, 8.5f, 0.3f, 0, 0, -9f),
            C(PrimitiveType.Cylinder, -0.4f, 45f, 0, 0.25f, 9f, 0.25f, 0, 0, 7f),
        }), Emissive("GroundLightning", new Color(0.85f, 0.9f, 1f), new Color(6f, 7f, 9f)));
        bolt.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        Light flash = new GameObject("Flash").AddComponent<Light>();
        flash.transform.SetParent(root.transform, false);
        flash.transform.localPosition = new Vector3(0f, 8f, 0f);
        flash.type = LightType.Point;
        flash.range = 70f;
        flash.intensity = 25f;
        flash.color = new Color(0.8f, 0.85f, 1f);
        return SavePrefab(root, $"{GroundPrefabFolder}/LightningBolt.prefab");
    }

    private static GameObject BuildBunkerPrefab()
    {
        const PrimitiveType Cube = PrimitiveType.Cube;
        int layer = LayerMask.NameToLayer("Ground");
        GameObject root = new GameObject("Bunker") { layer = layer };
        Mesh body = SaveMesh("Bunker_Body", new List<CombineInstance>
        {
            C(Cube, 0, 0.9f, -0.3f, 5f, 1.8f, 3.4f),
            C(Cube, 0, 2.05f, -0.3f, 5.6f, 0.5f, 4f),
            C(Cube, 2.9f, 0.5f, 1.6f, 1.2f, 1f, 0.8f, 0, 25f, 0),
            C(Cube, -2.9f, 0.5f, 1.6f, 1.2f, 1f, 0.8f, 0, -25f, 0),
        });
        GameObject bodyPiece = Piece(root.transform, "Body", body, Lit("GroundConcrete", new Color(0.5f, 0.5f, 0.47f), 0.08f), layer);
        bodyPiece.AddComponent<MeshCollider>().sharedMesh = body;
        Piece(root.transform, "Paint", SaveMesh("Bunker_Paint", new List<CombineInstance>
        {
            C(Cube, 0, 1.45f, 1.42f, 3.6f, 0.12f, 0.05f),
        }), PaintMat, layer);
        Piece(root.transform, "Metal", SaveMesh("Bunker_Slit", new List<CombineInstance>
        {
            C(Cube, 0, 1.25f, 1.41f, 3.4f, 0.3f, 0.06f),
        }), Opaque("GroundSlit", new Color(0.02f, 0.02f, 0.02f)), layer);
        NavMeshModifier modifier = root.AddComponent<NavMeshModifier>();
        modifier.overrideArea = true;
        modifier.area = 1;
        CoverProp cover = root.AddComponent<CoverProp>();
        cover.heavy = true;
        cover.radius = 3.2f;
        cover.destructible = true;
        GroundGarrison garrison = root.AddComponent<GroundGarrison>();
        garrison.capacity = 1;
        garrison.protection = Mathf.Min(0.85f, GroundBattleRules.GarrisonProtection + 0.15f);
        garrison.firePorts = true;
        garrison.enterRadius = 5f;
        return SavePrefab(root, $"{GroundPrefabFolder}/Bunker.prefab");
    }

    private static GameObject BuildWreckPrefab()
    {
        const PrimitiveType Cube = PrimitiveType.Cube, Cyl = PrimitiveType.Cylinder, Sphere = PrimitiveType.Sphere;
        int layer = LayerMask.NameToLayer("Ground");
        GameObject root = new GameObject("VehicleWreck") { layer = layer };
        Mesh hull = SaveMesh("Wreck_Hull", new List<CombineInstance>
        {
            C(Cube, 0, 0.55f, 0, 2.4f, 1f, 3.6f, 6f, 12f, 14f),
            C(Cube, 0.2f, 1.2f, -0.4f, 1.4f, 0.6f, 1.6f, -10f, 30f, 8f),
            C(Cyl, -0.6f, 1.1f, 1.4f, 0.2f, 1f, 0.2f, 70f, 20f, 0),
        });
        GameObject hullPiece = Piece(root.transform, "Hull", hull, Lit("GroundBurnt", new Color(0.1f, 0.09f, 0.085f), 0.15f, 0.4f), layer);
        hullPiece.AddComponent<MeshCollider>().sharedMesh = hull;
        Piece(root.transform, "Scorch", SaveMesh("Wreck_Scorch", new List<CombineInstance>
        {
            C(Sphere, 0, 0.02f, 0, 4.6f, 0.08f, 5.4f),
        }), Lit("GroundScorched", new Color(0.12f, 0.11f, 0.1f), 0.05f), layer).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        GameObject smoke = new GameObject("Smoke");
        smoke.transform.SetParent(root.transform, false);
        AddParticles(smoke, "GroundWreckSmoke", new ParticleSpec
        {
            color = new Color(0.12f, 0.12f, 0.12f, 0.55f), rate = 6f, lifetime = 5f, speed = 0.5f, sizeMin = 1.5f, sizeMax = 3f, height = 1.4f, depth = 0.5f, area = 1f, drift = new Vector3(0.6f, 2.2f, 0.2f), max = 60
        });
        NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.size = new Vector3(2.6f, 1.6f, 3.8f);
        obstacle.center = new Vector3(0f, 0.8f, 0f);
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
        CoverProp cover = root.AddComponent<CoverProp>();
        cover.heavy = true;
        cover.wreck = true;
        cover.destructible = true;
        return SavePrefab(root, $"{GroundPrefabFolder}/VehicleWreck.prefab");
    }

    private static GameObject BuildZoneMarkerPrefab()
    {
        GameObject root = new GameObject("LandingZoneMarker");
        GameObject ring = Piece(root.transform, "Ring", Primitive(PrimitiveType.Cylinder), Transparent("GroundLandingZone", new Color(0.4f, 0.85f, 1f, 0.22f)));
        ring.transform.localScale = new Vector3(24f, 0.02f, 24f);
        ring.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        GameObject beacon = Piece(root.transform, "Beacon", Primitive(PrimitiveType.Cylinder), Emissive("GroundLandingBeacon", new Color(0.4f, 0.85f, 1f), new Color(0.8f, 1.8f, 2.4f)));
        beacon.transform.localScale = new Vector3(0.4f, 6f, 0.4f);
        beacon.transform.localPosition = new Vector3(0f, 6f, 0f);
        beacon.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        return SavePrefab(root, $"{GroundPrefabFolder}/LandingZoneMarker.prefab");
    }

    private static void BuildSquadStatus(Squad squad, Transform bar)
    {
        Mesh quad = Primitive(PrimitiveType.Quad);
        GameObject moraleBack = Piece(bar, "MoraleBack", quad, Opaque("GroundBarBack", new Color(0.05f, 0.05f, 0.05f)));
        moraleBack.transform.localPosition = new Vector3(0f, -1.25f, 0f);
        moraleBack.transform.localScale = new Vector3(1f, 0.6f, 1f);
        moraleBack.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        GameObject moraleFill = Piece(bar, "MoraleFill", quad, Opaque("GroundMoraleFill", new Color(0.4f, 0.7f, 1f)));
        moraleFill.transform.localPosition = new Vector3(0f, -1.25f, -0.01f);
        moraleFill.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        squad.moraleFill = moraleFill.transform;

        squad.suppressedIcon = StatusIcon(squad.transform, "SuppressedIcon", PrimitiveType.Sphere, Emissive("GroundPinned", new Color(1f, 0.85f, 0.2f), new Color(2f, 1.6f, 0.3f)), new Vector3(-1.4f, 4.3f, 0f), 0.55f);
        squad.brokenIcon = StatusIcon(squad.transform, "BrokenIcon", PrimitiveType.Sphere, Emissive("GroundBroken", new Color(1f, 0.2f, 0.15f), new Color(2.4f, 0.3f, 0.2f)), new Vector3(-1.4f, 4.3f, 0f), 0.65f);
        GameObject hero = StatusIcon(squad.transform, "HeroIcon", PrimitiveType.Cube, Emissive("GroundHeroMark", new Color(1f, 0.8f, 0.3f), new Color(2.6f, 2f, 0.6f)), new Vector3(0f, 4.9f, 0f), 0.7f);
        hero.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
        squad.heroIcon = hero;
    }

    private static GameObject StatusIcon(Transform parent, string name, PrimitiveType type, Material material, Vector3 position, float size)
    {
        GameObject icon = Piece(parent, name, Primitive(type), material);
        icon.transform.localPosition = position;
        icon.transform.localScale = Vector3.one * size;
        icon.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        icon.SetActive(false);
        return icon;
    }

    private static void BuildSelectionPreviews(GroundSelection selection)
    {
        GameObject line = new GameObject("BombingRunPreview");
        LineRenderer renderer = line.AddComponent<LineRenderer>();
        Material material = AssetDatabase.LoadAssetAtPath<Material>($"{GroundMaterialFolder}/GroundStrikeLine.mat");
        if (material == null)
        {
            material = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(material, $"{GroundMaterialFolder}/GroundStrikeLine.mat");
        }
        renderer.sharedMaterial = material;
        renderer.startColor = renderer.endColor = new Color(1f, 0.45f, 0.1f, 0.45f);
        renderer.positionCount = 2;
        renderer.useWorldSpace = true;
        renderer.alignment = LineAlignment.TransformZ;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.numCapVertices = 4;
        line.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        line.SetActive(false);

        GameObject circle = new GameObject("StrikeCirclePreview");
        GameObject disc = Piece(circle.transform, "Disc", Primitive(PrimitiveType.Cylinder), Transparent("GroundStrikeCircle", new Color(1f, 0.55f, 0.1f, 0.5f)));
        disc.transform.localScale = new Vector3(1f, 0.02f, 1f);
        disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        circle.SetActive(false);

        SerializedObject data = new SerializedObject(selection);
        Set(data, "strikePreview", renderer);
        Set(data, "circlePreview", circle.transform);
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
