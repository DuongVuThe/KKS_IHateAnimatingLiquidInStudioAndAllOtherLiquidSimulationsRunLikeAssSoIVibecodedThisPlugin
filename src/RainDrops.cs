// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>0.11.0: a falling rain drop. Not a blob: it only moves and looks for what it hits.</summary>
    internal struct Drop
    {
        public Vector3 P, V, O;       // where it is, how fast, where it was at the start of the step
        public float R, Age, Life;
        public short Em;
    }

    /// <summary>A splash picture standing on where a drop hit, playing once.</summary>
    internal struct Splash
    {
        public Vector3 P, N;          // on a plane, puddle or goo: where it stands; on a mesh, from its anchor
        public Anchor At;
        public int Surf;              // mesh it stands on, -1 = none (follows nothing)
        public float Age, Life, Size;
        public byte Kind;             // 0 into liquid, 1 and 2 the two sprays off something hard
        public short Em;
    }

    /// <summary>The wet blot a drop leaves on something hard, fading.</summary>
    internal struct Patch
    {
        public Vector3 P, N;
        public Anchor At;
        public int Surf;
        public float Age, Life, Size, Turn;
        public byte Look;             // which of the two blots
        public bool Bare;             // on bare skin: it shines more than it darkens
        public short Em;
    }

    /// <summary>
    /// 0.11.0: rain and shower drops as plain particles. Each step a drop moves, then its way is looked along for the
    /// first thing it meets: the water of a puddle, goo, or a surface. Into liquid it vanishes with a crown splash; off
    /// something hard it throws up a spray and leaves a wet patch (and, with Stays on surfaces, a goo drop that runs).
    /// What happens is worked out on worker threads, then done in order on the main thread, so a run is the same each time.
    /// </summary>
    internal sealed class RainSet
    {
        public const int MostDrops = 20000, MostSplashes = 6000, MostPatches = 6000;

        public Drop[] D = new Drop[256];
        public int DCount;
        public Splash[] S = new Splash[256];
        public int SCount;
        public Patch[] W = new Patch[256];
        public int WCount;

        public uint Rand = 0x2545F491;

        /// <summary>For the tests: drops started, and what they hit.</summary>
        public int Started, HitHard, HitPuddle, HitGoo, Stayed, Lost;

        /// <summary>0.12.0: a size this much smaller or bigger at random (0.2: 0.8 .. 1.2, as 0.11.0 had for splashes).</summary>
        private float Spread(float v) { v = Mathf.Clamp01(v); return (1f - v) + 2f * v * Rnd(); }
        public float MsStep;
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();

        public bool Any => DCount > 0 || SCount > 0 || WCount > 0;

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
            unchecked { Rand = (uint)(Mathf.RoundToInt(t * 60f) * 2246822519u) ^ 0x27d4eb2fu; }
            if (Rand == 0) Rand = 1;
        }

        public int Add(Vector3 p, Vector3 v, float r, int em, float life)
        {
            if (DCount >= MostDrops) return -1;
            if (DCount >= D.Length) System.Array.Resize(ref D, Mathf.Min(MostDrops, D.Length * 2));
            D[DCount] = new Drop { P = p, O = p, V = v, R = r, Life = life, Em = (short)em };
            Started++;
            return DCount++;
        }

        /// <summary>0.18.0: drops of one source in the air.</summary>
        public int Count(int em)
        {
            int n = 0;
            for (int i = 0; i < DCount; i++) if (D[i].Em == em) n++;
            return n;
        }

        /// <summary>0.18.0: a splash picture where a body or goo hit a puddle's water.</summary>
        public void Crown(Vector3 p, Vector3 n, float size, Emitter e, int em) { AddSplash(p, n, -1, new Anchor(), 0, size, e, em); }

        // ------------------------------------------------------------------ clearing

        public void Clear() { DCount = SCount = WCount = 0; }

        /// <summary>The rain of one source goes: its drops, splashes and patches.</summary>
        public void ClearEmitter(int em)
        {
            int k = 0;
            for (int i = 0; i < DCount; i++) if (D[i].Em != em) D[k++] = D[i];
            DCount = k; k = 0;
            for (int i = 0; i < SCount; i++) if (S[i].Em != em) S[k++] = S[i];
            SCount = k; k = 0;
            for (int i = 0; i < WCount; i++) if (W[i].Em != em) W[k++] = W[i];
            WCount = k;
        }

        /// <summary>A source was removed: those after it move down one.</summary>
        public void EmitterGone(int at)
        {
            ClearEmitter(at);
            for (int i = 0; i < DCount; i++) if (D[i].Em > at) D[i].Em--;
            for (int i = 0; i < SCount; i++) if (S[i].Em > at) S[i].Em--;
            for (int i = 0; i < WCount; i++) if (W[i].Em > at) W[i].Em--;
        }

        /// <summary>Where the rain is, and the meshes splashes and patches lie on (they are kept posed).</summary>
        public void Extent(SkinSet skin, float ahead, ref Vector3 min, ref Vector3 max, ref bool any)
        {
            for (int i = 0; i < DCount; i++)
            {
                float r = 0.03f + D[i].V.magnitude * ahead;
                Vector3 e = new Vector3(r, r, r);
                min = Vector3.Min(min, D[i].P - e);
                max = Vector3.Max(max, D[i].P + e);
                any = true;
            }
            for (int i = 0; i < SCount; i++) if (S[i].Surf >= 0 && S[i].Surf < skin.Meshes.Count) skin.Meshes[S[i].Surf].Users++;
            for (int i = 0; i < WCount; i++) if (W[i].Surf >= 0 && W[i].Surf < skin.Meshes.Count) skin.Meshes[W[i].Surf].Users++;
        }

        // ------------------------------------------------------------------ a step

        private struct Pud { public Puddle P; public Vector3 C, Up, Right, Fwd; public float Hx, Hz; public bool Round, Sea; public float Most; }

        private Pud[] _pud = new Pud[4];
        private int _npud;
        private byte[] _hk = new byte[256];           // 0 nothing, 1 hard, 2 puddle, 3 goo
        private float[] _ht = new float[256];
        private GooHit[] _hh = new GooHit[256];
        private int[] _hp = new int[256];             // puddle, or goo sphere
        private GooSystem _sys;
        private float _h;
        private System.Action<int, int> _move;

        /// <summary>One step of all drops. `live`: goo may be made (not while a recording is shown).</summary>
        public void Step(GooSystem sys, float h, bool live)
        {
            _sw.Reset(); _sw.Start();
            Age(h);
            if (DCount == 0) { MsStep = (float)_sw.Elapsed.TotalMilliseconds; return; }
            _sys = sys; _h = h;
            // the puddles, where they are now
            _npud = 0;
            foreach (var p in sys.Puddles.List)
            {
                if (!p.Place()) continue;
                if (_npud >= _pud.Length) System.Array.Resize(ref _pud, _npud * 2);
                _pud[_npud++] = new Pud { P = p, C = p.C, Up = p.Up, Right = p.Right, Fwd = p.Fwd, Hx = p.Hx, Hz = p.Hz, Round = p.Round, Sea = p.Sea, Most = p.Sea ? p.SeaMost : 0f };
            }
            GooGrid(sys);
            if (_hk.Length < DCount)
            {
                int n = D.Length;
                _hk = new byte[n]; _ht = new float[n]; _hh = new GooHit[n]; _hp = new int[n];
            }
            ParallelFor.Run(DCount, _move ?? (_move = Move), 64);
            Hits(sys, live);
            _sys = null;
            MsStep = (float)_sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>Splashes play and patches dry: those done go.</summary>
        private void Age(float h)
        {
            int k = 0;
            for (int i = 0; i < SCount; i++) { S[i].Age += h; if (S[i].Age < S[i].Life) S[k++] = S[i]; }
            SCount = k; k = 0;
            for (int i = 0; i < WCount; i++) { W[i].Age += h; if (W[i].Age < W[i].Life) W[k++] = W[i]; }
            WCount = k;
        }

        /// <summary>Drops from..to move and look along their way (worker threads: only their own entries are written).</summary>
        private void Move(int from, int to)
        {
            var sys = _sys;
            var es = sys.Emitters;
            var skin = sys.Strands.Skin;
            float h = _h;
            for (int i = from; i < to; i++)
            {
                ref Drop d = ref D[i];
                _hk[i] = 0;
                int em = d.Em;
                if (em < 0 || em >= es.Count) { d.Age = 1e9f; continue; }
                var p = es[em].P;
                d.O = d.P;
                // 0.18.0: water splashed out of a puddle falls as water does, whatever a goo setting left there says
                bool pud = es[em].IsPuddle;
                d.V *= Mathf.Exp(-(pud ? 0.4f : p[(int)Pm.AirDrag]) * h);
                d.V.y -= (pud ? 9.81f : p[(int)Pm.Gravity]) * h;
                float sp = d.V.sqrMagnitude;
                if (sp > 144f) d.V *= 12f / Mathf.Sqrt(sp);
                d.P += d.V * h;
                d.Age += h;
                float best = 2f;
                // the water of a puddle: where the way goes down through its plane
                if (pud || p[(int)Pm.FallIn] > 0.5f)
                    for (int k = 0; k < _npud; k++)
                    {
                        ref Pud u = ref _pud[k];
                        float ya = Vector3.Dot(d.O - u.C, u.Up), yb = Vector3.Dot(d.P - u.C, u.Up);
                        if (u.Sea)
                        {
                            // 0.25.0: the sea as it stands where the drop is now; it may have come up over it, too
                            if (yb > u.Most) continue;
                            Vector3 w = d.P - u.C;
                            float wx = Vector3.Dot(w, u.Right), wz = Vector3.Dot(w, u.Fwd);
                            if (!u.P.Inside(wx, wz) || !u.P.SeaWet(wx, wz)) continue;
                            float up = u.P.SeaHeight(wx, wz);
                            ya -= up; yb -= up;
                            if (yb > 0f || ya < -0.2f) continue;
                        }
                        else if (ya < -0.002f || yb > 0f) continue;
                        float t = ya <= 0f ? 0f : ya / (ya - yb);
                        if (t >= best) continue;
                        Vector3 q = d.O + (d.P - d.O) * t - u.C;
                        float x = Vector3.Dot(q, u.Right), z = Vector3.Dot(q, u.Fwd);
                        if (!u.P.Inside(x, z)) continue;     // 0.12.0: its own shape
                        best = t; _hk[i] = 2; _hp[i] = k;
                    }
                // goo
                int g; float tg;
                if (GooHit(d.O, d.P, d.R, best, out g, out tg)) { best = tg; _hk[i] = 3; _hp[i] = g; }
                // anything hard
                GooHit hit; float th;
                if (skin.Sweep(d.O, d.P, Mathf.Max(0.0012f, 0.55f * d.R), em, out hit, out th) && th < best)
                {
                    best = th; _hk[i] = 1; _hh[i] = hit;
                }
                _ht[i] = best;
            }
        }

        /// <summary>What the drops hit, in order: splashes, patches, ripples, goo; the drops that hit, or are done, go.</summary>
        private void Hits(GooSystem sys, bool live)
        {
            var es = sys.Emitters;
            var st = sys.Strands;
            int k = 0;
            for (int i = 0; i < DCount; i++)
            {
                Drop d = D[i];
                int kind = _hk[i];
                if (kind == 0)
                {
                    // nothing yet: it falls on, unless it has fallen long enough or far below everything
                    if (d.Age >= d.Life || d.P.y < sys.FloorY - 2f) { Lost++; continue; }
                    D[k++] = d;
                    continue;
                }
                var e = es[d.Em];
                float t = _ht[i];
                Vector3 at = d.O + (d.P - d.O) * t;
                float r0 = Mathf.Max(1e-5f, e[Pm.RainSize]);
                float pw = Mathf.Sqrt(Mathf.Max(0f, e[Pm.RainPower]));
                float size = 0.01f * e[Pm.SprSize] * Mathf.Sqrt(d.R / r0) * Mathf.Max(0.5f, pw) * Spread(e[Pm.SprVary]);
                if (kind == 2)
                {
                    var u = _pud[_hp[i]];
                    // what was splashed up falls back with a small ring; only the big drops show one
                    if (e.IsPuddle) size = d.R > 0.0016f ? 5f * d.R / Mathf.Max(0.05f, e[Pm.SprCrown]) : 0f;
                    AddSplash(at, u.Up, -1, new Anchor(), 0, e[Pm.SprCrown] * size, e, d.Em);
                    float x = Vector3.Dot(at - u.C, u.Right), z = Vector3.Dot(at - u.C, u.Fwd);
                    float speed = Mathf.Max(0.3f, Mathf.Abs(Vector3.Dot(d.V, u.Up)));
                    float vol = 4.18879f * d.R * d.R * d.R;
                    u.P.Stir(x, z, u.P.E[Pm.RippleStrength] * Mathf.Min(0.004f, vol * speed * 0.25f / (4f * d.R * d.R + 1e-7f)), Mathf.Max(0.006f, 3f * d.R));
                    if (!e.IsPuddle && u.P.Deep) u.P.Plop(sys, x, z, d.R, speed);
                    u.P.Caught++;
                    HitPuddle++;
                    continue;
                }
                if (kind == 3)
                {
                    Vector3 n = at - _gc[_hp[i]];
                    n = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.up;
                    // a crown stands up: from the side of goo, not straight out of it
                    n = (n + Vector3.up).normalized;
                    AddSplash(at, n, -1, new Anchor(), 0, e[Pm.SprCrown] * size, e, d.Em);
                    HitGoo++;
                    continue;
                }
                // something hard: the side the drop came from
                GooHit hit = _hh[i];
                if (Vector3.Dot(hit.Normal, d.V) > 0f)
                {
                    hit.Normal = -hit.Normal;
                    if (hit.Surf >= 0) st.Skin.Meshes[hit.Surf].Turn(ref hit.At);
                    else hit.At.N = hit.Normal;
                }
                AddSplash(hit.Point, hit.Normal, hit.Surf, hit.At, (byte)(Rnd() < 0.5f ? 1 : 2), size, e, d.Em);
                float ws = e[Pm.WetSize];
                if (ws > 0f && e[Pm.WetPatchLife] > 0f)
                    AddPatch(hit, 0.01f * ws * Mathf.Sqrt(d.R / r0) * Spread(e[Pm.WetVary]), e[Pm.WetPatchLife] * (0.8f + 0.4f * Rnd()), d.Em);
                HitHard++;
                if (live && Rnd() < e[Pm.RainStick] && st.HasRoom(d.Em))
                {
                    // it stays a while as goo: Life ends it, with the fade every blob has
                    int g = st.NewNode(hit.Point, d.V, 4.18879f * d.R * d.R * d.R, d.Em, Mathf.Min(e[Pm.Lifetime], 60f));
                    if (g >= 0)
                    {
                        st.N[g].Rain = 3;
                        st.N[g].R = d.R;
                        st.N[g].Webbed = true;
                        st.Stick(g, ref hit);
                        st.N[g].Life = st.N[g].Age + e[Pm.WetLife];
                        Stayed++;
                    }
                }
            }
            DCount = k;
        }

        private void AddSplash(Vector3 p, Vector3 n, int surf, Anchor at, byte kind, float size, Emitter e, int em)
        {
            if (size <= 0f || e[Pm.SprAlpha] <= 0f) return;
            if (SCount >= MostSplashes) return;
            if (SCount >= S.Length) System.Array.Resize(ref S, Mathf.Min(MostSplashes, S.Length * 2));
            S[SCount++] = new Splash { P = p, N = n, Surf = surf, At = at, Kind = kind, Size = size, Life = Mathf.Max(0.05f, e[Pm.SplashLife]) * (0.85f + 0.3f * Rnd()), Em = (short)em };
        }

        private void AddPatch(GooHit hit, float size, float life, int em)
        {
            if (WCount >= MostPatches)
            {
                // the oldest tenth goes
                int drop = MostPatches / 10;
                System.Array.Copy(W, drop, W, 0, WCount - drop);
                WCount -= drop;
            }
            if (WCount >= W.Length) System.Array.Resize(ref W, Mathf.Min(MostPatches, W.Length * 2));
            var ms = _sys.Strands.Skin.Meshes;
            bool bare = hit.Surf >= 0 && hit.Surf < ms.Count && ms[hit.Surf].Bare;
            W[WCount++] = new Patch { P = hit.Point, N = hit.Normal, Surf = hit.Surf, At = hit.At, Size = size, Life = life, Turn = Rnd() * 6.2831853f, Look = (byte)(Rnd() < 0.5f ? 0 : 1), Em = (short)em, Bare = bare };
        }

        // ------------------------------------------------------------------ goo, by place

        private const float Cell = 0.02f;
        private const int Buckets = 1 << 12;
        private readonly int[] _gHead = new int[Buckets];
        private int[] _gNext = new int[512], _gOf = new int[512];
        private Vector3[] _gc = new Vector3[256];
        private float[] _gr = new float[256];
        private int _gn, _ge;
        private bool _gAny;

        private static int Hash(int x, int y, int z)
        {
            unchecked { return ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & (Buckets - 1); }
        }

        /// <summary>Every blob and heap piece of goo as a ball, in cells of 2 cm (a big one in each cell it reaches).</summary>
        private void GooGrid(GooSystem sys)
        {
            _gn = _ge = 0;
            _gAny = false;
            var st = sys.Strands;
            var pl = sys.Pools;
            if (st.Alive == 0 && pl.Alive == 0) return;
            for (int b = 0; b < Buckets; b++) _gHead[b] = -1;
            for (int i = 0; i < st.NCount; i++)
            {
                ref Node n = ref st.N[i];
                if (n.St == Ns.Dead || n.Through || n.Streak || n.Rain == 1 || n.Rain == 2) continue;
                Ball(n.P, Mathf.Max(0.001f, n.R));
            }
            for (int i = 0; i < pl.Count; i++)
            {
                if (!pl.A[i].Alive) continue;
                float hgt = Mathf.Max(0f, pl.A[i].Height);
                Ball(pl.A[i].P + pl.A[i].N * (0.5f * hgt), Mathf.Max(Mathf.Max(0.002f, pl.A[i].R), 0.5f * hgt));
            }
        }

        private void Ball(Vector3 c, float r)
        {
            if (_gn >= _gc.Length) { System.Array.Resize(ref _gc, _gn * 2); System.Array.Resize(ref _gr, _gn * 2); }
            int id = _gn++;
            _gc[id] = c; _gr[id] = r;
            int x0 = Mathf.FloorToInt((c.x - r) / Cell), x1 = Mathf.FloorToInt((c.x + r) / Cell);
            int y0 = Mathf.FloorToInt((c.y - r) / Cell), y1 = Mathf.FloorToInt((c.y + r) / Cell);
            int z0 = Mathf.FloorToInt((c.z - r) / Cell), z1 = Mathf.FloorToInt((c.z + r) / Cell);
            // very big ones: their middle cells only
            if (x1 - x0 > 2) { int m = Mathf.FloorToInt(c.x / Cell); x0 = m - 1; x1 = m + 1; }
            if (y1 - y0 > 2) { int m = Mathf.FloorToInt(c.y / Cell); y0 = m - 1; y1 = m + 1; }
            if (z1 - z0 > 2) { int m = Mathf.FloorToInt(c.z / Cell); z0 = m - 1; z1 = m + 1; }
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    for (int z = z0; z <= z1; z++)
                    {
                        if (_ge >= _gNext.Length) { System.Array.Resize(ref _gNext, _ge * 2); System.Array.Resize(ref _gOf, _ge * 2); }
                        int h = Hash(x, y, z);
                        _gOf[_ge] = id;
                        _gNext[_ge] = _gHead[h];
                        _gHead[h] = _ge++;
                    }
            _gAny = true;
        }

        /// <summary>The first goo ball the way a..b of a drop of radius `r` touches before `best` (0..1).</summary>
        private bool GooHit(Vector3 a, Vector3 b, float r, float best, out int ball, out float at)
        {
            ball = -1; at = best;
            if (!_gAny) return false;
            Vector3 m = b - a;
            float len = m.magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (0.5f * Cell)));
            int lastH = -1;
            for (int s = 0; s <= steps; s++)
            {
                float f = (float)s / steps;
                if (f > at + 0.5f * Cell / Mathf.Max(1e-4f, len)) break;
                Vector3 p = a + m * f;
                int h = Hash(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
                if (h == lastH) continue;
                lastH = h;
                for (int e = _gHead[h]; e >= 0; e = _gNext[e])
                {
                    int id = _gOf[e];
                    float rr = _gr[id] + r;
                    // where the way first comes within rr of the ball's middle
                    Vector3 oc = a - _gc[id];
                    float A = Vector3.Dot(m, m), B = Vector3.Dot(oc, m), C = Vector3.Dot(oc, oc) - rr * rr;
                    float t;
                    if (C <= 0f) t = 0f;
                    else
                    {
                        if (B >= 0f || A < 1e-12f) continue;
                        float disc = B * B - A * C;
                        if (disc < 0f) continue;
                        t = (-B - Mathf.Sqrt(disc)) / A;
                    }
                    if (t < 0f || t > 1f || t >= at) continue;
                    at = t; ball = id;
                }
            }
            return ball >= 0;
        }
    }
}
