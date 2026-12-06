using System;
using System.Collections.Generic;
using UnityEngine;

public enum HeroBuff
{
    Accuracy,
    Range,
    Speed,
    AbilityCooldown,
    Damage,
    ShieldRegen,
    HullRepair,
    FighterLaunch,
    Resolve,
    Reinforcement
}

public class HeroDefinition
{
    public const string DataPath = "Heroes/Heroes";

    public string id;
    public string name;
    public string title;
    public string factionName;
    public string shipClass;
    public string flagshipName;
    public string biography;
    public float powerMultiplier = 1.35f;
    public Color portraitTint = Color.white;
    public int era;
    public bool auto = true;
    public bool leader;
    public string successor;
    public readonly Dictionary<HeroBuff, float> buffs = new Dictionary<HeroBuff, float>();

    private Sprite portrait;
    private bool portraitLoaded;

    public Sprite Portrait
    {
        get
        {
            if (portraitLoaded) return portrait;
            portraitLoaded = true;
            portrait = Resources.Load<Sprite>("Heroes/" + id);
            if (portrait == null)
            {
                Texture2D texture = Resources.Load<Texture2D>("Heroes/" + id);
                if (texture != null) portrait = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            }
            return portrait;
        }
    }

    public float BaseBuff(HeroBuff buff) => buffs.TryGetValue(buff, out float value) ? value : 0f;

    public float Buff(HeroBuff buff) => (BaseBuff(buff) + HeroProgress.TraitBuff(id, buff)) * HeroProgress.BuffScale(id);

    public float Power => powerMultiplier * HeroProgress.PowerScale(id);

    public string BuffSummary()
    {
        List<string> parts = new List<string>();
        foreach (HeroBuff buff in Enum.GetValues(typeof(HeroBuff)))
        {
            float value = Buff(buff);
            if (value > 0f) parts.Add($"+{value * 100f:0}% {Describe(buff)}");
        }
        HeroProgress.Record record = HeroProgress.Of(id);
        if (record != null && record.rank > 1) parts.Insert(0, $"Rank {record.rank}{(record.traits.Count > 0 ? " - " + string.Join(", ", record.traits) : "")}");
        return string.Join("\n", parts);
    }

    public static string Describe(HeroBuff buff)
    {
        switch (buff)
        {
            case HeroBuff.AbilityCooldown: return "ability recharge";
            case HeroBuff.ShieldRegen: return "shield recharge";
            case HeroBuff.HullRepair: return "hull repair / min";
            case HeroBuff.FighterLaunch: return "squadron launch rate";
            case HeroBuff.Resolve: return "resolve";
            case HeroBuff.Reinforcement: return "reinforcement speed";
            default: return buff.ToString().ToLowerInvariant();
        }
    }

    [Serializable]
    private class BuffData
    {
        public string buff;
        public float value;
    }

    [Serializable]
    private class HeroData
    {
        public string id;
        public string name;
        public string title;
        public string factionName;
        public string shipClass;
        public string flagshipName;
        public string biography;
        public float powerMultiplier = 1.35f;
        public Color portraitTint = Color.white;
        public int era;
        public bool auto = true;
        public bool leader;
        public string successor;
        public List<BuffData> buffs = new List<BuffData>();
    }

    [Serializable]
    private class HeroFile
    {
        public List<HeroData> heroes = new List<HeroData>();
    }

    private static List<HeroDefinition> all;

    public static IReadOnlyList<HeroDefinition> All => all ??= Load();

    public static HeroDefinition Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (HeroDefinition hero in All) if (hero.id == id) return hero;
        return null;
    }

    public static List<HeroDefinition> Parse(string json)
    {
        List<HeroDefinition> list = new List<HeroDefinition>();
        HeroFile file = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<HeroFile>(json);
        if (file?.heroes == null) return list;
        foreach (HeroData data in file.heroes)
        {
            if (data == null || string.IsNullOrEmpty(data.id)) continue;
            HeroDefinition hero = new HeroDefinition
            {
                id = data.id, name = data.name, title = data.title, factionName = data.factionName,
                shipClass = data.shipClass, flagshipName = data.flagshipName, biography = data.biography,
                powerMultiplier = data.powerMultiplier, portraitTint = data.portraitTint,
                era = data.era, auto = data.auto, leader = data.leader, successor = data.successor
            };
            foreach (BuffData buff in data.buffs)
            {
                if (buff != null && Enum.TryParse(buff.buff, out HeroBuff kind)) hero.buffs[kind] = buff.value;
            }
            list.Add(hero);
        }
        return list;
    }

    private static List<HeroDefinition> Load()
    {
        TextAsset asset = Resources.Load<TextAsset>(DataPath);
        if (asset == null) Debug.LogWarning($"No hero data at Resources/{DataPath}.json");
        return Parse(asset != null ? asset.text : null);
    }
}
