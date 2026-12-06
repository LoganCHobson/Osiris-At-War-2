using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Osiris.GrandAdmiral
{
    public sealed class GACampaignRecord
    {
        public const double MaxDuration = 1800;

        public sealed class Tick
        {
            public double Time;
            public double[] Features;
            public readonly List<GAPick> Fleets = new List<GAPick>();
            public readonly List<GAPick> Builds = new List<GAPick>();
            public readonly List<GAPick> Ground = new List<GAPick>();

            public bool Empty => Fleets.Count == 0 && Builds.Count == 0 && Ground.Count == 0;
        }

        public string CampaignId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        public int ModelVersion;
        public string ClientVersion = "0";
        public bool Teacher;
        public bool VsPlayer;
        public double Temperature = 1.0, Exploration;
        public double GameTime, Duration;
        public double StartValueShare, EndValueShare, StartPowerShare, EndPowerShare;
        public string Outcome = "ongoing";
        public readonly List<Tick> Ticks = new List<Tick>();

        public bool Full => Ticks.Count >= GAStrategistSpec.MaxTicks;

        public void Add(Tick tick)
        {
            if (Full || tick == null || tick.Empty) return;
            while (tick.Fleets.Count > GAStrategistSpec.MaxFleetsPerTick) tick.Fleets.RemoveAt(tick.Fleets.Count - 1);
            while (tick.Builds.Count > GAStrategistSpec.MaxBuildPicks) tick.Builds.RemoveAt(tick.Builds.Count - 1);
            while (tick.Ground.Count > GAStrategistSpec.MaxGroundPicks) tick.Ground.RemoveAt(tick.Ground.Count - 1);
            Ticks.Add(tick);
        }

        public bool Uploadable => Ticks.Count > 0 && Duration > 0;

        public double Return()
        {
            double outcome = Outcome == "won" ? 0.5 : Outcome == "lost" ? -0.5 : 0.0;
            double value = 3.0 * (EndValueShare - StartValueShare) + 1.5 * (EndPowerShare - StartPowerShare) + outcome;
            return GASpec.Clamp(value, -1.5, 1.5);
        }

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder(64 * 1024);
            double end = Math.Min(Math.Max(Duration, 0.1), MaxDuration);
            sb.Append('{');
            Field(sb, "schema", GAStrategistSpec.CampaignRecordSchema); sb.Append(',');
            Field(sb, "galactic_schema", GAStrategistSpec.GalacticSchema); sb.Append(',');
            Field(sb, "campaign_id", CampaignId); sb.Append(',');
            Field(sb, "model_version", ModelVersion); sb.Append(',');
            Field(sb, "client_version", SafeVersion(ClientVersion)); sb.Append(',');
            Field(sb, "teacher", Teacher); sb.Append(',');
            Field(sb, "opponent", VsPlayer ? "player" : "ai"); sb.Append(',');
            Field(sb, "game_time", GASpec.Clamp(GameTime, 0, 86400)); sb.Append(',');
            Field(sb, "duration", end); sb.Append(',');
            Field(sb, "start_value_share", GASpec.Clamp(StartValueShare, 0, 1)); sb.Append(',');
            Field(sb, "end_value_share", GASpec.Clamp(EndValueShare, 0, 1)); sb.Append(',');
            Field(sb, "start_power_share", GASpec.Clamp(StartPowerShare, 0, 1)); sb.Append(',');
            Field(sb, "end_power_share", GASpec.Clamp(EndPowerShare, 0, 1)); sb.Append(',');
            Field(sb, "outcome", Outcome == "won" || Outcome == "lost" ? Outcome : "ongoing"); sb.Append(',');
            Field(sb, "temperature", GASpec.Clamp(Temperature, 0.25, 2.0)); sb.Append(',');
            Field(sb, "exploration", GASpec.Clamp(Exploration, 0.0, 0.2)); sb.Append(',');
            sb.Append("\"ticks\":[");
            double lastTime = 0;
            for (int i = 0; i < Ticks.Count; i++)
            {
                Tick tick = Ticks[i];
                if (i > 0) sb.Append(',');
                lastTime = Math.Max(lastTime, Math.Min(GASpec.Round(tick.Time), end));
                sb.Append('{');
                Field(sb, "t", lastTime);
                sb.Append(",\"x\":");
                Array(sb, tick.Features);
                sb.Append(",\"f\":");
                Picks(sb, tick.Fleets);
                sb.Append(",\"b\":");
                Picks(sb, tick.Builds);
                sb.Append(",\"g\":");
                Picks(sb, tick.Ground);
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static void Picks(StringBuilder sb, List<GAPick> picks)
        {
            sb.Append('[');
            for (int i = 0; i < picks.Count; i++)
            {
                if (i > 0) sb.Append(',');
                Pick(sb, picks[i]);
            }
            sb.Append(']');
        }

        private static void Pick(StringBuilder sb, GAPick pick)
        {
            sb.Append("{\"c\":[");
            for (int c = 0; c < pick.Candidates.Length; c++)
            {
                if (c > 0) sb.Append(',');
                Array(sb, pick.Candidates[c]);
            }
            sb.Append("],");
            Field(sb, "a", pick.Action); sb.Append(',');
            Field(sb, "p", GASpec.Clamp(pick.Probability, 1e-9, 1.0));
            sb.Append('}');
        }

        private static void Array(StringBuilder sb, double[] values)
        {
            sb.Append('[');
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(',');
                Number(sb, values[i]);
            }
            sb.Append(']');
        }

        private static void Field(StringBuilder sb, string name, double value) { sb.Append('"').Append(name).Append("\":"); Number(sb, value); }
        private static void Field(StringBuilder sb, string name, int value) { sb.Append('"').Append(name).Append("\":").Append(value.ToString(CultureInfo.InvariantCulture)); }
        private static void Field(StringBuilder sb, string name, bool value) { sb.Append('"').Append(name).Append("\":").Append(value ? "true" : "false"); }
        private static void Field(StringBuilder sb, string name, string value) { sb.Append('"').Append(name).Append("\":\"").Append(value).Append('"'); }

        private static void Number(StringBuilder sb, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) value = 0;
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            if (text.IndexOf('.') < 0 && text.IndexOf('E') < 0) text += ".0";
            sb.Append(text);
        }

        private static string SafeVersion(string version)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in version ?? "")
            {
                if (sb.Length >= 32) break;
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '.' || c == '-' || c == '+') sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "0";
        }
    }
}
