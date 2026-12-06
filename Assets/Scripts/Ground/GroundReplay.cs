using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public class GroundReplayUnit
{
    public int id;
    public string type;
    public string name;
    public int side;
    public Color color;
}

[Serializable]
public class GroundReplayFrame
{
    public float time;
    public List<int> ids = new List<int>();
    public List<Vector3> positions = new List<Vector3>();
    public List<float> headings = new List<float>();
    public List<float> strengths = new List<float>();
}

[Serializable]
public class GroundReplayEvent
{
    public float time;
    public int kind;
    public Vector3 from;
    public Vector3 to;
    public float size;
}

[Serializable]
public class GroundReplayData
{
    public string planetName;
    public string mapKey;
    public int region;
    public bool capital;
    public GroundBuildingKind[] buildings = new GroundBuildingKind[0];
    public GroundMission mission;
    public GroundWeather weather;
    public int ruinedAtStart;
    public bool attackerWon;
    public float length;
    public string recordedAt;
    public List<GroundReplayUnit> units = new List<GroundReplayUnit>();
    public List<GroundReplayFrame> frames = new List<GroundReplayFrame>();
    public List<GroundReplayEvent> events = new List<GroundReplayEvent>();
    [NonSerialized] public GroundMap map;

    public const int EventBlast = 0;
    public const int EventLance = 1;
    public const int EventBombing = 2;
    public const int EventBombardment = 3;

    public static string Folder => Path.Combine(Application.persistentDataPath, "GroundReplays");

    public string Save()
    {
        Directory.CreateDirectory(Folder);
        string file = Path.Combine(Folder, $"{GroundMap.Key(planetName)}_{DateTime.Now:yyyyMMdd_HHmmss}.json");
        File.WriteAllText(file, JsonUtility.ToJson(this));
        return file;
    }

    public static GroundReplayData Load(string file)
    {
        if (!File.Exists(file)) return null;
        GroundReplayData data = JsonUtility.FromJson<GroundReplayData>(File.ReadAllText(file));
        if (data != null) data.map = Resources.Load<GroundMap>(GroundMap.ResourceFolder + "/" + data.mapKey);
        return data;
    }

    public static string[] Files() => Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json").OrderByDescending(f => f).ToArray() : new string[0];
}

public class GroundReplayRecorder
{
    private const float Interval = 0.5f;

    public GroundReplayData Data { get; private set; }

    private readonly GroundBattleManager battle;
    private readonly Dictionary<Squad, int> ids = new Dictionary<Squad, int>();
    private float timer;

    public GroundReplayRecorder(GroundBattleManager owner)
    {
        battle = owner;
        Data = new GroundReplayData
        {
            planetName = owner.Context.planetName,
            mapKey = GroundMap.Key(owner.Context.planetName),
            region = owner.Context.region,
            capital = owner.Context.capitalRegion,
            buildings = owner.Context.buildings,
            mission = owner.Context.mission,
            weather = owner.Weather,
            ruinedAtStart = owner.Context.startRuinedMask,
            map = owner.Context.map,
            recordedAt = DateTime.Now.ToString("s")
        };
    }

    public void Tick(float deltaTime)
    {
        timer -= deltaTime;
        if (timer > 0f) return;
        timer = Interval;
        GroundReplayFrame frame = new GroundReplayFrame { time = battle.Elapsed };
        foreach (Squad squad in Squad.All)
        {
            if (!squad.Alive) continue;
            if (!ids.TryGetValue(squad, out int id))
            {
                id = ids.Count + 1;
                ids[squad] = id;
                Data.units.Add(new GroundReplayUnit { id = id, type = squad.type != null ? squad.type.name : "", name = squad.Label, side = squad.Side, color = squad.PaintColor });
            }
            frame.ids.Add(id);
            frame.positions.Add(squad.Position);
            frame.headings.Add(squad.transform.eulerAngles.y);
            frame.strengths.Add(squad.Garrisoned ? -squad.Strength : squad.Strength);
        }
        Data.frames.Add(frame);
    }

    public void Blast(Vector3 at, float size) => Data.events.Add(new GroundReplayEvent { time = battle.Elapsed, kind = GroundReplayData.EventBlast, from = at, size = size });

    public void Strike(GroundStrike strike, Vector3 from, Vector3 to)
    {
        int kind = GroundBattleRules.IsAirRun(strike) ? GroundReplayData.EventBombing : strike == GroundStrike.Bombardment ? GroundReplayData.EventBombardment : GroundReplayData.EventLance;
        Data.events.Add(new GroundReplayEvent { time = battle.Elapsed, kind = kind, from = from, to = to });
    }

    public void Finish(bool attackerWon)
    {
        Tick(Interval);
        Data.attackerWon = attackerWon;
        Data.length = battle.Elapsed;
        try { Data.Save(); }
        catch (Exception e) { Debug.LogWarning("Ground replay not saved: " + e.Message); }
    }
}

public class GroundReplayPlayer : MonoBehaviour
{
    public static GroundReplayPlayer Instance { get; private set; }

    public GroundReplayData Data { get; private set; }
    public float Time { get; private set; }
    public float Speed { get; set; } = 1f;
    public bool Paused { get; set; }

    private GroundBattleManager battle;
    private readonly Dictionary<int, List<Transform>> ghosts = new Dictionary<int, List<Transform>>();
    private readonly Dictionary<int, GroundReplayUnit> units = new Dictionary<int, GroundReplayUnit>();
    private int frameIndex;
    private int eventIndex;

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Begin(GroundBattleManager manager, GroundReplayData data)
    {
        battle = manager;
        Data = data;
        foreach (GroundReplayUnit unit in data.units) units[unit.id] = unit;
        manager.BuildReplayWorld(data);
    }

    private List<Transform> Ghost(int id)
    {
        if (ghosts.TryGetValue(id, out List<Transform> models)) return models;
        models = new List<Transform>();
        units.TryGetValue(id, out GroundReplayUnit unit);
        RegimentType type = unit != null ? GroundRoster.Find(unit.type) : null;
        int count = type != null ? type.squadSize : 4;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        Color tint = unit != null ? unit.color : Color.gray;
        block.SetColor("_BaseColor", tint);
        block.SetColor("_Color", tint);
        for (int i = 0; i < count; i++)
        {
            GameObject model = type != null && type.modelPrefab != null ? Instantiate(type.modelPrefab) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            foreach (Collider collider in model.GetComponentsInChildren<Collider>()) Destroy(collider);
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                if (renderer.name.StartsWith("Paint") || type == null || type.modelPrefab == null) renderer.SetPropertyBlock(block);
            model.transform.SetParent(battle.unitRoot, false);
            models.Add(model.transform);
        }
        ghosts[id] = models;
        return models;
    }

    private void Update()
    {
        if (Data == null || Data.frames.Count == 0) return;
        if (!Paused) Time = Mathf.Min(Data.length, Time + UnityEngine.Time.unscaledDeltaTime * Speed);

        while (frameIndex < Data.frames.Count - 2 && Data.frames[frameIndex + 1].time <= Time) frameIndex++;
        while (frameIndex > 0 && Data.frames[frameIndex].time > Time) frameIndex--;
        GroundReplayFrame a = Data.frames[frameIndex];
        GroundReplayFrame b = Data.frames[Mathf.Min(frameIndex + 1, Data.frames.Count - 1)];
        float t = b.time > a.time ? Mathf.Clamp01((Time - a.time) / (b.time - a.time)) : 0f;

        HashSet<int> alive = new HashSet<int>();
        for (int i = 0; i < a.ids.Count; i++)
        {
            int id = a.ids[i];
            int j = b.ids.IndexOf(id);
            Vector3 position = j >= 0 ? Vector3.Lerp(a.positions[i], b.positions[j], t) : a.positions[i];
            float heading = j >= 0 ? Mathf.LerpAngle(a.headings[i], b.headings[j], t) : a.headings[i];
            float strength = a.strengths[i];
            alive.Add(id);
            Place(Ghost(id), position, heading, strength);
        }
        foreach (KeyValuePair<int, List<Transform>> ghost in ghosts)
            if (!alive.Contains(ghost.Key)) foreach (Transform model in ghost.Value) if (model != null) model.gameObject.SetActive(false);

        while (eventIndex < Data.events.Count && Data.events[eventIndex].time <= Time)
        {
            Play(Data.events[eventIndex]);
            eventIndex++;
        }
        if (eventIndex > 0 && eventIndex <= Data.events.Count && Data.events[eventIndex - 1].time > Time + 1f) eventIndex = 0;
    }

    private void Place(List<Transform> models, Vector3 centre, float heading, float strength)
    {
        bool inside = strength < 0f;
        int visible = inside ? 0 : Mathf.CeilToInt(Mathf.Abs(strength) * models.Count - 0.001f);
        Quaternion rotation = Quaternion.Euler(0f, heading, 0f);
        int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(models.Count)));
        for (int i = 0; i < models.Count; i++)
        {
            Transform model = models[i];
            if (model == null) continue;
            bool show = i < visible;
            if (model.gameObject.activeSelf != show) model.gameObject.SetActive(show);
            if (!show) continue;
            int row = i / columns, column = i % columns;
            Vector3 offset = rotation * new Vector3((column - (columns - 1) * 0.5f) * 1.8f, 0f, -row * 1.8f);
            Vector3 at = centre + offset;
            at.y = GroundBattleManager.GroundHeight(at);
            model.position = at;
            model.rotation = rotation;
        }
    }

    private void Play(GroundReplayEvent e)
    {
        GroundFx fx = GroundFx.Instance;
        if (fx == null) return;
        switch (e.kind)
        {
            case GroundReplayData.EventBlast: fx.Blast(e.from + Vector3.up, e.size); break;
            case GroundReplayData.EventLance: fx.OrbitalBarrage(e.from, GroundBattleRules.OrbitalStrikeRadius, GroundBattleRules.OrbitalStrikeDelay, GroundBattleRules.OrbitalStrikeDuration, GroundBattleRules.OrbitalStrikeBolts, 1f, ReplayLaser); break;
            case GroundReplayData.EventBombing: fx.BombingRun(e.from, GroundBattleManager.BombingEnd(e.from, e.to), GroundBattleRules.BombingRunDelay, false); break;
            case GroundReplayData.EventBombardment:
                fx.Warning(e.from, GroundBattleRules.BombardmentRadius, GroundBattleRules.BombardmentDuration);
                fx.OrbitalBarrage(e.from, GroundBattleRules.BombardmentRadius, 1.5f, GroundBattleRules.BombardmentDuration, GroundBattleRules.BombardmentShells, 1.5f, ReplayLaser);
                break;
        }
    }

    private static readonly Color ReplayLaser = new Color(1f, 0.35f, 0.25f);

    public void Seek(float time)
    {
        Time = Mathf.Clamp(time, 0f, Data != null ? Data.length : 0f);
        eventIndex = Data != null ? Data.events.FindIndex(e => e.time >= Time) : 0;
        if (eventIndex < 0) eventIndex = Data != null ? Data.events.Count : 0;
    }

    public void Exit()
    {
        GroundBattleContext context = GroundBattleContext.Instance;
        string target = context != null && !string.IsNullOrEmpty(context.replayReturn) ? context.replayReturn : GroundBattleContext.ReturnScene;
        if (context != null)
        {
            context.replay = null;
            context.replayReturn = null;
        }
        SceneManager.LoadScene(target);
    }
}
