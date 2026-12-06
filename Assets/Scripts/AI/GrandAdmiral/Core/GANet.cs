using System;
using System.IO;

namespace Osiris.GrandAdmiral
{
    public sealed class GANet
    {
        public const int SectionHeaderSize = 18;

        private sealed class Scorer
        {
            public int Width;
            public double[] U, V, b, v;
        }

        public int Inputs { get; private set; }
        public int Hidden { get; private set; }
        public int ScoreHidden { get; private set; }

        private double[] inMean, inStd, w1, b1, wv;
        private double bv;
        private Scorer[] scorers;

        public static GANet Read(BinaryReader reader, long available)
        {
            if (available < SectionHeaderSize) throw new GAFormatException("truncated galactic section");
            if (reader.ReadByte() != 'O' || reader.ReadByte() != 'G' || reader.ReadByte() != 'A' || reader.ReadByte() != 'G')
                throw new GAFormatException("bad galactic magic");
            int schema = reader.ReadUInt16();
            int nIn = reader.ReadUInt16();
            int nHidden = reader.ReadUInt16();
            int nScore = reader.ReadUInt16();
            int[] widths = { reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16() };
            if (nIn < 1 || nIn > 512 || nHidden < 1 || nHidden > GAModel.MaxHidden || nScore < 1 || nScore > GAModel.MaxHidden)
                throw new GAFormatException("implausible galactic dimensions");
            long floats = 2L * nIn + (long)nHidden * nIn + nHidden + nHidden + 1;
            foreach (int w in widths)
            {
                if (w < 1 || w > 512) throw new GAFormatException("implausible galactic dimensions");
                floats += (long)nScore * w + (long)nScore * nHidden + nScore + nScore;
            }
            if (available != SectionHeaderSize + floats * 4) throw new GAFormatException("galactic section length mismatch");

            GANet net = new GANet { Inputs = nIn, Hidden = nHidden, ScoreHidden = nScore };
            net.inMean = ReadFloats(reader, nIn);
            net.inStd = ReadFloats(reader, nIn);
            net.w1 = ReadFloats(reader, nHidden * nIn);
            net.b1 = ReadFloats(reader, nHidden);
            net.wv = ReadFloats(reader, nHidden);
            net.bv = ReadFloats(reader, 1)[0];
            net.scorers = new Scorer[widths.Length];
            for (int k = 0; k < widths.Length; k++)
            {
                net.scorers[k] = new Scorer
                {
                    Width = widths[k],
                    U = ReadFloats(reader, nScore * widths[k]),
                    V = ReadFloats(reader, nScore * nHidden),
                    b = ReadFloats(reader, nScore),
                    v = ReadFloats(reader, nScore)
                };
            }
            foreach (double s in net.inStd)
            {
                if (!(s > 0)) throw new GAFormatException("non-positive galactic input scale");
            }
            bool current = schema == GAStrategistSpec.GalacticSchema && nIn == GAStrategistSpec.NFeatures
                && widths[0] == GAStrategistSpec.FleetWidth && widths[1] == GAStrategistSpec.BuildWidth
                && widths[2] == GAStrategistSpec.GroundWidth;
            return current ? net : null;
        }

        private static double[] ReadFloats(BinaryReader reader, int count)
        {
            double[] values = new double[count];
            for (int i = 0; i < count; i++)
            {
                float f = reader.ReadSingle();
                if (float.IsNaN(f) || float.IsInfinity(f)) throw new GAFormatException("non-finite galactic weights");
                values[i] = f;
            }
            return values;
        }

        public double[] Trunk(double[] x)
        {
            if (x == null || x.Length != Inputs) throw new ArgumentException("feature vector has the wrong length");
            double[] h = new double[Hidden];
            for (int j = 0; j < Hidden; j++)
            {
                double sum = b1[j];
                int row = j * Inputs;
                for (int i = 0; i < Inputs; i++) sum += w1[row + i] * ((x[i] - inMean[i]) / inStd[i]);
                h[j] = Math.Tanh(sum);
            }
            return h;
        }

        public double Value(double[] h)
        {
            double sum = bv;
            for (int j = 0; j < Hidden; j++) sum += wv[j] * h[j];
            return sum;
        }

        public double[] Scores(GADecision decision, double[] h, double[][] candidates)
        {
            Scorer s = scorers[(int)decision];
            double[] context = new double[ScoreHidden];
            for (int k = 0; k < ScoreHidden; k++)
            {
                double sum = s.b[k];
                int row = k * Hidden;
                for (int j = 0; j < Hidden; j++) sum += s.V[row + j] * h[j];
                context[k] = sum;
            }
            double[] scores = new double[candidates.Length];
            for (int n = 0; n < candidates.Length; n++)
            {
                double[] c = candidates[n];
                if (c == null || c.Length != s.Width) throw new ArgumentException("candidate has the wrong width");
                double score = 0;
                for (int k = 0; k < ScoreHidden; k++)
                {
                    double pre = context[k];
                    int row = k * s.Width;
                    for (int i = 0; i < s.Width; i++) pre += s.U[row + i] * c[i];
                    score += s.v[k] * Math.Tanh(pre);
                }
                scores[n] = score;
            }
            return scores;
        }
    }
}
