// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 1.0.4: a balloon that touches things (Collision). Once a frame the points of its wall look for the nearest
    /// surface its goo may land on; in the frame's steps the wall is kept on the outer side of what was found there, pulls its
    /// neighbours along like rubber, and swings back when nothing is there any more.
    /// </summary>
    internal sealed partial class FillShape
    {
        public readonly Vector2[] Dent = new Vector2[N], DentV = new Vector2[N];   // how far it is pushed in, m
        public readonly Vector2[] Whole = new Vector2[N];                          // where the wall would be without
        public readonly bool[] Held = new bool[N];                                 // something is there
        public readonly Vector2[] On = new Vector2[N], Off = new Vector2[N];       // a place on its surface, and which way is out of it
        public bool Dented, Touching;
        private readonly Vector2[] _d0 = new Vector2[N], _v0 = new Vector2[N];

        /// <summary>A step of the dents.</summary>
        public void Press(float h, float bounce, Vector2 load)
        {
            if (!Dented && !Touching) { Puff = Lies = 0f; return; }
            if (h <= 0f) return;
            const int Sub = 4;
            const float w = 24f, pull = 45f * w * w;
            float damp = 2f * w * Mathf.Lerp(1f, 0.16f, Mathf.Clamp01(bounce)), still = 0.012f * _of.Length;
            float heavy = load.magnitude;
            Vector2 dn = heavy > 1e-4f ? load / heavy : Vector2.zero;
            _dn = dn;
            Lies += ((heavy > 0.02f ? Carried(dn) : 0f) - Lies) * (1f - Mathf.Exp(-h * 7f));
            if (Lies < 1e-3f) Lies = 0f;
            // goo that lies on something presses on the skin, the deeper the harder, and the skin follows it: flat below, wide at its sides
            float spread = Lies * heavy / (heavy + 0.35f), own = w * w * (1f - 0.94f * spread), weighs = DG * Lies * heavy / (1f + 0.3f * heavy);
            float whole = Size(Whole), len = _of.Length;
            h /= Sub;
            float most = 0f, fast = 0f;
            for (int s = 0; s < Sub; s++)
            {
                System.Array.Copy(Dent, _d0, N); System.Array.Copy(DentV, _v0, N);
                float level = 0f, all = 0f, tight = 0f;
                if (spread > 0f)
                {
                    for (int i = 0; i < N; i++) _pp[i] = Whole[i] + _d0[i];
                    for (int i = 1; i < N - 1; i++) { float ds = (_pp[i + 1] - _pp[i - 1]).magnitude; level += Vector2.Dot(_pp[i], dn) * ds; all += ds; }
                    level /= Mathf.Max(1e-6f, all);
                    // as much room in it as before
                    tight = spread * DP * len * (1f - Size(_pp) / Mathf.Max(1e-9f, whole));
                }
                for (int i = 1; i < N - 1; i++)
                {
                    Vector2 lap = _d0[i - 1] + _d0[i + 1] - 2f * _d0[i], lav = _v0[i - 1] + _v0[i + 1] - 2f * _v0[i];
                    Vector2 v = _v0[i] + (lap * pull - _d0[i] * own - _v0[i] * damp + lav * 30f) * h;
                    if (spread > 0f)
                    {
                        Vector2 e = _pp[i + 1] - _pp[i - 1];
                        float m = e.magnitude;
                        // its neck is only pulled along
                        float in0 = Mathf.Clamp01(Mathf.Min(i, N - 1 - i) / 26f); in0 *= in0;
                        if (m > 1e-7f) v += new Vector2(e.y, -e.x) * (in0 * (tight + weighs * (Vector2.Dot(_pp[i], dn) - level)) * h / m);
                    }
                    Vector2 d = _d0[i] + v * h;
                    if (Held[i])
                    {
                        float deep = Vector2.Dot(On[i] - Whole[i] - d, Off[i]);
                        if (deep > 0f)
                        {
                            d += Off[i] * deep;
                            float into = Vector2.Dot(v, Off[i]);
                            if (into < 0f) v -= Off[i] * into;
                            v *= 0.8f;
                        }
                    }
                    Dent[i] = d; DentV[i] = v;
                    if (s == Sub - 1) { most = Mathf.Max(most, d.sqrMagnitude); fast = Mathf.Max(fast, v.sqrMagnitude); }
                }
            }
            Deepest = Mathf.Sqrt(most) / Mathf.Max(1e-4f, _of.Length);
            Dent[0] = Dent[N - 1] = DentV[0] = DentV[N - 1] = Vector2.zero;
            Dented = most > 1e-10f || fast > 1e-8f;
            if (!Dented) { System.Array.Clear(Dent, 0, N); System.Array.Clear(DentV, 0, N); }
            Moving = fast > still * still * 0.01f;
            // what is pushed in here comes out elsewhere
            float lost = Dented && whole > 1e-9f ? Mathf.Clamp(1f - Area / whole, 0f, 0.45f) * (1f - spread) : 0f;
            Puff += ((1f / Mathf.Sqrt(1f - lost) - 1f) * (1f + Swell) - Puff) * (1f - Mathf.Exp(-h * Sub * 18f));
            if (!Dented && Puff < 1e-5f) Puff = 0f;
            else if (Puff > 0f) Dented = true;
        }

        internal static float DG = 95f, DP = 420f;
        private Vector2 _dn;
        private readonly Vector2[] _pp = new Vector2[N];

        /// <summary>How much of it lies on something, 0..1.</summary>
        public float Lies;

        private float Carried(Vector2 dn)
        {
            float sum = 0f;
            for (int i = 1; i < N - 1; i++) if (Held[i]) { float up = -Vector2.Dot(Off[i], dn); if (up > 0.3f) sum += up * 0.5f * (P[i + 1] - P[i - 1]).magnitude; }
            return Mathf.Clamp01(sum / (0.18f * _of.Length));
        }

        /// <summary>The deepest dent, as a part of its length.</summary>
        public float Deepest;

        /// <summary>A dent is coming or going.</summary>
        public bool Moving;

        /// <summary>How hard it leans on what it touches, as a whole: turning it round its opening (and how much less it does so when it turns), and along it.</summary>
        public float Turns, Less, Backs;

        /// <summary>What touches it now. `most`: how far it looks into things, m in the scene.</summary>
        public void Feel(Fill fill, SkinSet skin, int em)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Look(fill, skin, em);
            FeelTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        private void Look(Fill fill, SkinSet skin, int em)
        {
            float size = fill.Scale, len = _of.Length, gap = 0.001f + 0.002f * len * size, reach = gap + Mathf.Clamp(0.12f * len * size, 0.004f, 0.02f), deep = Mathf.Clamp(0.4f * len * size, 0.01f, 0.08f);
            // it is flat, but a balloon's rim is round: it is felt for from a little inside of its edge, as far as from there to the edge
            _rim = Mathf.Min(0.04f * len * size, 0.01f);
            // the wall was on the outer side of everything a frame ago: no deeper in than one of them has gone since then
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            float went = 0f;
            for (int i = 4; i < N - 4; i++)
            {
                Vector3 at = fill.World(P[i] + Nrm[i] * (_rim / size));
                lo = Vector3.Min(lo, at); hi = Vector3.Max(hi, at);
                _from[i] = _at[i];
                went = Mathf.Max(went, (at - _at[i]).sqrMagnitude);
                _at[i] = at;
            }
            went = Mathf.Sqrt(went);
            float gone = skin.Went(lo, hi, em);
            // what is fast is looked for further off
            _reach = _felt ? reach + Mathf.Min(0.04f, went + gone) : reach; _gap = gap; _em = em; _skin = skin; _fill = fill;
            _deep = _felt ? Mathf.Clamp(gap + 0.002f + gone + went, gap, deep) : deep;
            _most = deep; _new = !_felt;
            _felt = true;
            _odd = 0;
            System.Array.Copy(Held, _heldWas, N); System.Array.Copy(Off, _offWas, N);
            ParallelFor.Run(N / 2 - 4, _ask ?? (_ask = Ask), 8);
            // those between them only where something is
            bool any = false;
            for (int i = 4; i < N - 4 && !any; i += 2) any = Held[i];
            if (any)
            {
                _odd = 1;
                ParallelFor.Run(N / 2 - 5, _ask, 8);
            }
            else for (int i = 5; i < N - 5; i += 2) Held[i] = false;
            _skin = null; _fill = null;
            Turns = Less = Backs = 0f;
            Touching = any;
            if (!any) return;
            Lean(1f / len);
        }

        private readonly Vector3[] _at = new Vector3[N], _from = new Vector3[N];
        private readonly bool[] _loose = new bool[N];      // it was let go in something, and is not out of it yet
        private bool _new;
        private readonly float[] _ins = new float[N];      // how deep it was in something, m in the scene
        private float _rim, _reach, _deep, _most, _gap;
        private int _em, _odd;
        private SkinSet _skin;
        private Fill _fill;
        private bool _felt;
        private System.Action<int, int> _ask;

        /// <summary>Nothing is known of what is around it.</summary>
        public void Numb() { Touching = _felt = false; Turns = Less = Backs = 0f; System.Array.Clear(Held, 0, N); System.Array.Clear(_loose, 0, N); }

        private void Ask(int from, int to)
        {
            var fill = _fill;
            float size = fill.Scale, len = _of.Length;
            for (int q = from; q < to; q++)
            {
                int i = 4 + 2 * q + _odd;
                if (_odd == 1 && !Held[i - 1] && !Held[i + 1]) { Held[i] = false; continue; }
                bool was = Held[i];
                Vector2 old = Off[i];
                // as deep as it was, and as far as either went since
                float into = _odd == 1 ? Mathf.Max(_ins[i - 1], _ins[i + 1]) : _ins[i];
                Held[i] = false; _ins[i] = 0f;
                Vector3 at = _at[i];
                GooHit hit;
                if (_loose[i])
                {
                    if (_skin.Nearest(at, _gap + _rim, _most, out hit, _em, true) && !Beside(at, ref hit) && hit.Dist < _rim) continue;
                    _loose[i] = false;
                }
                Vector3 n, way;
                float along;
                // the wall itself was fast: what it met on its way, on the side it came from
                if (!was && !_new && (at - _from[i]).sqrMagnitude > 0.003f * 0.003f && _skin.Sweep(_from[i], at, _gap + _rim, _em, out hit, out along))
                {
                    n = hit.Normal;
                    if (Vector3.Dot(_from[i] - hit.Point, n) < 0f) n = -n;
                    hit.Dist = Vector3.Dot(at - hit.Point, n);
                }
                else
                {
                    if (!_skin.Nearest(at, _reach + _rim, Mathf.Min(_deep + into, _most), out hit, _em, true)) continue;
                    n = hit.Normal; way = at - hit.Point;
                    if (Beside(at, ref hit) && hit.Dist > _reach + _rim) continue;
                    // round an edge it is pushed away from the edge
                    if (hit.Plane < 0 && way.sqrMagnitude > 1e-6f) n = way * ((hit.Dist < 0f ? -1f : 1f) / way.magnitude);
                }
                hit.Dist -= _rim;
                Vector2 flat = new Vector2(Vector3.Dot(n, fill.X), Vector3.Dot(n, fill.Y));
                float m = flat.magnitude;
                // what touches it pushes it in: a surface that faces the other way is the back of a sheet, a sleeve's lining
                if (!was && hit.Plane < 0 && Vector2.Dot(flat, Nrm[i]) < -0.35f * m && !(hit.Dist > -_rim && Pinched(i, flat / Mathf.Max(m, 1e-4f), 0.15f * len)))
                {
                    flat = -flat; hit.Dist = -hit.Dist - 2f * _rim;
                    if (hit.Dist > _reach || hit.Dist < 0f) continue;
                }
                // pressed in past the middle of something, it goes back out the way it came in, not through it
                if (was && hit.Dist < 0f && Vector2.Dot(flat, old) < 0.2f * m) { flat = old; m = 0.5f; }
                // it lies in front of or behind that, not beside it
                // (unless it was kept off by it: a round thing's side turns away where the flat piece only grazes it)
                else if (m < 0.3f)
                {
                    if (!was || hit.Plane >= 0 || hit.Dist > _gap) continue;
                    flat = old; m = 1f;
                }
                else
                {
                    flat /= m;
                    // something fast is far in at once: the skin before it goes along, it does not slip off round it
                    if (was && hit.Dist < 0f)
                    {
                        float c = Vector2.Dot(flat, old);
                        flat = Vector2.Lerp(old, flat, 1f / (1f + -hit.Dist * 250f)).normalized;
                        m *= Mathf.Clamp(c, 0.4f, 1f);
                    }
                }
                if (hit.Dist < -_rim) _ins[i] = -hit.Dist - _rim;
                Held[i] = true;
                Off[i] = flat;
                On[i] = P[i] + flat * Mathf.Clamp((_gap - hit.Dist) / (m * size), -0.5f * len, 0.5f * len);
                // it is held far from its place by something that is not in the balloon any more: let go
                // (what it lies on carries it wherever it spreads to)
                if (!(Lies > 0.05f && Vector2.Dot(flat, _dn) < -0.3f) && Vector2.Dot(On[i] - Whole[i], flat) > 0.12f * len && !Within(Whole, On[i] - flat * (0.05f * len))) { Held[i] = false; _ins[i] = 0f; _loose[i] = true; }
            }
        }

        /// <summary>It is so thin here that the wall on its other side is kept off by the same thing: this one must not go past it either.</summary>
        private bool Pinched(int i, Vector2 way, float near)
        {
            for (int k = 4; k < N - 4; k++)
                if (_heldWas[k] && Mathf.Abs(k - i) > 1 && Vector2.Dot(_offWas[k], way) > 0.6f && (P[k] - P[i]).sqrMagnitude < near * near && Vector2.Dot(P[i] - P[k], way) > -near * 0.3f) return true;
            return false;
        }
        private readonly bool[] _heldWas = new bool[N];
        private readonly Vector2[] _offWas = new Vector2[N];

        /// <summary>Next to the hem of a cloth or a sharp edge, the nearest triangle may say inside: it is only if it is behind it.</summary>
        internal static bool Beside(Vector3 at, ref GooHit hit)
        {
            if (hit.Plane >= 0 || hit.Dist >= 0f) return false;
            Vector3 way = at - hit.Point; float d = way.magnitude;
            if (d < 1e-4f || Vector3.Dot(way, hit.Normal) < -0.5f * d) return false;
            hit.Dist = d;
            return true;
        }

        private static bool Within(Vector2[] p, Vector2 q)
        {
            bool any = false;
            for (int i = 0, j = N - 1; i < N; j = i++)
                if (p[i].y > q.y != p[j].y > q.y && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) any = !any;
            return any;
        }

        /// <summary>For the tests: time of the looks for what touches it.</summary>
        public long FeelTicks;

        private void Lean(float one)
        {
            // over an edge the way out turns bit by bit, or a single point would hang down its side
            for (int pass = 0; pass < 3; pass++)
            {
                Vector2 before = Held[3] ? Off[3] : Vector2.zero;
                for (int i = 4; i < N - 4; i++)
                {
                    Vector2 own = Off[i];
                    if (Held[i])
                    {
                        Vector2 o = 2f * own + before + (Held[i + 1] ? Off[i + 1] : Vector2.zero);
                        if (o.sqrMagnitude > 0.01f) Off[i] = o.normalized;
                    }
                    before = Held[i] ? own : Vector2.zero;
                }
            }
            for (int i = 1; i < N - 1; i++)
            {
                if (!Held[i]) continue;
                float into = Vector2.Dot(On[i] - Whole[i], Off[i]) * one;
                if (into <= 0f) continue;
                into = Mathf.Min(into, 0.6f);
                float ds = 0.5f * (Whole[i + 1] - Whole[i - 1]).magnitude * one, arm = Vector2.Dot(Off[i], new Vector2(Whole[i].y, -Whole[i].x)) * one;
                Turns += into * arm * ds; Less += arm * arm * ds;
                Backs += into * ds * Vector2.Dot(Off[i], Whole[i].normalized);
            }
        }

        /// <summary>Goo that rests in it has to be woken.</summary>
        public bool Stirs()
        {
            if (Moving && Dented) return true;
            if (!Touching) return false;
            float e = 0.002f * _of.Length;
            for (int i = 1; i < N - 1; i++) if (Held[i] && Vector2.Dot(On[i] - P[i], Off[i]) > e) return true;
            return false;
        }

        public void WriteDents(System.IO.BinaryWriter w)
        {
            w.Write(Dented);
            if (!Dented) return;
            w.Write(Puff); w.Write(Lies);
            for (int i = 0; i < N; i++) { w.Write(Dent[i].x); w.Write(Dent[i].y); w.Write(DentV[i].x); w.Write(DentV[i].y); }
        }

        public void ReadDents(System.IO.BinaryReader r)
        {
            Dented = r.ReadBoolean();
            if (!Dented) return;
            Puff = r.ReadSingle(); Lies = r.ReadSingle();
            for (int i = 0; i < N; i++) { Dent[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); DentV[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); }
        }
    }
}
