// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>One press of FILL: how much is still to come, and how it comes.</summary>
    internal struct FillShot
    {
        public float Left, Rate, Wide, On, Every, T;
        // 0.24.0, with depth: it comes in surges
        public float Surges, Area;                  // 0 steady to 1; what one spurt brings
        public int Seed;
        public bool Deep;

        /// <summary>What came out in the last step: how fast, times Strength; how thick, m; the how manieth surge.</summary>
        public float Fast, Now, Head;
        public int No;

        private const float One = 0.3f;             // seconds a surge takes, about

        /// <summary>How strongly it comes `t` seconds into a spurt: fast up, then weaker and weaker till the next surge pushes through.</summary>
        private float Force(float t, out int no)
        {
            int m = Mathf.Clamp(Mathf.RoundToInt(On / One), 1, 60);
            float x = Mathf.Clamp01(t / On) * m;
            no = Mathf.Min(m - 1, (int)x);
            float a = Edge(no, m), b = Edge(no + 1, m);
            if (x < a && no > 0) { no--; b = a; a = Edge(no, m); }
            else if (x >= b && no < m - 1) { no++; a = b; b = Edge(no + 1, m); }
            float u = (x - a) / (b - a), up = Mathf.Clamp01(u / 0.12f), f = up * up * (3f - 2f * up) * (0.07f + 0.93f * Mathf.Exp(-6f * u * u - 0.6f * u));
            Head = Mathf.Exp(-u * u * 50f);
            f *= no == 0 ? 1.1f : 0.75f + 0.45f * FillSim.Hash(Seed + 7 * no, 3);
            // it dies away in the end
            if (no == m - 1) f *= 1f - 0.75f * Mathf.Clamp01((u - 0.6f) / 0.4f);
            return Mathf.Max(0.04f, f);
        }

        private float Edge(int k, int m) => k <= 0 || k >= m ? k : k + 0.45f * (FillSim.Hash(Seed + 13 * k, 1) - 0.5f);

        /// <summary>How much comes in this step; 0: a pause.</summary>
        public float Step(float dt, float speed)
        {
            float t = Mathf.Repeat(T, Every), q = 0f;
            Fast = 1f; Now = Wide; No = 0; Head = 0f;
            if (t < On && Left > 0f)
            {
                if (!Deep || Surges <= 0f) q = Mathf.Min(Left, Rate * Mathf.Min(dt, On - t));
                else
                {
                    // the part of what this spurt still has to bring that falls into this step
                    int no; float now = Mathf.Lerp(1f, Force(t + 0.5f * Mathf.Min(dt, On - t), out no), Surges), head = Head * Surges, rest = 0f, left = On - t;
                    for (int k = 0; k < 40; k++) { int o; rest += Mathf.Lerp(1f, Force(t + left * (k + 0.5f) / 40f, out o), Surges); }
                    rest *= left / 40f;
                    int spurts = Mathf.CeilToInt(Left / Area - 0.001f) - 1;
                    float here = Left - Mathf.Max(0, spurts) * Area;
                    q = left <= dt * 1.001f ? here : Mathf.Min(here, here * now * dt / Mathf.Max(1e-6f, rest));
                    Fast = Mathf.Lerp(1f, 0.5f + 0.8f * now, Surges); No = no; Head = head;
                    Now = q / (speed * Fast * dt);
                }
                Left -= q;
            }
            T += dt;
            return q;
        }
    }
}
