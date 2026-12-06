using System;

namespace Osiris.GrandAdmiral
{
    public sealed class GAStrategicState
    {
        public double[] Features;
        public double[] Hidden;
        public double Value;
    }

    public sealed class GAPick
    {
        public int Action;
        public double Probability;
        public double[] Distribution;
        public double[][] Candidates;
    }

    public sealed class GAStrategistPolicy
    {
        private readonly GANet net;
        private readonly Random random;

        public double Temperature { get; }
        public double Exploration { get; }
        public int ModelVersion { get; }

        public GAStrategistPolicy(GAModel model, int seed, double? explorationOverride = null)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            net = model.Galactic ?? throw new ArgumentException("model has no galactic network");
            ModelVersion = model.Version;
            random = new Random(seed);
            Temperature = model.Knob(GASpec.Knob.Temperature);
            Exploration = explorationOverride.HasValue
                ? GASpec.ClampKnob(GASpec.Knob.Exploration, explorationOverride.Value)
                : model.Knob(GASpec.Knob.Exploration);
        }

        public static double[] Round(double[] values)
        {
            double[] x = new double[values.Length];
            for (int i = 0; i < x.Length; i++) x[i] = GASpec.Round(GASpec.Clamp(values[i], -10, 10));
            return x;
        }

        public GAStrategicState Evaluate(double[] features)
        {
            if (features == null || features.Length != GAStrategistSpec.NFeatures) throw new ArgumentException("feature vector has the wrong length");
            double[] x = Round(features);
            double[] h = net.Trunk(x);
            return new GAStrategicState { Features = x, Hidden = h, Value = net.Value(h) };
        }

        public double[] Distribution(GAStrategicState state, GADecision decision, double[][] rounded)
        {
            double[] scores = net.Scores(decision, state.Hidden, rounded);
            return GAPolicy.MaskedSoftmax(scores, 0, scores.Length, null, Temperature, Exploration);
        }

        public GAPick Choose(GAStrategicState state, GADecision decision, double[][] candidates)
        {
            if (candidates == null || candidates.Length < 2) return null;
            int n = Math.Min(candidates.Length, GAStrategistSpec.MaxCandidates[(int)decision]);
            double[][] rounded = new double[n][];
            for (int i = 0; i < n; i++) rounded[i] = Round(candidates[i]);
            double[] p = Distribution(state, decision, rounded);
            int a = Sample(p);
            return new GAPick { Action = a, Probability = p[a], Distribution = p, Candidates = rounded };
        }

        public static GAPick Teacher(GADecision decision, double[][] candidates, int chosen)
        {
            if (candidates == null || candidates.Length < 2 || chosen < 0) return null;
            int n = Math.Min(candidates.Length, GAStrategistSpec.MaxCandidates[(int)decision]);
            if (chosen >= n) return null;
            double[][] rounded = new double[n][];
            for (int i = 0; i < n; i++) rounded[i] = Round(candidates[i]);
            return new GAPick { Action = chosen, Probability = 1.0, Candidates = rounded };
        }

        private int Sample(double[] distribution)
        {
            double roll = random.NextDouble();
            double running = 0;
            int last = -1;
            for (int i = 0; i < distribution.Length; i++)
            {
                if (distribution[i] <= 0) continue;
                last = i;
                running += distribution[i];
                if (roll < running) return i;
            }
            return last;
        }
    }
}
