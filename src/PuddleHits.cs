// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.18.0: a puddle with depth: what hits it stirs it by its speed, and hard hits splash.
    ///
    /// Every point of the meshes on its Surfaces list is remembered, in the puddle's own coordinates, from one frame to
    /// the next. A point at the surface, or one that went through it since then, tells how fast the body goes there.
    /// Cells a body comes into rise and cells it leaves sink, by speed squared / 2g once the waves have carried part of
    /// it away: water piles up in front of a leg and falls in behind it, whatever the mesh's number of points.
    /// </summary>
    internal sealed partial class Puddle
    {
        private const float G = 9.81f;
        private const float TooFast = 10f;          // m/s: that was a jump, not a movement

        /// <summary>It moves and looks as deep water (else exactly as before 0.18.0).</summary>
        public bool Deep => E[Pm.PudDepth] > 0f || E[Pm.PudSplash] > 0f || Sea;
        public float Depth => Mathf.Max(0f, E[Pm.PudDepth]);

        private struct Hit { public float X, Z, W, Vx, Vy, Vz; public bool Through; }

        /// <summary>Where a mesh's points were, across, along and over the water.</summary>
        private sealed class Past { public Vector3[] P; public ColliderShape Of; public int Run; }

        private readonly Dictionary<SkinMesh, Past> _past = new Dictionary<SkinMesh, Past>();
        private readonly List<Past> _pastOf = new List<Past>();
        private readonly List<SkinMesh> _gone = new List<SkinMesh>();
        private readonly List<Hit>[] _hits = new List<Hit>[64];
        private readonly int[] _hitFrom = new int[64];
        private int _run;
        private float _still, _hitDt;
        private System.Action<int, int> _look;

        // of each cell: how much of it a body covers, now and a frame ago, and how fast the body goes there
        private float[] _cov = new float[0], _covWas = new float[0], _through = new float[0], _mx, _my, _mz, _speed;
        private int[] _cells = new int[256], _cellsWas = new int[256];
        private int _nCells, _nWas;
        private byte[] _in = new byte[0];

        // splash pictures: at most one in a while in each patch of 6 cm
        private const float Tile = 0.06f;
        private float[] _tileAge = new float[0], _tileE, _tileX, _tileZ, _tileV;
        private int _tx, _tz;
        private int[] _tiles = new int[64];
        private int _nTiles;

        /// <summary>For the tests: drops thrown, splash pictures, and the fastest hit of the last frame.</summary>
        public int Thrown, Crowns;
        public float Fastest;

        private uint _dice = 1;

        private float Dice()
        {
            unchecked
            {
                _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5;
                if (_dice == 0) _dice = 0x9E3779B9;
                return (_dice & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>The dice as they lie at this time of the loop, so every pass and every export splashes alike.</summary>
        public void Seed(float t)
        {
            unchecked { _dice = ((uint)(Mathf.RoundToInt(t * 60f) + 1) * 2654435761u) ^ ((uint)(E.Index + 1) * 0x85ebca6bu); }
            if (_dice == 0) _dice = 1;
        }

        /// <summary>Timeline jumped, or the picture stood still: nothing it sees next is a movement.</summary>
        public void Forget() { _run += 2; }

        /// <summary>
        /// 0.20.0: its shape was painted on: what stands in the new water is there already, it does not fall in. `moved`:
        /// the cells lie elsewhere now.
        /// </summary>
        private void Settle(bool moved)
        {
            _quiet = true;
            _hadOcc = false;
            if (!moved) return;
            Forget();
            for (int n = 0; n < _nWas; n++) if (_cellsWas[n] < _covWas.Length) _covWas[_cellsWas[n]] = 0f;
            _nWas = 0;
        }

        private bool _quiet;

        /// <summary>What crosses the water in this frame, how fast, and what that does. `dt`: 0 = the picture stands still.</summary>
        public void Hits(GooSystem sys, float dt)
        {
            Touching = 0; Fastest = 0f;
            if (dt <= 0f)
            {
                // a fast screen has frames without a step of the goo's time: the next one with a step sees both. After a
                // real stop (paused, frozen) nothing is a movement
                _still += Time.unscaledDeltaTime;
                if (_still > 0.1f) Forget();
                return;
            }
            _still = 0f;
            _run++;
            var skin = sys.Strands.Skin;
            int em = E.Index;
            float reach = Mathf.Max(Hx, Hz) * 1.5f + 0.3f;
            Vector3 lo = C - Vector3.one * reach, hi = C + Vector3.one * reach;
            _cand.Clear(); _pastOf.Clear(); _upTo.Clear();
            int total = 0;
            for (int m = 0; m < skin.Meshes.Count; m++)
            {
                var s = skin.Meshes[m];
                if (!s.Alive || !s.Ready || !s.Shown || s.For == null || em >= s.For.Length || !s.For[em]) continue;
                if (s.BMax.x < lo.x || s.BMax.y < lo.y || s.BMax.z < lo.z || s.BMin.x > hi.x || s.BMin.y > hi.y || s.BMin.z > hi.z) continue;
                Past p;
                if (!_past.TryGetValue(s, out p)) _past[s] = p = new Past { Run = -10 };
                if (p.Of != s.Shape || p.P == null || p.P.Length != s.Shape.V.Length) { p.P = new Vector3[s.Shape.V.Length]; p.Of = s.Shape; p.Run = -10; }
                _cand.Add(s); _pastOf.Add(p);
                total += s.Shape.V.Length;
                _upTo.Add(total);
            }
            Cells();
            if (Sea) SeaUnder(total > 0);
            _hitDt = dt;
            _parts = 0;
            if (total > 0) ParallelFor.Run(total, _look ?? (_look = Look), 2048);
            for (int i = 0; i < _pastOf.Count; i++) _pastOf[i].Run = _run;
            if (_past.Count > _cand.Count + 8 || (_run & 255) == 0)
            {
                _gone.Clear();
                foreach (var kv in _past) if (kv.Value.Run < _run - 120) _gone.Add(kv.Key);
                foreach (var g in _gone) _past.Remove(g);
            }
            // the threads' lists in the order of the points, so a run is the same each time
            for (int p = 0; p < _parts; p++)
                for (int q = p + 1; q < _parts; q++)
                    if (_hitFrom[q] < _hitFrom[p])
                    {
                        int f = _hitFrom[p]; _hitFrom[p] = _hitFrom[q]; _hitFrom[q] = f;
                        var l = _hits[p]; _hits[p] = _hits[q]; _hits[q] = l;
                    }
            for (int p = 0; p < _parts; p++) Cover(_hits[p]);
            Push(sys, dt);
        }

        private void Cells()
        {
            int n = Nx * Nz;
            if (_cov.Length != n)
            {
                _cov = new float[n]; _covWas = new float[n]; _through = new float[n]; _mx = new float[n]; _my = new float[n]; _mz = new float[n]; _speed = new float[n];
                _in = new byte[n];
                _nCells = _nWas = 0;
            }
            int tx = Mathf.Max(1, Mathf.CeilToInt(2f * Wx / Tile)), tz = Mathf.Max(1, Mathf.CeilToInt(2f * Wz / Tile));
            if (tx != _tx || tz != _tz)
            {
                _tx = tx; _tz = tz; n = tx * tz;
                _tileAge = new float[n]; _tileE = new float[n]; _tileX = new float[n]; _tileZ = new float[n]; _tileV = new float[n];
                for (int i = 0; i < n; i++) _tileAge[i] = -100f;
            }
        }

        /// <summary>Points from..to of the meshes near it, counted one mesh after the other: where they are, and which hit the water.</summary>
        private unsafe void Look(int from, int to)
        {
            int at = System.Threading.Interlocked.Increment(ref _parts) - 1;
            var o = _hits[at] ?? (_hits[at] = new List<Hit>());
            o.Clear();
            _hitFrom[at] = from;
            float per = 1f / _hitDt, far = TooFast * _hitDt, hx = Hx, hz = Hz;
            bool sea = Sea;
            int k = 0;
            while (_upTo[k] <= from) k++;
            for (int i = from; i < to;)
            {
                while (_upTo[k] <= i) k++;
                var s = _cand[k];
                var past = _pastOf[k];
                bool known = past.Run == _run - 1;
                int start = k == 0 ? 0 : _upTo[k - 1], end = System.Math.Min(to, _upTo[k]);
                // its space to the puddle's: across, over it, along
                Vector3 ax = s.Inv * Right, ay = s.Inv * Up, az = s.Inv * Fwd, d = s.Pos - C;
                float tx = Vector3.Dot(d, Right), ty = Vector3.Dot(d, Up), tz = Vector3.Dot(d, Fwd);
                fixed (Vector3* vs = s.Shape.V, ps = past.P)
                    for (int j = i - start; j < end - start; j++)
                    {
                        Vector3* v = vs + j, p = ps + j;
                        float x = ax.x * v->x + ax.y * v->y + ax.z * v->z + tx, y = ay.x * v->x + ay.y * v->y + ay.z * v->z + ty, z = az.x * v->x + az.y * v->y + az.z * v->z + tz;
                        // 0.25.0: over the sea as it stands there now, so a wave that comes up counts as going in
                        if (sea) { float up; if (SeaNear(x, z, out up)) y -= up; else { p->x = x; p->y = 1e3f; p->z = z; continue; } }
                        float x0 = p->x, y0 = p->y, z0 = p->z;
                        p->x = x; p->y = y; p->z = z;
                        bool near = y < Band && y > -Band;
                        if (!near && (!known || (y > 0f) == (y0 > 0f))) continue;
                        float vx = 0f, vy = 0f, vz = 0f;
                        if (known)
                        {
                            vx = x - x0; vy = y - y0; vz = z - z0;
                            if (vx * vx + vy * vy + vz * vz > far * far) { if (!near) continue; vx = vy = vz = 0f; }
                        }
                        float w = 1f;
                        if (near) w = 1f - (y < 0f ? -y : y) / Band;
                        else { float f = y0 / (y0 - y); x = x0 + vx * f; z = z0 + vz * f; }
                        if (x > hx || x < -hx || z > hz || z < -hz || !Inside(x, z)) continue;
                        o.Add(new Hit { X = x, Z = z, W = w, Vx = vx * per, Vy = vy * per, Vz = vz * per, Through = !near });
                    }
                i = end;
            }
        }

        /// <summary>A thread's hits laid onto the cells, each over about 1.2 cm.</summary>
        private void Cover(List<Hit> l)
        {
            const float spread = 0.012f;
            int rx = Mathf.Clamp(Mathf.CeilToInt(spread / _dx), 1, 4), rz = Mathf.Clamp(Mathf.CeilToInt(spread / _dz), 1, 4);
            for (int h = 0; h < l.Count; h++)
            {
                Hit q = l[h];
                Touching++;
                float cx = (q.X - Ox + Wx) / _dx - 0.5f, cz = (q.Z - Oz + Wz) / _dz - 0.5f;
                int ix = Mathf.RoundToInt(cx), iz = Mathf.RoundToInt(cz);
                for (int j = iz - rz; j <= iz + rz; j++)
                {
                    if (j < 0 || j >= Nz) continue;
                    for (int i = ix - rx; i <= ix + rx; i++)
                    {
                        if (i < 0 || i >= Nx) continue;
                        float u = (i - cx) / rx, v = (j - cz) / rz, f = (1f - (u * u + v * v)) * q.W;
                        if (f <= 0f) continue;
                        int c = j * Nx + i;
                        if (_in[c] == 0)
                        {
                            _in[c] = 1;
                            if (_nCells >= _cells.Length) System.Array.Resize(ref _cells, _nCells * 2);
                            _cells[_nCells++] = c;
                            _cov[c] = _through[c] = _mx[c] = _my[c] = _mz[c] = 0f;
                        }
                        if (q.Through) _through[c] += f; else _cov[c] += f;
                        _mx[c] += f * q.Vx; _my[c] += f * q.Vy; _mz[c] += f * q.Vz;
                    }
                }
            }
        }

        /// <summary>The water rises where bodies come in and sinks where they leave, the more the faster they go; hard hits splash.</summary>
        private void Push(GooSystem sys, float dt)
        {
            float strength = E[Pm.RippleStrength], c = Celerity(), cap = Mathf.Max(0.004f, 0.6f * Mathf.Max(WaveDepth, 0.02f));
            float amount = E[Pm.PudSplash], v0 = Mathf.Max(0.05f, E[Pm.PudSplashV]), area = _dx * _dz * 1e4f;    // cm2
            int room = amount > 0f ? Mathf.Min(MostNew, MostAir - sys.Rain.Count(E.Index)) : 0;
            _nTiles = 0;
            for (int n = 0; n < _nCells; n++)
            {
                int i = _cells[n];
                float w = _cov[i] + _through[i], vx = _mx[i] / w, vy = _my[i] / w, vz = _mz[i] / w;
                float v = Mathf.Sqrt(vx * vx + vy * vy + vz * vz);
                float now = Mathf.Min(1f, _cov[i]), came = now - _covWas[i], thru = Mathf.Min(1f, _through[i]);
                _in[i] = 2;
                _speed[i] = v;
                if (v > Fastest) Fastest = v;
                // only going through: no cell is left again afterwards
                if (thru > now) came = Mathf.Max(came, thru - _covWas[i]);
                _cov[i] = now;
                if (_quiet) continue;
                if (Sea) Washed(sys, i, now, vx, vz, v0, area, amount, dt, ref room);
                Raise(i, came, v, c, strength, cap);
                if (came <= 0f || v <= v0 || amount <= 0f) continue;
                // out of the water it pulls some along, but throws less than what goes in or across
                float hard = (v - v0) * (vy > 0.5f * v ? 0.35f : 1f) * came * area * amount;
                Splash(sys, i, vx, vy, vz, v, hard, ref room);
            }
            // cells left altogether: the water falls in
            for (int n = 0; n < _nWas; n++)
            {
                int i = _cellsWas[n];
                if (_in[i] == 0) { if (!_quiet) Raise(i, -_covWas[i], _speed[i], c, strength, cap); _covWas[i] = 0f; }
            }
            _quiet = false;
            for (int n = 0; n < _nCells; n++) { int i = _cells[n]; _in[i] = 0; _covWas[i] = _cov[i]; }
            var t = _cells; _cells = _cellsWas; _cellsWas = t;
            _nWas = _nCells; _nCells = 0;
            Pictures(sys, amount);
        }

        /// <summary>
        /// Height and height a moment ago alike: the water is lifted, not thrown (which would depend on the frame rate).
        /// What a front leaves behind it spreads at the waves' speed c, so v * c / 2g each time a cell is covered makes
        /// a wave of about v squared / 2g.
        /// </summary>
        private void Raise(int i, float came, float v, float c, float strength, float cap)
        {
            if (came == 0f || strength <= 0f) return;
            float d = strength * came * (v + 0.04f) * Mathf.Max(c, 0.5f * v) * (1.2f / (2f * G));
            // up to cap, softly, so that a harder hit always makes the higher wave
            d = d / (1f + (d < 0f ? -d : d) / cap);
            if (d > -1e-7f && d < 1e-7f) return;
            H[i] += d; Hp[i] += d;
            LastStir += d < 0f ? -d : d;
            _awake = true;
        }

        // ------------------------------------------------------------------ splashes

        private const int MostNew = 150, MostAir = 2000;

        /// <summary>Drops from a cell that was hit: about 0.35 for each cm2 and m/s over Splash from speed.</summary>
        private void Splash(GooSystem sys, int cell, float vx, float vy, float vz, float v, float hard, ref int room)
        {
            float x = (cell % Nx + 0.5f) * _dx - Wx + Ox, z = (cell / Nx + 0.5f) * _dz - Wz + Oz;
            int tx = Mathf.Clamp((int)((x - Ox + Wx) / Tile), 0, _tx - 1), tz = Mathf.Clamp((int)((z - Oz + Wz) / Tile), 0, _tz - 1), t = tz * _tx + tx;
            if (_tileE[t] == 0f)
            {
                if (_nTiles >= _tiles.Length) System.Array.Resize(ref _tiles, _nTiles * 2);
                _tiles[_nTiles++] = t;
                _tileX[t] = _tileZ[t] = _tileV[t] = 0f;
            }
            _tileE[t] += hard; _tileX[t] += hard * x; _tileZ[t] += hard * z; _tileV[t] = Mathf.Max(_tileV[t], v);
            float want = 0.35f * hard;
            int n = (int)want;
            if (Dice() < want - n) n++;
            for (; n > 0 && room > 0; n--, room--)
                Throw(sys, x + (Dice() - 0.5f) * _dx, z + (Dice() - 0.5f) * _dz, vx, vz, v);
        }

        /// <summary>One drop up and out of the water at a place of it; along with what hit it.</summary>
        private void Throw(GooSystem sys, float x, float z, float vx, float vz, float v)
        {
            float a = 6.2831853f * Dice(), s = Mathf.Sqrt(Dice()), fast = Mathf.Min(v, 5f);
            float up = fast * (0.25f + 0.75f * Dice()) * 0.85f, side = fast * 0.38f * s;
            float along = v > 1e-3f ? 0.35f * fast / v : 0f;
            Vector3 vel = Up * up + Right * (side * Mathf.Cos(a) + along * vx) + Fwd * (side * Mathf.Sin(a) + along * vz);
            float r = Mathf.Max(0.0002f, E[Pm.PudSplashSize] * 0.001f) * Mathf.Exp(1.4f * (Dice() - 0.6f));
            if (sys.Rain.Add(C + Right * x + Fwd * z + Up * (0.004f + HeightAt(x, z)), vel, r, E.Index, 4f) >= 0) Thrown++;
        }

        private float HeightAt(float x, float z)
        {
            int i = Mathf.Clamp((int)((x - Ox + Wx) / _dx), 0, Nx - 1), j = Mathf.Clamp((int)((z - Oz + Wz) / _dz), 0, Nz - 1);
            return Mathf.Max(0f, H[j * Nx + i] * E[Pm.RippleHeight]) + (Sea ? SeaQuick(x, z) : 0f);
        }

        private float _clock;

        private void Pictures(GooSystem sys, float amount)
        {
            _clock += _hitDt;
            for (int k = 0; k < _nTiles; k++)
            {
                int t = _tiles[k];
                float e = _tileE[t];
                _tileE[t] = 0f;
                if (e < 0.8f || _clock - _tileAge[t] < 0.14f) continue;
                _tileAge[t] = _clock;
                float x = _tileX[t] / e, z = _tileZ[t] / e;
                float size = Mathf.Min(0.16f, (0.02f + 0.028f * _tileV[t]) * Mathf.Sqrt(Mathf.Min(2f, amount)));
                sys.Rain.Crown(C + Right * x + Fwd * z + Up * HeightAt(x, z), Up, size, E, E.Index);
                Crowns++;
            }
        }

        /// <summary>Goo or a drop of rain fell in at (x, z) with this speed: a hard one throws a few drops up.</summary>
        public void Plop(GooSystem sys, float x, float z, float r, float speed)
        {
            float amount = E[Pm.PudSplash], v0 = Mathf.Max(0.05f, E[Pm.PudSplashV]);
            if (amount <= 0f || speed < 2.5f * v0 || r < 0.0015f) return;
            float want = Mathf.Min(3f, amount * (speed - v0) * r * 60f);
            int n = (int)want;
            if (Dice() < want - n) n++;
            if (n == 0 || sys.Rain.Count(E.Index) > MostAir) return;
            for (; n > 0; n--) Throw(sys, x + (Dice() - 0.5f) * 2f * r, z + (Dice() - 0.5f) * 2f * r, 0f, 0f, 0.6f * speed);
            sys.Rain.Crown(C + Right * x + Fwd * z + (Sea ? Up * SeaQuick(x, z) : Vector3.zero), Up, Mathf.Clamp(9f * r, 0.012f, 0.06f), E, E.Index);
        }

        // ------------------------------------------------------------------ waves

        /// <summary>How fast waves run: shallow water's square root of g * depth, times Wave speed against its default.</summary>
        private float Celerity() => Depth > 0f ? Mathf.Sqrt(G * WaveDepth) * E[Pm.WaveSpeed] / 0.35f : E[Pm.WaveSpeed];

        // the cells of a puddle's shallow rim, where waves run out instead of being thrown back, and how strongly
        private int[] _shore = new int[0];
        private float[] _shoreBy = new float[0];
        private int _nShore;
        private const float ShoreFrom = 0.78f;      // of the way from the middle to the edge

        private void Shore()
        {
            _nShore = 0;
            if (Patch) { PatchShore(); return; }
            if (!Round) return;
            if (Painted) { PaintedShore(); return; }
            for (int j = 0; j < Nz; j++)
                for (int i = 0; i < Nx; i++)
                {
                    float x = (i + 0.5f) * _dx - Wx + Ox, z = (j + 0.5f) * _dz - Wz + Oz;
                    if (!Inside(x, z) || Inside(x / ShoreFrom, z / ShoreFrom)) continue;
                    // how far out: halving, five times
                    float a = ShoreFrom, b = 1f;
                    for (int k = 0; k < 5; k++) { float m = 0.5f * (a + b); if (Inside(x / m, z / m)) b = m; else a = m; }
                    if (_nShore >= _shore.Length) { System.Array.Resize(ref _shore, _nShore * 2 + 256); System.Array.Resize(ref _shoreBy, _shore.Length); }
                    float by = (0.5f * (a + b) - ShoreFrom) / (1f - ShoreFrom);
                    _shore[_nShore] = j * Nx + i; _shoreBy[_nShore++] = by * by;
                }
        }

        /// <summary>A painted shape's rim: as wide a share of the way to its deepest place.</summary>
        private void PaintedShore()
        {
            var s = E.Shape;
            _shoreWide = (1f - ShoreFrom) * s.Wide;
            for (int j = 0; j < Nz; j++)
                for (int i = 0; i < Nx; i++)
                {
                    float d = s.At((i + 0.5f) * _dx - Wx + Ox, (j + 0.5f) * _dz - Wz + Oz);
                    if (d <= 0f || d >= _shoreWide) continue;
                    if (_nShore >= _shore.Length) { System.Array.Resize(ref _shore, _nShore * 2 + 256); System.Array.Resize(ref _shoreBy, _shore.Length); }
                    float by = 1f - d / _shoreWide;
                    _shore[_nShore] = j * Nx + i; _shoreBy[_nShore++] = by * by;
                }
        }

        private float[] _hn = new float[0];
        private float _drag, _calm, _sharp, _top;
        private System.Action<int, int> _deepRows;

        /// <summary>The waves of a puddle with depth run on for dt seconds.</summary>
        private void RunDeep(float dt)
        {
            float c = Celerity(), d = Mathf.Min(_dx, _dz);
            const float most = 0.6f;
            int subs = Mathf.Clamp(Mathf.CeilToInt(c * dt / d / most), 1, 8);
            float h = dt / subs;
            // a fine grid with fast waves: no faster than it can carry
            c = Mathf.Min(c, most * d / h);
            _cx = c * h / _dx; _cx *= _cx; _cz = c * h / _dz; _cz *= _cz;
            // deep water carries a wave longer; 0.0125 m is what the old speed was right for
            float fade = E[Pm.RippleFade] * Mathf.Clamp(Mathf.Sqrt(0.0125f / Mathf.Max(0.0125f, WaveDepth)), 0.35f, 1f);
            _drag = Mathf.Exp(-2f * fade * h);
            _calm = Mathf.Exp(-0.3f * fade * h);
            _top = Mathf.Max(0.01f, 0.6f * WaveDepth);
            _sharp = 0.3f * d;
            if (_rowMost.Length != Nz) _rowMost = new float[Nz];
            if (_hn.Length != H.Length) _hn = new float[H.Length];
            float shore = 4.5f * c * h / (Patch ? 0.5f * PatchRim : Painted ? _shoreWide : (1f - ShoreFrom) * Mathf.Min(Hx, Hz));
            for (int s = 0; s < subs; s++)
            {
                ParallelFor.Run(Nz - 2, _deepRows ?? (_deepRows = DeepRows), 16);
                for (int o = 0; o < _nOutside; o++) _hn[_outside[o]] = 0f;
                if (!Round && !Patch) Walls(_hn);
                else for (int o = 0; o < _nShore; o++) { int i = _shore[o]; float f = 1f / (1f + shore * _shoreBy[o]); _hn[i] *= f; H[i] *= f; }
                var t = Hp; Hp = H; H = _hn; _hn = t;
            }
        }

        private unsafe void DeepRows(int from, int to)
        {
            float cx = _cx, cz = _cz, drag = _drag, calm = _calm, top = _top, sharp = _sharp;
            const float thick = 0.04f;
            int nx = Nx;
            fixed (float* now = H, was = Hp, next = _hn)
                for (int j = from + 1; j < to + 1; j++)
                {
                    float* a = now + j * nx, b = was + j * nx, to_ = next + j * nx;
                    float most = 0f;
                    for (int i = 1; i < nx - 1; i++)
                    {
                        float n = a[i], o = b[i], sx = a[i - 1] + a[i + 1], sz = a[i - nx] + a[i + nx];
                        // it rubs against its neighbours: the finest ripples die first
                        float ds = sx + sz - 4f * n, w = drag * (n - o) + thick * (ds - (b[i - 1] + b[i + 1] + b[i - nx] + b[i + nx] - 4f * o));
                        float r = (n + w + cx * (sx - 2f * n) + cz * (sz - 2f * n)) * calm;
                        // too steep to stand: it breaks
                        float over = r - 0.25f * (sx + sz);
                        if (over > sharp) r -= 0.5f * (over - sharp); else if (over < -sharp) r -= 0.5f * (over + sharp);
                        if (r > top) r = top; else if (r < -top) r = -top;
                        to_[i] = r;
                        float m = r < 0f ? -r : r;
                        if (m > most) most = m;
                    }
                    _rowMost[j] = most;
                }
        }

        /// <summary>A bath's walls throw waves back upright: the water along them is as high as next to them.</summary>
        private void Walls(float[] h)
        {
            for (int i = 1; i < Nx - 1; i++) { h[i] = h[Nx + i]; h[(Nz - 1) * Nx + i] = h[(Nz - 2) * Nx + i]; }
            for (int j = 0; j < Nz; j++) { int r = j * Nx; h[r] = h[r + 1]; h[r + Nx - 1] = h[r + Nx - 2]; }
        }
    }
}
