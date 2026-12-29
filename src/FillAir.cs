// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.24.0: what is seen in the air in a fill with depth: the jet, drops, and thin threads and drips that hang from the
    /// goo. Threads are only to be seen: no goo goes into them.
    /// </summary>
    internal sealed partial class FillSim
    {
        /// <summary>A bit of it as it is drawn: an oval, half as long and wide as La, Lb.</summary>
        public struct AirDab { public Vector2 P, D; public float La, Lb, W, Tone, Gone; }
        public AirDab[] Air = new AirDab[64];
        public int AirN;
        /// <summary>This is a frame of a recording: Air is what was seen then, and Born counts back from its newest goo.</summary>
        public bool Given;
        private int _airSeen = -1;

        private void Dab(Vector2 p, Vector2 d, float la, float lb, float w, float tone, float gone)
        {
            if (AirN >= Air.Length) System.Array.Resize(ref Air, Air.Length * 2);
            Air[AirN++] = new AirDab { P = p, D = d, La = la, Lb = lb, W = w, Tone = tone, Gone = gone };
        }

        /// <summary>Works out what there is to be drawn in the air.</summary>
        public void Airs()
        {
            if (Given || _airSeen == Seen) return;
            _airSeen = Seen;
            AirN = 0;
            if (Depth <= 0f || _mw == 0) return;
            float rag = Now.Ragged, len = Mathf.Max(0.01f, Now.Length);
            for (int i = 0; i < Count; i++)
            {
                if (A[i].Jet == 0) continue;
                Dot a = A[i];
                float v = a.V.magnitude, gone = 1f - a.Fade;
                Vector2 d = v > 1e-4f ? a.V / v : new Vector2(0f, 1f);
                if (a.Loose != 0)
                {
                    float r = S * (0.62f + 1.1f * a.Seed * a.Seed), st = 1f + Mathf.Clamp(0.45f * v, 0f, 0.8f);
                    Dab(a.P, d, r * 1.25f * st, r * 1.25f / Mathf.Sqrt(st), 1f, 0.35f + 0.5f * a.Tone, gone);
                    continue;
                }
                float full = Mathf.Clamp(a.Crowd, 0.08f, 3f), b = a.Born, way = Mathf.Clamp01(a.P.y / (0.9f * len));
                float lump = Mathf.Max(0.25f, 1f + rag * 1.1f * (Noise(38f * b + 0.7f * _s1) - 0.5f)), fat = Mathf.Sqrt(full) * lump;
                // as long as it takes to reach the next one
                float la = Mathf.Max(2f, 1.35f * 0.866f / full) * S, most = Mathf.Max(0f, a.P.y) / Mathf.Max(0.05f, Mathf.Abs(d.y)) + 1.2f * S;
                // wider where it lands
                float back, room; Vector2 s; At(a.P, out back, out s, out room);
                float foot = 1f + 0.55f * Mathf.Clamp01((a.Z / Mathf.Max(1e-4f, back) - 0.72f) / 0.28f) * Mathf.Clamp01(3f * way - 0.6f);
                if (rag <= 0.02f) { Dab(a.P, d, Mathf.Min(2f * la, most), 1.65f * S * fat * foot, 1f, a.Tone, gone); continue; }
                // cords that part and join again
                Vector2 side = new Vector2(-d.y, d.x);
                for (int c = 0; c < 3; c++)
                {
                    float o = rag * S * (0.4f + 2.4f * way) * Mathf.Min(1.5f, Mathf.Sqrt(full)) * 2f * (Noise(17f * b + 31.3f * c + _s2) - 0.5f) + (c - 1) * 0.28f * S * fat;
                    float lb = 1.45f * S * fat * foot * (c == 1 ? 0.9f : 0.35f + 0.7f * Noise(24f * b + 53.1f * c));
                    Dab(a.P + side * o - d * Mathf.Min(most * 0.5f, (c == 1 ? 0f : 1.1f + Noise(24f * b + 9.7f * c)) * S), d, Mathf.Min(la, most), lb, 0.8f, Noise(48f * b + 11.7f * c), gone);
                }
            }
            ThreadDabs();
        }
    }
}
