// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.24.0: a fill with depth: the shape is half a balloon or bottle, open to the front, and goo runs over its curved
    /// inside. Blobs still lie side by side in the plane; how many are in one place is how thick the goo lies there. Up to
    /// Layer the wall holds it, thicker it slides down, and no more goes in than up to the front.
    ///
    /// The jet flies in front of the wall, and spreads all round where it lands.
    /// </summary>
    internal sealed partial class FillSim
    {
        /// <summary>How deep it is, times a round one; 0: a flat slice (FillSim.cs). Stays as it was when goo came into the empty shape.</summary>
        public float Depth;
        /// <summary>How long goo has been moving in it, s.</summary>
        public float Clock;

        private const float Reach = 3.2f;            // how far blobs feel each other, in S
        private const int Nd = 64;

        // for the offline tests
        internal static float BC = 0.2f, BM = 14f, BB = 160f, BP = 2.5f, BG = 2.2f, BK = 0.05f, BN = 0.10f, BF = 1.2f, BL = 1.1f, BV = 34f, BJ = 9f, BY = 1f, BX = 0.10f, BS = 0.75f, BH = 3f, BQ = 0.5f, BD = 1.9f;

        private float[] _tn = new float[0], _far = new float[0], _ft = new float[0], _fw = new float[0];

        /// <summary>How light goo is on average further around each blob: bands of light and dark stay about that wide.</summary>
        private void Far()
        {
            float k = 1f / ((_swirls ? BG2 : BG) * S);
            Vector2 lo = Shape.Min;
            int w = (int)((Shape.Max.x - lo.x) * k) + 4, h = (int)((Shape.Max.y - lo.y) * k) + 4;
            if (_ft.Length < w * h) { _ft = new float[w * h]; _fw = new float[w * h]; }
            System.Array.Clear(_ft, 0, w * h); System.Array.Clear(_fw, 0, w * h);
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < Count; i++)
                {
                    if (A[i].Jet == 1) { _far[i] = 0.5f; continue; }
                    float fx = Mathf.Clamp((A[i].P.x - lo.x) * k + 1f, 0f, w - 1.01f), fy = Mathf.Clamp((A[i].P.y - lo.y) * k + 1f, 0f, h - 1.01f);
                    int x = (int)fx, y = (int)fy, c = y * w + x;
                    fx -= x; fy -= y;
                    float a = (1f - fx) * (1f - fy), b = fx * (1f - fy), d = (1f - fx) * fy, e = fx * fy;
                    if (pass == 0)
                    {
                        float t = A[i].Tone;
                        _ft[c] += a * t; _ft[c + 1] += b * t; _ft[c + w] += d * t; _ft[c + w + 1] += e * t;
                        _fw[c] += a; _fw[c + 1] += b; _fw[c + w] += d; _fw[c + w + 1] += e;
                    }
                    else _far[i] = (_ft[c] * a + _ft[c + 1] * b + _ft[c + w] * d + _ft[c + w + 1] * e) / Mathf.Max(1e-6f, _fw[c] * a + _fw[c + 1] * b + _fw[c + w] * d + _fw[c + w + 1] * e);
                }
        }

        private float _hold;                         // the layer the wall holds, as a part of a full shape
        private float _deepest = 1f, _room = 1f;

        // ------------------------------------------------------------------ the back wall

        /// <summary>How far back the wall is, for squares of the plane: depth, its slope, and how much goo has room there.</summary>
        private float[] _md = new float[0], _mx = new float[0], _my = new float[0], _mc = new float[0];
        private int _mw, _mh;
        private float _mk;
        private Vector2 _m0;
        private FillCfg _mof;
        private float _mswell = -1f;

        /// <summary>Works it out anew when the shape has changed.</summary>
        private void Map(ref FillCfg c)
        {
            if (_mdepth == Depth && _mswell == Shape.Grow && c.Length == _mof.Length && c.W0 == _mof.W0 && c.W1 == _mof.W1 && c.W2 == _mof.W2 && c.W3 == _mof.W3 && c.W4 == _mof.W4
                && c.Bend == _mof.Bend && c.Tip == _mof.Tip && c.Neck == _mof.Neck && c.Hang == _mof.Hang && c.Drawn == _mof.Drawn && c.Round == _mof.Round) return;
            Map(ref c, Shape.Min, Shape.Max);
        }

        private float _mdepth = -1f;
        private Vector2 _mlo, _mhi;

        private void Map(ref FillCfg c, Vector2 lo, Vector2 hi)
        {
            _mof = c; _mswell = Shape.Grow; _mdepth = Depth; _mlo = lo; _mhi = hi;
            float big = Mathf.Max(hi.x - lo.x, hi.y - lo.y), cell = big / 44f;
            _m0 = lo - new Vector2(1.5f * cell, 1.5f * cell);
            _mw = Mathf.CeilToInt((hi.x - lo.x) / cell) + 4; _mh = Mathf.CeilToInt((hi.y - lo.y) / cell) + 4;
            _mk = 1f / cell;
            int n = _mw * _mh;
            if (_md.Length < n) { _md = new float[n]; _mx = new float[n]; _my = new float[n]; _mc = new float[n]; }
            ParallelFor.Run(_mh, _row1 ?? (_row1 = Rows), 12);
            _deepest = 1e-5f;
            float sum = 0f; int inside = 0;
            for (int i = 0; i < n; i++) { if (_md[i] > _deepest) _deepest = _md[i]; if (_md[i] > 0f) { sum += _md[i]; inside++; } }
            // there is room up to the front; at the rim goo still has its layer
            float mean = inside > 0 ? sum / inside : 1f;
            for (int i = 0; i < n; i++) _mc[i] = 0.45f + 0.55f * _md[i] / mean;
            for (int y = 0; y < _mh; y++)
                for (int x = 0; x < _mw; x++)
                {
                    int k = y * _mw + x, l = x > 0 ? k - 1 : k, r = x < _mw - 1 ? k + 1 : k, u = y > 0 ? k - _mw : k, o = y < _mh - 1 ? k + _mw : k;
                    Vector2 g = new Vector2(_md[r] - _md[l], _md[o] - _md[u]) * (0.5f * _mk);
                    g = Vector2.ClampMagnitude(g, 2.2f);
                    _mx[k] = g.x; _my[k] = g.y;
                }
        }

        private System.Action<int, int> _row1;
        private void Rows(int from, int to)
        {
            for (int y = from; y < to; y++)
                for (int x = 0; x < _mw; x++) _md[y * _mw + x] = Depth * Shape.Back(_m0 + new Vector2(x, y) / _mk);
        }

        private void At(Vector2 p, out float d, out Vector2 g, out float room)
        {
            float fx = Mathf.Clamp((p.x - _m0.x) * _mk, 0f, _mw - 1.001f), fy = Mathf.Clamp((p.y - _m0.y) * _mk, 0f, _mh - 1.001f);
            int x = (int)fx, y = (int)fy, k = y * _mw + x;
            fx -= x; fy -= y;
            float a = (1f - fx) * (1f - fy), b = fx * (1f - fy), c = (1f - fx) * fy, e = fx * fy;
            d = _md[k] * a + _md[k + 1] * b + _md[k + _mw] * c + _md[k + _mw + 1] * e;
            g.x = _mx[k] * a + _mx[k + 1] * b + _mx[k + _mw] * c + _mx[k + _mw + 1] * e;
            g.y = _my[k] * a + _my[k + 1] * b + _my[k + _mw] * c + _my[k + _mw + 1] * e;
            room = _mc[k] * a + _mc[k + 1] * b + _mc[k + _mw] * c + _mc[k + _mw + 1] * e;
        }

        /// <summary>For drawing: how the back wall leans there, its slope.</summary>
        public Vector2 Lean(Vector2 p) { float d, r; Vector2 g; if (_mw == 0) return Vector2.zero; At(p, out d, out g, out r); return g; }

        // ------------------------------------------------------------------ pumping

        private float _s1, _s2, _s3;                 // where the arms are, different for each fill
        /// <summary>How fast the jet comes in this step, times Strength, and which surge it is.</summary>
        public float Fast = 1f, Head;
        public int Surge;
        private int _loose;                          // drops in the air

        private void PumpDeep(ref FillCfg c, int n, float area, float wide, float dt)
        {
            Map(ref c);
            Stirred(Mathf.Clamp01(0.25f + 0.65f * Fast));
            float speed = Mathf.Max(0.05f, c.Speed) * Fast, rag = c.Ragged, full = Mathf.Clamp(wide / S * (1f + 0.9f * Head * Mathf.Min(1f, rag)), 0.1f, 4f);
            wide = Mathf.Min(wide, Mathf.Max(S, 0.9f * c.W0));
            // each surge flies straight, to a place a little off the last one's
            float aimed = 0.26f * (Hash(Surge, 11) - 0.5f) * Mathf.Min(1.5f, 0.35f + c.Surges), nod = 0.2f * (Hash(Surge, 12) - 0.5f) * Mathf.Min(1f, 0.2f + c.Surges);
            // to the far end, or down on to the back wall half way
            float aim = Mathf.Clamp01(c.Aim), up = Mathf.Lerp(0.97f, 0.35f, aim) * c.Length, back = Mathf.Lerp(0.35f, 1f, aim) * _deepest;
            // through a narrow neck without touching it
            float z0 = 0.3f * Depth * Shape.Back(new Vector2(0f, 0.01f * c.Length)), steep = back / Mathf.Max(0.001f, up), free = 9f;
            bool upright = Mathf.Abs(c.Bend) + Mathf.Abs(c.Tip) < 60f;
            if (upright)
                for (int k = 1; k < 16; k++)
                {
                    float y = up * k / 16f, d, room; Vector2 s;
                    At(new Vector2(c.Tip != 0f ? Shape.Middle(y).x : 0.5f * y * y / c.Length * c.Bend * Mathf.Deg2Rad, y), out d, out s, out room);
                    free = Mathf.Min(free, Mathf.Max(0f, 0.85f * d - z0) / y);
                }
            steep = Mathf.Min(steep, free);
            float calm = Mathf.Clamp01(3f * Mathf.Min(c.W1, c.W2) / c.Length);
            // and to the sides
            float side = Mathf.Max(0f, Mathf.Min(0.5f * (c.W1 - wide) - S, 0.5f * (0.5f * (c.W2 - wide) - S)) / (0.25f * c.Length));
            if (_s1 == 0f) { _s1 = 6.28f * Rnd() + 0.01f; _s2 = 6.28f * Rnd(); _s3 = 6.28f * Rnd(); }
            for (int k = 0; k < n; k++)
            {
                if (Count >= Most) { Blocked = true; return; }
                if (Count >= A.Length) System.Array.Resize(ref A, A.Length * 2);
                float late = Mathf.Clamp01((_pump + k) * Each / Mathf.Max(1e-12f, area));
                _row = Mathf.Repeat(_row + 0.6180340f, 1f);
                float x = (_row - 0.5f) * Mathf.Max(0f, wide - 0.8f * S), t = Clock - late * dt;
                // no two parts of it fly the same: what is faster catches up with what is slower, and lumps form
                float sway = aimed + rag * BW * (Rnd() - 0.5f), pace = 1f + rag * BU * (Noise(BI * t + _s2) - 0.5f);
                bool drop = Rnd() < 0.05f * rag;
                if (drop) { sway += (Rnd() < 0.5f ? -1f : 1f) * (0.09f + 0.14f * Rnd()); pace *= 0.7f + 0.2f * Rnd(); }
                if (calm < 1f) sway = Mathf.Clamp(sway * calm, -side, side) / calm;
                float down = steep + nod * calm, z1 = z0;
                if (calm < 1f && upright)
                {
                    // a narrow shape: each part of the jet keeps clear of the wall that is behind it on its way
                    z1 = Mathf.Min(z0, 0.3f * Depth * Shape.Back(new Vector2(x, 0.01f * c.Length)));
                    float clear = 9f;
                    for (int q = 1; q < 16; q++)
                    {
                        float y = up * q / 16f, d, room; Vector2 s;
                        At(new Vector2(x + sway * calm * y + (c.Tip != 0f ? Shape.Middle(y).x : 0.5f * y * y / c.Length * c.Bend * Mathf.Deg2Rad), y), out d, out s, out room);
                        clear = Mathf.Min(clear, (0.8f * d - z1) / y);
                    }
                    down = Mathf.Min(down, clear);
                }
                Vector3 v = new Vector3(sway * calm * speed, speed, speed * down);
                v *= pace * speed / v.magnitude;
                // how far it is in already, and not through the wall
                Vector2 from = new Vector2(x, 0.3f * S), flat = new Vector2(v.x, v.y);
                float gone = late * dt, len = flat.magnitude * gone;
                if (len > 2f * S)
                {
                    int bits = Mathf.Min(60, Mathf.CeilToInt(len / (1.5f * S))), b = 1;
                    for (; b <= bits; b++)
                    {
                        float d, deep, room; Vector2 nr, near, s, p = from + flat * (gone * b / bits);
                        int at = Shape.Nearest(p, -1, out d, out nr, out near);
                        if (at != FillShape.N - 1 && d < 1.2f * S) break;
                        At(p, out deep, out s, out room);
                        if (p.y > 2f * S && z1 + v.z * gone * b / bits > deep) break;
                    }
                    gone *= Mathf.Min(bits, b - 1) / (float)bits;
                }
                float tone = Noise(26f * t + 17.3f * (int)(_row * 4f));
                A[Count++] = new Dot
                {
                    P = from + flat * gone, V = flat, VZ = v.z, Z = z1 + v.z * gone,
                    Jet = 1, Hint = -1, Seed = Rnd(), Fade = 1f, Tone = tone, Dir = new Vector2(v.x, v.y).normalized, Born = t, Crowd = full, Loose = (byte)(drop ? 1 : 0)
                };
                In++;
            }
        }

        internal static float Hash(int a, int b)
        {
            unchecked { uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
        }

        // ------------------------------------------------------------------ a step

        private System.Action<int, int> _fly2, _look2, _press2, _apart2, _put2, _slow2;
        private float[] _load = new float[0];
        private float _settle = 1f;
        // the pull was turned, or the shape was: goo that was held lets go for a while, runs over and settles anew
        private float _stir;
        private Vector2 _pull0;
        private bool _pulled;
        internal static float BT = 0.95f, BT2 = 1.6f, BT3 = 0.96f;
        private float _run, _lets;
        private int _wentOut;

        private void Deep(ref FillCfg c, float dt)
        {
            Map(ref c);
            const int subs = 3;
            float h = dt / subs;
            _hold = Mathf.Clamp(c.Layer, 0.05f, 1.5f);
            Vector2 pull = c.Down * c.Gravity;
            if (_pulled) _stir = Mathf.Min(1f, _stir * Mathf.Exp(-dt / BT2) + 1.5f * (pull - _pull0).magnitude / (pull.magnitude + _pull0.magnitude + 0.05f));
            if (_stir < 0.01f) _stir = 0f;
            _pull0 = pull; _pulled = true;
            // with an open opening below it runs out, down to a thin coat
            _run = BT3 * Mathf.Clamp01(4f * c.Open) * Mathf.Clamp01(-3f * pull.y / (pull.magnitude + 0.02f));
            if (_wentOut != Gone) { _wentOut = Gone; _quiet = 0; }
            _lets = Mathf.Max(BT * _stir, _run);
            // nothing pumped in and nothing changed for a while: what still creeps comes to rest
            _settle = Shape.Fast < 0.002f && c.Push.sqrMagnitude < 0.0025f ? 1f + 7f * Mathf.Clamp01((Mathf.Min(_quiet / 60f, _since) - 2.5f) / 3f) + 80f * Mathf.Clamp01((Mathf.Min(_quiet / 60f, _since) - 5.5f) / 3f) : 1f;
            if (_load.Length < A.Length)
            {
                int n = A.Length;
                _rho = new float[n]; _near = new float[n]; _move = new Vector2[n]; _sorted = new Dot[n]; _cell = new int[n]; _nb = new int[n * Nd]; _nbn = new int[n];
                _px = new float[n]; _py = new float[n]; _wx = new float[n]; _wy = new float[n]; _nq = new float[n * Nd]; _nx = new float[n * Nd]; _ny = new float[n * Nd]; _load = new float[n]; _tn = new float[n]; _far = new float[n];
            }
            if (Shape.Dented && Shape.Moving) Stirred(Mathf.Min(1f, 4f * Shape.Fast / Mathf.Max(0.01f, c.Length)) * 0.8f);
            Whirling(ref c, dt);
            // goo that is stirred runs easier: it closes up again
            if (_swirls) _lets = Mathf.Max(_lets, BL2 * Mathf.Clamp01(12f * _zeal * c.Swirl) * Mathf.Min(1f, 0.25f + _runs));
            Far();
            for (int s = 0; s < subs; s++) { Clock += h; SubDeep(h); }
            Threads(dt);
        }

        private void SubDeep(float h)
        {
            if (Count == 0) { ThN = 0; return; }
            _dt = h;
            Leave();
            ParallelFor.Run(Count, _fly2 ?? (_fly2 = FlyDeep), 256);
            Land();
            Grid();
            ParallelFor.Run(Count, _look2 ?? (_look2 = LookDeep), 96);
            _no++;
            _wallWay = 0.5f * Shape.Fast * h;
            for (int it = 0; it < 2; it++)
            {
                _it = it;
                ParallelFor.Run(Count, _press2 ?? (_press2 = PressDeep), 128);
                ParallelFor.Run(Count, _apart2 ?? (_apart2 = ApartDeep), 128);
                ParallelFor.Run(Count, _put2 ?? (_put2 = PutDeep), 256);
            }
            for (int i = 0; i < Count; i++) { _wx[i] = A[i].P.x - A[i].O.x; _wy[i] = A[i].P.y - A[i].O.y; _tn[i] = A[i].Tone; }
            ParallelFor.Run(Count, _slow2 ?? (_slow2 = SlowDeep), 128);
            for (int i = 0; i < Count; i++) A[i].V = _move[i];
        }

        private void FlyDeep(int from, int to)
        {
            float h = _dt;
            Vector2 g = Now.Down * (9.81f * Now.Gravity) + Now.Push;
            float first = Now.First;
            for (int i = from; i < to; i++)
            {
                ref Dot a = ref A[i];
                a.Age += h;
                if (_swirls && a.Jet == 0)
                {
                    // whirls carry it along; that is no speed of its own
                    Vector2 u = Swirl(a.P + 0.5f * h * Swirl(a.P)) * h;
                    a.P += u; a.Safe -= Mathf.Abs(u.x) + Mathf.Abs(u.y);
                }
                a.O = a.P;
                float d, room; Vector2 n, at, s;
                if (a.Jet == 1)
                {
                    a.V += g * ((a.Loose != 0 ? 1f : 0.3f) * h);
                    if (a.Loose != 0) a.VZ += 5f * h;      // drops fly in front of the wall, and come back to it
                    Vector2 go = a.V * h;
                    float dz = a.VZ * h, len = go.magnitude;
                    int bits = Mathf.Clamp(Mathf.CeilToInt(len / (0.8f * S)), 1, 40);
                    for (int b = 1; b <= bits; b++)
                    {
                        Vector2 p = a.O + go * ((float)b / bits);
                        a.Z += dz / bits;
                        int k = Shape.Nearest(p, a.Hint, out d, out n, out at, true);
                        a.Hint = (short)k;
                        a.P = p; a.N = n; a.D = d;
                        bool mouth = k == FillShape.N - 1;
                        // too weak: it falls back
                        if (a.V.y < 0f && p.y < S && (a.Loose != 0 || a.Age > 0.05f)) { if (Shut) p.y = S; a.P = p; a.Jet = 2; break; }
                        if (!mouth && d < 0.7f * S && Vector2.Dot(a.V, n) < 0f) { a.P = p + n * (0.7f * S - d); a.Jet = 2; break; }
                        if (mouth || p.y < 2f * S) continue;
                        float back; At(p, out back, out s, out room);
                        if (a.Z > back) { a.Jet = 2; break; }
                    }
                    continue;
                }
                // over the curved wall: it cannot fall through, and is turned by the curve
                At(a.P, out d, out s, out room);
                Vector2 acc = g;
                float ss = s.sqrMagnitude, sp = a.V.magnitude;
                float curve = 0f;
                if (sp > 0.02f)
                {
                    Vector2 s2; float d2, r2;
                    float e = 1f / _mk;
                    At(a.P + a.V * (e / sp), out d2, out s2, out r2);
                    curve = Vector2.Dot(s2 - s, a.V) * sp / e;
                }
                acc -= s * (Mathf.Clamp(Vector2.Dot(s, g) + curve, -400f, 400f) / (1f + ss));
                // fresh goo runs round the sides first; the middle closes last
                if (first > 0f && ss > 1e-4f)
                {
                    float fresh = Mathf.Clamp01(1.4f - a.Age * BD);
                    if (fresh > 0f) acc -= s * (first * fresh * BR * (0.3f + a.Ease) / Mathf.Sqrt(ss) * Mathf.Clamp01(3f * (ss - 0.02f) + 0.35f) * Mathf.Clamp01(a.D / (4f * S) - 0.2f) * Mathf.Clamp01(BC + 2f * a.Crowd) * (1f - BF1 * a.Front));
                }
                a.V += acc * h;
                if (Now.Turn != 0f) { a.V.x -= Now.Turn * a.P.y * h; a.V.y += Now.Turn * a.P.x * h; }
                float v = a.V.sqrMagnitude, most = 10f;
                if (v > most * most) a.V *= most / Mathf.Sqrt(v);
                Vector2 way = a.V * h;
                float l = way.magnitude;
                if (l > 1.2f * S)
                {
                    int bits = Mathf.Min(30, Mathf.CeilToInt(l / S));
                    a.Safe = 0f;
                    for (int b = 1; b <= bits; b++)
                    {
                        Vector2 p = a.P + way * (1f / bits);
                        a.Hint = (short)Shape.Nearest(p, a.Hint, out d, out n, out at);
                        if (d < 0.5f * S)
                        {
                            p += n * (0.5f * S - d);
                            float vn = Vector2.Dot(way, n);
                            if (vn < 0f) { way -= n * vn; a.V -= n * Vector2.Dot(a.V, n); }
                        }
                        a.P = p;
                    }
                    a.O = a.P - a.V * h;
                }
                else a.P += way;
            }
        }

        private float _round;
        private const int Arms = 5;
        internal static float BA = 0.55f, BE = 3f, BR = 70f, BW = 0.05f, BU = 0.5f, BI = 40f, BM1 = 0.13f, BZ = 30f, BC2 = 8f, BO = 0f, BS2 = 6f, BS3 = 0.05f, BS4 = 2.4f, BS5 = 9f, BF1 = 1f, BZ2 = 1f, BD2 = 3f, BY2 = 0.35f, BS6 = 0.006f, BS7 = 1f, BG2 = 3f, BL2 = 1f;

        private static float Noise(float at)
        {
            float k = Mathf.Floor(at), f = at - k;
            return Mathf.Lerp(Hash((int)k, 5), Hash((int)k + 1, 5), f * f * (3f - 2f * f));
        }

        private float Noise2(float x, float y)
        {
            int i = (int)x, j = (int)y, o = (int)(100f * _s1);
            x -= i; y -= j;
            x = x * x * (3f - 2f * x); y = y * y * (3f - 2f * y);
            return (Hash(i, j + o) * (1f - x) + Hash(i + 1, j + o) * x) * (1f - y) + (Hash(i, j + 1 + o) * (1f - x) + Hash(i + 1, j + 1 + o) * x) * y;
        }

        /// <summary>Where the jet lands it goes on the way it came along the wall, and what drove it into the wall drives it apart to all sides.</summary>
        private void Land()
        {
            _loose = 0;
            for (int i = 0; i < Count; i++) if (A[i].Jet == 1 && A[i].Loose != 0) _loose++;
            float splash = Now.Splash;
            for (int i = 0; i < Count; i++)
            {
                ref Dot a = ref A[i];
                if (a.Jet != 2) continue;
                a.Jet = 0; a.Safe = 0f;
                float full = Mathf.Min(2.5f, a.Crowd);
                bool drop = a.Loose != 0;
                a.Crowd = 0f; a.Loose = 0;
                float d, room; Vector2 s;
                At(a.P, out d, out s, out room);
                Vector3 v = new Vector3(a.V.x, a.V.y, a.VZ), nr = new Vector3(s.x, s.y, -1f).normalized;    // out of the wall, to the front
                if (a.D < 1.5f * S) nr = (nr * 0.4f + new Vector3(a.N.x, a.N.y, 0f)).normalized;
                float into = -Vector3.Dot(v, nr);
                if (a.Hint >= 0) Shape.Hit[a.Hint] += 1.6f * Mathf.Max(0f, into) * (a.D < 6f * S ? 1f : 0.3f);
                v += nr * into;
                // where a surge hits hard some of it bursts off
                if (!drop && splash > 0f && into > 0.35f && _loose < 26 && Rnd() < BM1 * splash * full * Mathf.Min(1.5f, into))
                {
                    float r = 6.2831853f * Rnd(), much = into * (0.35f + 0.55f * Rnd()) * Mathf.Min(1.4f, 0.6f + 0.4f * splash);
                    a.Jet = 1; a.Loose = 1; a.Age = 0f; _loose++;
                    a.V = new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * much + new Vector2(v.x, v.y) * 0.25f;
                    if (a.D < 3f * S) { float vn = Vector2.Dot(a.V, a.N); if (vn < 0.15f) a.V += a.N * (0.15f - 1.5f * vn); }
                    a.VZ = -into * (0.2f + 0.3f * Rnd()); a.Z = d - 0.2f * S;
                    a.O = a.P;
                    continue;
                }
                // not evenly: in a few arms, that wander about while it comes, some stronger than others
                _round = Mathf.Repeat(_round + 0.6180340f, 1f);
                int arm = (int)(_round * Arms);
                float off = (Rnd() + Rnd() + Rnd() - 1.5f) * BA, w = 6.2831853f * (arm + 0.5f * Mathf.Sin(1.9f * a.Born + 2.4f * arm + _s1) + off) / Arms + _s2 + 0.7f * Mathf.Sin(2.3f * a.Born + _s3);
                float force = 0.35f + 0.95f * Noise(3f * a.Born + 7.7f * arm + _s1);
                float sp = force * (0.8f + 0.3f * Rnd()) * Mathf.Max(0f, into) * (1f + 0.35f * splash * (Mathf.Min(1.6f, full) - 0.8f));
                a.Tone = Mathf.Clamp01(0.5f + 0.75f * (Noise(5.5f * a.Born + 31.7f * arm + 2.6f * off) - 0.5f) + 0.55f * (a.Tone - 0.5f));
                a.Ease = Noise(2.7f * a.Born + 13.1f * arm + 1.9f * off + _s2);
                Vector2 go = new Vector2(v.x, v.y) * BS + new Vector2(Mathf.Cos(w), Mathf.Sin(w)) * sp;
                if (a.D < 1.5f * S) { float vn = Vector2.Dot(go, a.N); if (vn < 0f) go -= 1.6f * vn * a.N; }
                a.V = go; a.VZ = 0f; a.Z = 0f;
                a.O = a.P - a.V * _dt;
            }
        }

        private unsafe void LookDeep(int from, int to)
        {
            float h2 = _h * _h, inv = 1f / _h, g0x = _g0.x, g0y = _g0.y;
            fixed (float* px = _px, py = _py)
            fixed (int* start = _start, nb = _nb)
                for (int i = from; i < to; i++)
                {
                    _nbn[i] = 0;
                    if (A[i].Jet == 1) continue;
                    float x = px[i], y = py[i];
                    int cx = (int)((x - g0x) * inv), cy = (int)((y - g0y) * inv), n = 0, o = i * Nd;
                    // one that was thrown out of the grid looks from its edge
                    cx = cx < 0 ? 0 : cx < _gx ? cx : _gx - 1; cy = cy < 0 ? 0 : cy < _gy ? cy : _gy - 1;
                    int x0 = cx > 0 ? cx - 1 : 0, x1 = cx + 1 < _gx ? cx + 1 : _gx - 1, y1 = cy + 1 < _gy ? cy + 1 : _gy - 1;
                    for (int r = cy > 0 ? cy - 1 : 0; r <= y1; r++)
                    {
                        int end = start[r * _gx + x1 + 1];
                        for (int j = start[r * _gx + x0]; j < end; j++)
                        {
                            float dx = px[j] - x, dy = py[j] - y;
                            if (dx * dx + dy * dy < h2 && j != i && n < Nd && A[j].Jet != 1) nb[o + n++] = j;
                        }
                    }
                    _nbn[i] = n;
                }
        }

        private unsafe void PressDeep(int from, int to)
        {
            float inv = 1f / _h, let = BL, one = 1f / _rho0;
            fixed (float* px = _px, py = _py, nq = _nq, nx = _nx, ny = _ny)
            fixed (int* nb = _nb)
                for (int i = from; i < to; i++)
                {
                    float r = 0f, rn = 0f, x = px[i], y = py[i];
                    for (int e = i * Nd, end = e + _nbn[i]; e < end; e++)
                    {
                        int j = nb[e];
                        float dx = x - px[j], dy = y - py[j], l = (float)System.Math.Sqrt(dx * dx + dy * dy), q = 1f - l * inv;
                        if (q <= 0f) { nq[e] = 0f; continue; }
                        if (l < 1e-6f) { dx = i < j ? 1e-5f : -1e-5f; dy = 0f; l = 1e-5f; }
                        float o = 1f / l, qq = q * q;
                        nq[e] = q; nx[e] = dx * o; ny[e] = dy * o;
                        r += qq; rn += qq * q;
                    }
                    r *= one;
                    float d, room; Vector2 s;
                    At(new Vector2(x, y), out d, out s, out room);
                    _load[i] = r;
                    // thinner than its layer it draws together, thicker it spreads; up to the front there is no more room
                    float p = r - _hold;
                    p = p < 0f ? p * let : p;
                    if (r > room) p += BF * (r - room) * (_hold + 0.3f) / _hold;
                    _rho[i] = BK * p / _hold;
                    _near[i] = BN * rn * one / _hold;
                }
        }

        private unsafe void ApartDeep(int from, int to)
        {
            float most = 0.35f * S, half = 0.5f * _h;
            fixed (float* rho = _rho, near = _near, nq = _nq, nx = _nx, ny = _ny)
            fixed (int* nb = _nb)
                for (int i = from; i < to; i++)
                {
                    float mx = 0f, my = 0f, ri = rho[i], ni = near[i];
                    for (int e = i * Nd, end = e + _nbn[i]; e < end; e++)
                    {
                        float q = nq[e];
                        if (q <= 0f) continue;
                        int j = nb[e];
                        float f = half * q * (ri + rho[j] + (ni + near[j]) * q);
                        mx += nx[e] * f; my += ny[e] * f;
                    }
                    float ml = mx * mx + my * my;
                    if (ml > 0f)
                    {
                        // goo that lies still has to be pushed hard enough before it gives way
                        float m = (float)System.Math.Sqrt(ml), rest = Yield(i) * _dt * _dt * BQ / (1f + 40f * A[i].V.sqrMagnitude), f = m <= rest ? 0f : Mathf.Min(m - rest, most) / m;
                        mx *= f; my *= f;
                    }
                    _move[i].x = mx; _move[i].y = my;
                }
        }

        /// <summary>What the wall holds, as an acceleration: a layer of Layer against gravity as set by default, a thicker one less.</summary>
        private float Yield(int i) => (1f - _lets) * _settle * BY * 9.81f * 0.5f * (2f * Now.Cling) * (0.25f + Now.Thick) * Mathf.Min(2f, Mathf.Sqrt(_hold / Mathf.Max(0.05f, _load[i])));

        private void PutDeep(int from, int to)
        {
            float r = 0.5f * S;
            for (int i = from; i < to; i++)
            {
                ref Dot a = ref A[i];
                a.P.x += _move[i].x; a.P.y += _move[i].y;
                _px[i] = a.P.x; _py[i] = a.P.y;
                if (a.Jet == 1) continue;
                float went = _it == 0 ? Mathf.Abs(a.P.x - a.O.x) + Mathf.Abs(a.P.y - a.O.y) : Mathf.Abs(_move[i].x) + Mathf.Abs(_move[i].y);
                a.Safe -= went + _wallWay;
                if (a.Safe > 0f) continue;
                Vector2 at;
                int k = Shape.Nearest(a.P, a.Hint, out a.D, out a.N, out at, a.D > 2.4f * S || (_no + i & 31) == 0 || a.Age < 0.02f);
                a.Safe = a.D - 2.5f * S;
                a.Hint = (short)k;
                if (k == FillShape.N - 1 && Mathf.Abs(at.x) < Shape.Gap - 0.3f * S) continue;     // the opening
                if (a.D < r)
                {
                    Vector2 back = a.N * (r - a.D);
                    a.P += back; a.O += back;
                    _px[i] = a.P.x; _py[i] = a.P.y;
                    a.D = r;
                }
            }
        }

        /// <summary>Neighbours drag each other along; the wall drags, the thinner the layer the more, and holds what is slow.</summary>
        private unsafe void SlowDeep(int from, int to)
        {
            float inv = 1f / _dt, ih = 1f / _h, h = _dt, thick = Mathf.Clamp01(Now.Thick);
            float share = 0.04f + BX * 4f * thick * thick, mix = 0.4f * h;
            for (int i = from; i < to; i++)
            {
                ref Dot a = ref A[i];
                if (a.Jet == 1) { _move[i] = a.V; continue; }
                Vector2 v = (a.P - a.O) * inv;
                float wx = 0f, wy = 0f, w = 0f, gx = 0f, gy = 0f, tone = 0f, wt = 1e-6f;
                fixed (float* px = _px, py = _py, ox = _wx, oy = _wy, tn = _tn)
                fixed (int* nb = _nb)
                {
                    float x = px[i], y = py[i];
                    for (int e = i * Nd, end = e + _nbn[i]; e < end; e++)
                    {
                        int j = nb[e];
                        float dx = px[j] - x, dy = py[j] - y, q = 1f - (float)System.Math.Sqrt(dx * dx + dy * dy) * ih;
                        if (q <= 0f) continue;
                        wx += ox[j] * q; wy += oy[j] * q; w += q; gx += dx * q; gy += dy * q; 
                        // along the way it was drawn out more than across it: so streaks form
                        float al = dx * a.Dir.x + dy * a.Dir.y, tw = q * q * (BO + (1f - BO) * al * al / (dx * dx + dy * dy + 1e-12f));
                        tone += tn[j] * tw; wt += tw;
                    }
                }
                float sp0 = v.sqrMagnitude, slow = 1f / (1f + BJ * sp0);
                if (w > 0f) { float s = Mathf.Min(0.9f, share * (1f + BH * slow)) * w / (w + 0.8f); v.x += (wx / w * inv - v.x) * s; v.y += (wy / w * inv - v.y) * s; }
                // light and dark goo part into bands while it is fresh, which the flow then draws out and curls
                Vector2 swirl = _swirls ? Swirl(a.P) : Vector2.zero;
                float fresh = a.Age < BP ? Mathf.Min(1f, 2f - 2f * a.Age / BP) : 0f;
                // and while it is stirred: they would be mixed until nothing is to be seen of them
                if (_swirls) fresh = Mathf.Max(fresh, BY2 * Mathf.Min(1f, _zeal * Now.Swirl));
                if (w > 0f && fresh > 0f)
                {
                    float t = a.Tone, on = fresh * h;
                    a.Tone = Mathf.Clamp01(t + on * (BM * (tone / wt - t) + BB * (tone / wt - _far[i])));
                }
                Vector2 wall = a.Hint >= 0 && a.D < 3f * S ? Shape.V[a.Hint] * Mathf.Clamp01(1f - a.D / (3f * S)) : Vector2.zero, rel = v - wall;
                float load = Mathf.Max(0.12f, _load[i]), thin = _hold / load;
                // some of it runs easier than the rest: that makes fingers
                float ease = Mathf.Exp(BE * (0.5f - a.Ease) * Mathf.Clamp01(1.7f - 0.8f * a.Age));
                // the front is held back, and what comes behind makes it thick and round
                float front = 0f, vl = v.magnitude;
                if (w > 0.3f && vl > 0.004f) { float gl = Mathf.Sqrt(gx * gx + gy * gy) * ih / w; front = Mathf.Clamp01(5f * gl - 0.6f) * Mathf.Clamp01(-1.3f * (gx * v.x + gy * v.y) / (Mathf.Max(1e-9f, gl * w * _h) * vl) - 0.2f); }
                ease *= 1f + front * (BZ2 + BZ * Mathf.Clamp01(1.4f - a.D / (BD2 * S)));
                // a drop on its own runs down till it finds others
                float lone = Mathf.Clamp01((0.3f - _load[i]) * 7f);
                rel *= Mathf.Exp(-BV * (1f - 0.75f * lone) * ease * (0.1f + thick * thick) * slow * Mathf.Min(2.5f, thin) * h);
                if (front > 0f && a.D < 4f * S) rel += a.N * (BC2 * front * vl * h);
                float l = rel.magnitude, stop = Yield(i) * ease * (1f - 0.85f * lone) * h;
                // what is held is where it was before
                if (l <= stop) { rel = Vector2.zero; a.P = a.O + wall * h; } else rel *= 1f - stop / l;
                if (a.D < 0.55f * S) { float vn = Vector2.Dot(rel, a.N); if (vn < 0f) rel -= a.N * vn; }
                v = rel + wall;
                if (_tired > 0f) v *= 1f - _tired;
                // which way it was drawn out
                Vector2 go = v + swirl;
                l = go.magnitude;
                if (l > (_swirls ? BS6 : BS3))
                {
                    Vector2 to2 = go / l;
                    // not dead straight: streaks curl, some this way and some that
                    float tu = (_swirls ? 1f - BS7 * swirl.magnitude / (swirl.magnitude + v.magnitude + 0.004f) : 1f) * BS4 * (Noise2(a.P.x / (BS5 * S) + 40f, a.P.y / (BS5 * S) + 40f) - 0.5f) * 2f, tc = 1f - 0.5f * tu * tu * (1f - tu * tu / 12f), ts = tu * (1f - tu * tu / 6f);
                    to2 = new Vector2(to2.x * tc - to2.y * ts, to2.x * ts + to2.y * tc);
                    if (Vector2.Dot(to2, a.Dir) < 0f) to2 = -to2;
                    a.Dir = Vector2.ClampMagnitude(a.Dir + (to2 - a.Dir) * (1f - Mathf.Exp(-l * h / (BS2 * S))), 1f);
                }
                a.Front += (front - a.Front) * 0.3f;
                a.Crowd += (Mathf.Min(2.5f, _load[i]) - a.Crowd) * 0.12f;
                _move[i] = v;
            }
        }
    }
}
