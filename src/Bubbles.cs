// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>0.14.0: one bubble. Not a blob of goo: it only moves, pushes others and pops.</summary>
    internal struct Bubble
    {
        public Vector3 P, V;
        public Vector3 Rel;           // clinging: where it is in its source's frame
        public Vector3 N;             // sitting: out of the surface
        public Anchor At;
        public int Surf;              // sitting: the mesh it sits on, -1 = a plane
        public float R, Now;          // full size, and as big as it is now
        public float Age, Life, Pop;  // Pop: seconds since it burst, below 0 = it has not
        public float Seed;
        public short Em;
        public byte St;               // 0 flies, 1 clings to its source, 2 sits on a surface
    }

    /// <summary>
    /// 0.14.0: the bubbles of BUBBLES. They grow out of a source and either cling to it, pushing one another out into a
    /// cluster, or fly off, sit down on what they meet and go along with it. Each pops when its time is up. Like rain
    /// they have their own list and random numbers, so goo is not changed by them.
    /// </summary>
    internal sealed class BubbleSet
    {
        /// <summary>Most bubbles of one source.</summary>
        public const int Most = 400;
        /// <summary>Seconds a burst bubble is still drawn.</summary>
        public const float PopTime = 0.13f;

        public Bubble[] B = new Bubble[64];
        public int Count;
        public uint Rand = 0x3C6EF372;

        /// <summary>For the tests.</summary>
        public int Made, Popped, Sat;
        public float MsStep;
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();

        public bool Any => Count > 0;

        public float Rnd()
        {
            unchecked
            {
                Rand ^= Rand << 13; Rand ^= Rand >> 17; Rand ^= Rand << 5;
                if (Rand == 0) Rand = 0x9E3779B9;
                return (Rand & 0xFFFFFF) / 16777216f;
            }
        }

        public void Seed(float t)
        {
            unchecked { Rand = (uint)(Mathf.RoundToInt(t * 60f) * 3266489917u) ^ 0x165667b1u; }
            if (Rand == 0) Rand = 1;
        }

        // ------------------------------------------------------------------ making

        /// <summary>One more bubble of `e`, at the source as it is at `from`..`to` of this step.</summary>
        public void Add(Emitter e, Vector3 src)
        {
            // too many: the oldest of this source pops now
            int own = 0, oldest = -1;
            for (int i = 0; i < Count; i++)
            {
                if (B[i].Em != e.Index || B[i].Pop >= 0f) continue;
                own++;
                if (oldest < 0 || B[i].Age > B[oldest].Age) oldest = i;
            }
            if (own >= Most) Burst(oldest);
            if (Count >= B.Length) System.Array.Resize(ref B, Count * 2);

            Vector3 right, fwd;
            e.Src.Frame(out right, out fwd);
            bool stick = e[Pm.BbStick] > 0.5f;
            float r = Mathf.Max(0.0002f, e[Pm.BbSize] * Sized(e[Pm.BbVary], Rnd()));
            float a = Rnd() * 6.2831853f, d = e[Pm.BbArea] * Mathf.Sqrt(Rnd());
            var b = new Bubble { Surf = -1, R = r, Pop = -1f, Seed = Rnd(), Em = (short)e.Index, St = (byte)(stick ? 1 : 0) };
            b.Life = Mathf.Max(0.05f, e[Pm.BbLife] * (1f + e[Pm.BbLifeVary] * (2f * Rnd() - 1f)));
            b.P = src + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * d + e.Src.Dir * (0.2f * r);
            if (stick) b.Rel = Quaternion.Inverse(Turn(e)) * (b.P - src);
            else
            {
                float c1 = Mathf.Cos(Mathf.Clamp(e[Pm.BbSpread], 0f, 180f) * Mathf.Deg2Rad), c = Mathf.Lerp(1f, c1, Rnd()), s = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                float w = Rnd() * 6.2831853f;
                b.V = (e.Src.Dir * c + (right * Mathf.Cos(w) + fwd * Mathf.Sin(w)) * s) * (e[Pm.BbSpeed] * (0.6f + 0.6f * Rnd())) + e.Src.Vel * 0.5f;
            }
            B[Count++] = b;
            Made++;
        }

        /// <summary>0.15.0: how many times Bubble size a bubble is: many small ones, a few big ones. At 1 from 0.25 to 3 times.</summary>
        internal static float Sized(float vary, float u) => Mathf.Exp(vary * (Mathf.Log(0.25f) + Mathf.Log(12f) * Mathf.Pow(u, 1.6f)));

        private static Quaternion Turn(Emitter e)
        {
            Vector3 right, fwd;
            e.Src.Frame(out right, out fwd);
            return Quaternion.LookRotation(e.Src.Dir, fwd);
        }

        private void Burst(int i)
        {
            if (B[i].Pop >= 0f) return;
            B[i].Pop = 0f;
            Popped++;
        }

        // ------------------------------------------------------------------ clearing

        public void Clear() { Count = 0; }

        public void ClearEmitter(int em)
        {
            int k = 0;
            for (int i = 0; i < Count; i++) if (B[i].Em != em) B[k++] = B[i];
            Count = k;
        }

        /// <summary>A source was removed: those after it move down one.</summary>
        public void EmitterGone(int at)
        {
            ClearEmitter(at);
            for (int i = 0; i < Count; i++) if (B[i].Em > at) B[i].Em--;
        }

        /// <summary>Where the bubbles are, and the meshes they sit on (those are kept posed).</summary>
        public void Extent(SkinSet skin, float ahead, ref Vector3 min, ref Vector3 max, ref bool any)
        {
            for (int i = 0; i < Count; i++)
            {
                float r = 0.02f + 2f * B[i].R + B[i].V.magnitude * ahead;
                Vector3 e = new Vector3(r, r, r);
                min = Vector3.Min(min, B[i].P - e);
                max = Vector3.Max(max, B[i].P + e);
                any = true;
                if (B[i].St == 2 && B[i].Surf >= 0 && B[i].Surf < skin.Meshes.Count) skin.Meshes[B[i].Surf].Users++;
            }
        }

        /// <summary>A mesh was swapped for another (BubbleBody): what sat on it sits on the new one, or flies.</summary>
        public void Reanchor(SkinSet skin, int surf, float reach)
        {
            for (int i = 0; i < Count; i++)
            {
                if (B[i].St != 2 || B[i].Surf != surf) continue;
                GooHit hit;
                if (skin.Carry(surf, ref B[i].At)) continue;
                if (skin.ClosestOn(surf, B[i].P - B[i].N * Lift(ref B[i]), reach, B[i].N, out hit)) { B[i].At = hit.At; B[i].N = hit.Normal; }
                else Loose(ref B[i]);
            }
        }

        private static void Loose(ref Bubble b) { b.St = 0; b.Surf = -1; b.V = Vector3.zero; }

        /// <summary>How high the middle of a sitting bubble is: it is flattened a little where it sits.</summary>
        private static float Lift(ref Bubble b) => 0.78f * b.Now;

        // ------------------------------------------------------------------ a step

        private GooSystem _sys;
        private float _h;
        private System.Action<int, int> _touch;
        private Vector3[] _was = new Vector3[64];
        private bool[] _land = new bool[64];
        private GooHit[] _hit = new GooHit[64];
        private Quaternion[] _rot = new Quaternion[8];
        private Vector3[] _src = new Vector3[8];
        private bool[] _has = new bool[8];

        /// <summary>One step of all bubbles. `at`: how much of the frame has passed at its end, 0..1 (for where the sources are).</summary>
        public void Step(GooSystem sys, float h, float at)
        {
            _sw.Reset(); _sw.Start();
            var es = sys.Emitters;
            int k = 0;
            for (int i = 0; i < Count; i++)
            {
                B[i].Age += h;
                if (B[i].Pop >= 0f) { B[i].Pop += h; if (B[i].Pop >= PopTime) continue; }
                else if (B[i].Age >= B[i].Life) Burst(i);
                if (k != i) B[k] = B[i];
                k++;
            }
            Count = k;
            if (Count == 0) { MsStep = (float)_sw.Elapsed.TotalMilliseconds; return; }
            _sys = sys; _h = h;
            if (_was.Length < Count) { int n = B.Length; _was = new Vector3[n]; _land = new bool[n]; _hit = new GooHit[n]; }
            if (_rot.Length < es.Count) { int n = es.Count * 2; _rot = new Quaternion[n]; _src = new Vector3[n]; _has = new bool[n]; }
            for (int e = 0; e < es.Count; e++)
            {
                _has[e] = es[e].Src.Ok;
                if (!_has[e]) continue;
                _rot[e] = Turn(es[e]);
                _src[e] = Vector3.Lerp(es[e].Src.Was, es[e].Src.Pos, at);
            }
            Follow(sys);
            for (int i = 0; i < Count; i++)
            {
                ref Bubble b = ref B[i];
                var p = es[b.Em].P;
                // it swells quickly at first, then more and more slowly
                float g = Mathf.Clamp01(b.Age / Mathf.Max(0.02f, Mathf.Min(0.3f, 0.35f * b.Life)));
                b.Now = b.R * (0.15f + 0.85f * (1f - (1f - g) * (1f - g)));
                _was[i] = b.P;
                if (b.St == 1)
                {
                    if (!_has[b.Em]) { Burst(i); continue; }
                    Vector3 src = _src[b.Em], dir = es[b.Em].Src.Dir;
                    b.P = src + _rot[b.Em] * b.Rel;
                    _was[i] = b.P;
                    if (b.Pop >= 0f) continue;
                    // drawn back to the area round the source, and never behind it
                    Vector3 off = b.P - src;
                    float up = Vector3.Dot(off, dir);
                    Vector3 flat = off - dir * up;
                    float m = flat.magnitude, area = p[(int)Pm.BbArea];
                    Vector3 home = m > area && m > 1e-6f ? flat * (area / m) : flat;
                    b.P += (home + dir * (0.6f * b.Now) - off) * Mathf.Min(1f, 4f * h);
                }
                else if (b.St == 0 && b.Pop < 0f)
                {
                    b.V *= Mathf.Exp(-2.2f * h);
                    b.V.y -= p[(int)Pm.BbGravity] * h;
                    float sp = b.V.sqrMagnitude;
                    if (sp > 36f) b.V *= 6f / Mathf.Sqrt(sp);
                    b.P += b.V * h;
                }
            }
            Push(es);
            // what they touch: only reads the surfaces, so on worker threads
            ParallelFor.Run(Count, _touch ?? (_touch = Touch), 16);
            for (int i = 0; i < Count; i++)
            {
                ref Bubble b = ref B[i];
                if (b.St == 2)
                {
                    if (b.Pop < 0f && _land[i]) { b.Surf = _hit[i].Surf; b.At = _hit[i].At; b.N = _hit[i].Normal; b.P = _hit[i].Point + b.N * Lift(ref b); }
                    else if (b.Pop < 0f) Loose(ref b);
                    continue;
                }
                if (_land[i])
                {
                    if (b.St == 1) b.P = _hit[i].Point + _hit[i].Normal * Lift(ref b);
                    else
                    {
                        b.St = 2; b.Surf = _hit[i].Surf; b.At = _hit[i].At; b.N = _hit[i].Normal;
                        b.P = _hit[i].Point + b.N * Lift(ref b);
                        b.V = Vector3.zero;
                        Sat++;
                    }
                }
                if (b.St == 1 && _has[b.Em]) b.Rel = Quaternion.Inverse(_rot[b.Em]) * (b.P - _src[b.Em]);
            }
            _sys = null;
            MsStep = (float)_sw.Elapsed.TotalMilliseconds;
        }

        private void Touch(int from, int to)
        {
            var skin = _sys.Strands.Skin;
            for (int i = from; i < to; i++)
            {
                _land[i] = false;
                ref Bubble b = ref B[i];
                if (b.Pop >= 0f) continue;
                float lift = Lift(ref b);
                if (b.St == 2)
                {
                    // pushed aside: it stays on the surface
                    if ((b.P - _was[i]).sqrMagnitude < 1e-12f) { _land[i] = true; _hit[i] = new GooHit { Surf = b.Surf, At = b.At, Normal = b.N, Point = b.P - b.N * lift }; continue; }
                    Vector3 foot = b.P - b.N * lift;
                    if (b.Surf >= 0) _land[i] = skin.ClosestOn(b.Surf, foot, 0.03f + lift, b.N, out _hit[i]);
                    else _land[i] = skin.Nearest(foot, 0.03f + lift, 0.03f, out _hit[i], b.Em, true);
                    continue;
                }
                if (_sys.Emitters[b.Em][Pm.BbTouch] <= 0.5f) continue;
                if (b.St == 1)
                {
                    // a clinging one is only kept out of the body
                    _land[i] = skin.Nearest(b.P, lift, 0.025f, out _hit[i], b.Em, true) && _hit[i].Dist < lift;
                    continue;
                }
                float at;
                if (!skin.Sweep(_was[i], b.P, lift, b.Em, out _hit[i], out at)) continue;
                // one that is leaving the surface (it came out of it) goes on
                _land[i] = Vector3.Dot(b.V, _hit[i].Normal) <= 0f;
            }
        }

        // ------------------------------------------------------------------ pushing

        private readonly Dictionary<long, int> _cell = new Dictionary<long, int>();
        private int[] _next = new int[64];
        private float[] _push = new float[64];

        private static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        /// <summary>Bubbles that overlap move apart, the smaller one more; a few rounds, always in the same order.</summary>
        private void Push(List<Emitter> es)
        {
            if (Count < 2) return;
            float big = 0f;
            for (int i = 0; i < Count; i++) if (B[i].Pop < 0f) big = Mathf.Max(big, B[i].Now);
            if (big <= 0f) return;
            float cell = 2f * big + 0.0005f;
            if (_next.Length < Count) _next = new int[B.Length];
            if (_push.Length < Count) _push = new float[B.Length];
            for (int i = 0; i < Count; i++) _push[i] = es[B[i].Em][Pm.BbPush];
            for (int round = 0; round < 4; round++)
            {
                _cell.Clear();
                for (int i = 0; i < Count; i++)
                {
                    if (B[i].Pop >= 0f) continue;
                    long key = Key(Mathf.FloorToInt(B[i].P.x / cell), Mathf.FloorToInt(B[i].P.y / cell), Mathf.FloorToInt(B[i].P.z / cell));
                    int head;
                    _next[i] = _cell.TryGetValue(key, out head) ? head : -1;
                    _cell[key] = i;
                }
                for (int i = 0; i < Count; i++)
                {
                    if (B[i].Pop >= 0f) continue;
                    float mine = _push[i];
                    if (mine <= 0f) continue;
                    int cx = Mathf.FloorToInt(B[i].P.x / cell), cy = Mathf.FloorToInt(B[i].P.y / cell), cz = Mathf.FloorToInt(B[i].P.z / cell);
                    for (int x = cx - 1; x <= cx + 1; x++)
                        for (int y = cy - 1; y <= cy + 1; y++)
                            for (int z = cz - 1; z <= cz + 1; z++)
                            {
                                int j;
                                if (!_cell.TryGetValue(Key(x, y, z), out j)) continue;
                                for (; j >= 0; j = _next[j])
                                {
                                    if (j <= i) continue;
                                    ref Bubble bi = ref B[i]; ref Bubble bj = ref B[j];
                                    float dx = bj.P.x - bi.P.x, dy = bj.P.y - bi.P.y, dz = bj.P.z - bi.P.z;
                                    // foam: neighbours press into each other a little
                                    float want = 0.94f * (bi.Now + bj.Now), len = dx * dx + dy * dy + dz * dz;
                                    if (len >= want * want) continue;
                                    float push = Mathf.Min(mine, _push[j]);
                                    if (push <= 0f) continue;
                                    Vector3 d = new Vector3(dx, dy, dz);
                                    len = Mathf.Sqrt(len);
                                    // right on top of each other: apart along a direction of their own
                                    if (len < 1e-6f) d = new Vector3(Mathf.Cos(B[i].Seed * 40f), Mathf.Sin(B[i].Seed * 40f), Mathf.Cos(B[j].Seed * 40f)).normalized; else d /= len;
                                    float ma = B[i].Now * B[i].Now * B[i].Now, mb = B[j].Now * B[j].Now * B[j].Now, over = 0.7f * push * (want - len);
                                    Vector3 pa = d * (over * mb / (ma + mb)), pb = d * (over * ma / (ma + mb));
                                    B[i].P -= pa; B[j].P += pb;
                                    // flying ones keep some of the push
                                    if (B[i].St == 0) B[i].V -= pa * (0.2f / _h);
                                    if (B[j].St == 0) B[j].V += pb * (0.2f / _h);
                                }
                            }
                }
            }
        }

        // ------------------------------------------------------------------ where they are drawn

        /// <summary>Sitting bubbles go where the surface under them is now.</summary>
        public void Follow(GooSystem sys)
        {
            var ms = sys.Strands.Skin.Meshes;
            for (int i = 0; i < Count; i++)
            {
                ref Bubble b = ref B[i];
                if (b.St != 2 || b.Surf < 0) continue;
                // its mesh is gone or was taken off (clothes)
                if (b.Surf >= ms.Count || !ms[b.Surf].Alive || (!ms[b.Surf].Shown && !ms[b.Surf].OwnerHidden)) { Loose(ref b); continue; }
                Vector3 p, n;
                if (!ms[b.Surf].Where(ref b.At, out p, out n)) continue;
                b.N = n;
                b.P = p + n * Lift(ref b);
            }
        }

        /// <summary>Clinging bubbles go where their source is at the very end of the frame.</summary>
        public void FollowSources(GooSystem sys)
        {
            var es = sys.Emitters;
            for (int i = 0; i < Count; i++)
            {
                if (B[i].St != 1 || B[i].Em < 0 || B[i].Em >= es.Count || !es[B[i].Em].Src.Ok) continue;
                B[i].P = es[B[i].Em].Src.Pos + Turn(es[B[i].Em]) * B[i].Rel;
            }
        }
    }
}
