// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>A touch of the brush on a painted puddle, in the source's own frame (m).</summary>
    internal struct Dab
    {
        public float X, Z, R;
        public byte What;            // 0 water, 1 rubs water out, 2 takes all water before it away
        public bool On;              // goes on from the dab before it: the way between them is covered too
        public int Stroke;           // of which stroke (StrokeLog), 0: of none
    }

    /// <summary>
    /// 0.20.0: the shape of a puddle painted by hand. Kept as the brush's touches, so it can be undone, saved small and
    /// drawn at any fineness; worked out of them is a grid of distances to the edge (m, above 0 inside), which the waves,
    /// what falls in and the shader read. What is added is drawn over the grid of before; only a new box, an undo or
    /// another Uneven edge draws all of it again.
    /// </summary>
    internal sealed class PuddleShape
    {
        public const float FarMost = 6f;            // m from the source: no water further out
        private const float Step = 0.003f;          // m, the grid's cells if it is not too big for that
        private const int MostCells = 384;

        public readonly List<Dab> Dabs = new List<Dab>();
        /// <summary>Goes up when the shape changed.</summary>
        public int Version { get; private set; }
        /// <summary>The button is down on it: its box only grows, so the waves are not moved to a new grid each frame.</summary>
        public bool Drawing;

        /// <summary>Its box in the source's frame: middle and half sizes.</summary>
        public float Cx, Cz, Hx, Hz;
        /// <summary>How far inside the deepest place is, m (at most DeepMost): the water is deepest there.</summary>
        public float Wide;
        private const float DeepMost = 0.08f;

        public int Nx, Nz;
        /// <summary>Distance to the edge at the cells' middles, m: above 0 inside.</summary>
        public float[] D => _d;
        /// <summary>How deep it is there, 0 at the edge to 1: the distance without its ridges.</summary>
        public float[] Bowl => _bowl;
        private float[] _d = new float[0], _bowl = new float[0], _g = new float[0];
        private float[] _f = new float[0], _t = new float[0];       // below 0 inside: near the edge the exact distance
        private bool _any;

        // what the grid was made from
        private int _drawn, _made = -1;
        private float _uneven = -1f;
        private int _seed = -1;
        private bool _drew;

        /// <summary>For the tests: grids drawn anew, and what the last change took.</summary>
        public int Redrawn;
        public float Ms;

        public void Add(float x, float z, float r, int what, bool on, int stroke)
        {
            Dabs.Add(new Dab { X = x, Z = z, R = r, What = (byte)what, On = on, Stroke = stroke });
            Version++;
        }

        /// <summary>A stroke is taken back.</summary>
        public bool Undo(int stroke)
        {
            int n = Dabs.RemoveAll(d => d.Stroke == stroke);
            if (n == 0) return false;
            _drawn = 0; _made = -1;
            Version++;
            return true;
        }

        public void Set(List<Dab> dabs)
        {
            Dabs.Clear();
            Dabs.AddRange(dabs);
            _drawn = 0; _made = -1;
            Version++;
        }

        /// <summary>The first dab that still counts: after the last one that took all away.</summary>
        private int First()
        {
            for (int i = Dabs.Count - 1; i >= 0; i--) if (Dabs[i].What == 2) return i + 1;
            return 0;
        }

        /// <summary>There is water painted (it may all be rubbed out again).</summary>
        public bool HasWater
        {
            get
            {
                for (int i = Dabs.Count - 1; i >= 0 && Dabs[i].What != 2; i--) if (Dabs[i].What == 0) return true;
                return false;
            }
        }

        /// <summary>Brings box and grid up to date. False: there is no water.</summary>
        public bool Fit(float uneven, int seed)
        {
            uneven = Mathf.Clamp01(uneven);
            bool other = uneven != _uneven || seed != _seed;
            if (Version == _made && !other && _drew == Drawing) return _any;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool dabs = Version != _made;
            _made = Version; _uneven = uneven; _seed = seed; _drew = Drawing;
            int first = First();
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
            for (int i = first; i < Dabs.Count; i++)
            {
                var d = Dabs[i];
                if (d.What != 0) continue;
                float r = d.R * (1f + Wobble * uneven);
                x0 = Mathf.Min(x0, d.X - r); x1 = Mathf.Max(x1, d.X + r);
                z0 = Mathf.Min(z0, d.Z - r); z1 = Mathf.Max(z1, d.Z + r);
            }
            if (x1 < x0) { _any = false; _drawn = 0; Nx = Nz = 0; return false; }
            bool all = other || Nx == 0 || _drawn == 0 || _drawn > Dabs.Count || first > _drawn;
            int i0, i1, j0, j1;
            float c = Lattice(x0, x1, z0, z1, out i0, out i1, out j0, out j1, Drawing && Nx > 0 ? _c : 0f);
            if (Drawing && Nx > 0)
            {
                if (i0 >= _i0 && j0 >= _j0 && i1 <= _i0 + Nx && j1 <= _j0 + Nz) { i0 = _i0; j0 = _j0; i1 = _i0 + Nx; j1 = _j0 + Nz; c = _c; }
                else
                {
                    // it grows by a good piece at a time, and only where it has to
                    float more = 0.25f * Mathf.Max(x1 - x0, z1 - z0) + 0.05f, ox0 = _i0 * _c, oz0 = _j0 * _c, ox1 = ox0 + Nx * _c, oz1 = oz0 + Nz * _c;
                    x0 = i0 * c < ox0 ? x0 - more : Mathf.Max(ox0, x0 - more); x1 = i1 * c > ox1 ? x1 + more : Mathf.Min(ox1, x1 + more);
                    z0 = j0 * c < oz0 ? z0 - more : Mathf.Max(oz0, z0 - more); z1 = j1 * c > oz1 ? z1 + more : Mathf.Min(oz1, z1 + more);
                    // the cells stay as big as they are if that is not far too many: nothing is drawn again while painting
                    c = Lattice(x0, x1, z0, z1, out i0, out i1, out j0, out j1, Mathf.Max(x1 - x0, z1 - z0) < 1.5f * MostCells * _c ? _c : 0f);
                }
            }
            bool box = Nx == 0 || i0 != _i0 || j0 != _j0 || i1 != _i0 + Nx || j1 != _j0 + Nz || c != _c;
            if (!all && !dabs && !box) return _any;
            if (box) Box(i0, i1, j0, j1, c, ref all);
            if (all)
            {
                for (int i = 0; i < Nx * Nz; i++) _f[i] = Far;
                _drawn = first;
                Redrawn++;
            }
            if (_drawn < Dabs.Count) { _first = first; ParallelFor.Run(Nz, _put ?? (_put = Put), 8); }
            _drawn = Dabs.Count;
            Distances();
            Ms = (float)sw.Elapsed.TotalMilliseconds;
            return _any;
        }

        // the grid lies on cells counted from the source's place, so a bigger or smaller box has the same cells again
        private int _i0, _j0, _first;
        private float _c;
        private const float Far = 1e3f;
        private const int Room = 5;                  // cells round the water that still have their exact distance

        /// <summary>The cells a box needs, and how big they are.</summary>
        private static float Lattice(float x0, float x1, float z0, float z1, out int i0, out int i1, out int j0, out int j1, float keep = 0f)
        {
            float c = keep > 0f ? keep : Step;
            while (keep <= 0f && Mathf.Max(x1 - x0, z1 - z0) > (MostCells - 2 * Room - 2) * c) c *= 1.25f;
            i0 = Mathf.FloorToInt(x0 / c) - Room; i1 = Mathf.CeilToInt(x1 / c) + Room;
            j0 = Mathf.FloorToInt(z0 / c) - Room; j1 = Mathf.CeilToInt(z1 / c) + Room;
            return c;
        }

        /// <summary>
        /// 0.20.1: a grid may be longer than its cells: while painting, the box grows again and again, and each time new
        /// grids were some 5 MB of garbage.
        /// </summary>
        private void Sized(ref float[] a, int n)
        {
            if (a.Length >= n && (Drawing || a.Length <= 4 * n)) return;
            a = new float[Drawing ? Mathf.Max(n, Mathf.Min(2 * n, MostCells * MostCells)) : n];
        }

        private void Box(int i0, int i1, int j0, int j1, float c, ref bool all)
        {
            int nx = i1 - i0, nz = j1 - j0;
            if (c != _c) all = true;
            var f = _f;
            int n = nx * nz;
            if (all) Sized(ref _f, n);
            else { Sized(ref _g, n); _f = _g; _g = f; }
            if (!all)
            {
                // the same cells: what is drawn is taken over
                for (int k = 0; k < n; k++) _f[k] = Far;
                int a = Mathf.Max(i0, _i0), b = Mathf.Min(i1, _i0 + Nx);
                for (int j = Mathf.Max(j0, _j0); j < Mathf.Min(j1, _j0 + Nz); j++)
                    if (b > a) System.Array.Copy(f, (j - _j0) * Nx + a - _i0, _f, (j - j0) * nx + a - i0, b - a);
            }
            Sized(ref _t, n); Sized(ref _d, n); Sized(ref _bowl, n);
            Nx = nx; Nz = nz; _i0 = i0; _j0 = j0; _c = c;
            Hx = 0.5f * nx * c; Hz = 0.5f * nz * c;
            Cx = (i0 + 0.5f * nx) * c; Cz = (j0 + 0.5f * nz) * c;
        }

        // ------------------------------------------------------------------ the brush's touches

        private const float Wobble = 0.35f;         // Uneven edge 1: the edge wanders by this share of the brush

        private float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + (_seed + 1) * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffff) / 32767.5f - 1f;
            }
        }

        /// <summary>A smooth wander between -1 and 1.</summary>
        private float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float u = x - ix, v = y - iy;
            u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v);
            float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
            a += (b - a) * u; c += (d - c) * u;
            return a + (c - a) * v;
        }

        private System.Action<int, int> _put;

        /// <summary>The touches not drawn yet, into these rows.</summary>
        private void Put(int from, int to)
        {
            for (int k = _drawn; k < Dabs.Count; k++)
            {
                var b = Dabs[k];
                if (b.What == 2) continue;
                Put(b.On && k > _first ? Dabs[k - 1] : b, b, from, to);
            }
        }

        private void Put(Dab a, Dab b, int from, int to)
        {
            float c = _c;
            // some way past its edge, where the distance is still needed exactly
            float pad = Mathf.Max(a.R, b.R) * (1f + Wobble * _uneven) + 3f * c;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.X, b.X) - pad) / c) - _i0), i1 = Mathf.Min(Nx - 1, Mathf.CeilToInt((Mathf.Max(a.X, b.X) + pad) / c) - _i0);
            int j0 = Mathf.Max(from, Mathf.FloorToInt((Mathf.Min(a.Z, b.Z) - pad) / c) - _j0), j1 = Mathf.Min(to - 1, Mathf.CeilToInt((Mathf.Max(a.Z, b.Z) + pad) / c) - _j0);
            float wx = b.X - a.X, wz = b.Z - a.Z, ww = wx * wx + wz * wz, pad2 = pad * pad;
            bool off = b.What == 1;
            float wide = 1.1f * Mathf.Max(0.002f, b.R), wob = Wobble * _uneven, less = Mathf.Min(a.R, b.R) * (1f - wob) - 6f * c;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float x = (_i0 + i + 0.5f) * c, z = (_j0 + j + 0.5f) * c;
                    float px = x - a.X, pz = z - a.Z;
                    float t = 0f;
                    if (ww > 1e-10f) { t = (px * wx + pz * wz) / ww; t = t < 0f ? 0f : t > 1f ? 1f : t; }
                    px -= wx * t; pz -= wz * t;
                    float d = px * px + pz * pz;
                    if (d > pad2) continue;
                    int k = j * Nx + i;
                    // well inside: how far does not matter here, only near the edge
                    if (less > 0f && d < less * less) { if (off) _f[k] = Mathf.Max(_f[k], 6f * c); else _f[k] = Mathf.Min(_f[k], -6f * c); continue; }
                    d = (float)System.Math.Sqrt(d);
                    float r = a.R + (b.R - a.R) * t;
                    if (wob > 0f) r *= 1f + wob * (0.72f * Noise(x / wide, z / wide) + 0.28f * Noise(2.3f * x / wide + 17f, 2.3f * z / wide));
                    d -= r;
                    if (d < -6f * c) d = -6f * c;
                    if (off) { if (-d > _f[k]) _f[k] = -d; }
                    else if (d < _f[k]) _f[k] = d;
                }
        }

        // ------------------------------------------------------------------ distances

        /// <summary>
        /// From the brush's own distances (right at the edge only) the true ones of the whole shape: strokes side by side
        /// are one wide water, deepest in its middle.
        /// </summary>
        private void Distances()
        {
            int n = Nx * Nz;
            float cell = _c;
            // sharp corners where strokes meet are rounded, as water would: a blur of the brush's distances near the edge
            float lim = 6f * cell;
            _lim = lim;
            ParallelFor.Run(n, _clip ?? (_clip = Clip), 4096);
            Blur(_t, D, 2); Blur(_t, D, 2);
            _any = false;
            ParallelFor.Run(Nz, _edge ?? (_edge = Edge), 32);
            Sweep(cell, 1, 1); Sweep(cell, -1, 1); Sweep(cell, -1, -1); Sweep(cell, 1, -1);
            float most = 0f;
            var dd = _d;
            for (int k = 0; k < n; k++) if (dd[k] > most) most = dd[k];
            Wide = Mathf.Clamp(most, 0.003f, DeepMost);
            // the depth: the distance, without the ridge down the middle of a stroke
            float per = 1f / Wide;
            _per = per;
            ParallelFor.Run(n, _fill ?? (_fill = Fill), 4096);
            int s = Mathf.Clamp(Mathf.RoundToInt(0.18f * Wide / cell), 1, 12);
            Blur(Bowl, _t, s); Blur(Bowl, _t, s);
        }

        private float _lim, _per;
        private System.Action<int, int> _edge, _clip, _fill;

        private void Clip(int from, int to)
        {
            float lim = _lim;
            float[] f = _f, t = _t;
            for (int k = from; k < to; k++) { float v = f[k]; t[k] = v > lim ? lim : v < -lim ? -lim : v; }
        }

        private void Fill(int from, int to)
        {
            float per = _per;
            float[] d = _d, o = _bowl;
            for (int k = from; k < to; k++) { float v = d[k] * per; o[k] = v <= 0f ? 0f : v > 1f ? 1f : v; }
        }

        /// <summary>The cells beside the edge know their distance to it; those further in learn it from them.</summary>
        private void Edge(int from, int to)
        {
            int nx = Nx;
            float c = _c;
            var D = _d;
            for (int j = from; j < to; j++)
                for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i;
                    float v = _t[k];
                    if (v >= 0f || i == 0 || j == 0 || i == nx - 1 || j == Nz - 1) { D[k] = v < 0f ? 0f : -v; continue; }
                    _any = true;
                    float l = _t[k - 1], r = _t[k + 1], u = _t[k - nx], o = _t[k + nx];
                    float ax = l > r ? l : r, az = u > o ? u : o;
                    if (ax < 0f && az < 0f) { D[k] = Far; continue; }
                    // how far it is from here to where the distance goes through 0
                    float sx = ax >= 0f ? c * v / (v - ax) : Far, sz = az >= 0f ? c * v / (v - az) : Far;
                    D[k] = sx >= Far ? sz : sz >= Far ? sx : sx * sz / (float)System.Math.Sqrt(sx * sx + sz * sz + 1e-20f);
                }
        }

        private float _swc;
        private int _swx, _swz, _swN;
        private int[] _swAt = new int[0];           // how far along each row is (columns done)
        private System.Action<int, int> _sweep;
        private const int Block = 32;

        /// <summary>
        /// One pass of the four over the grid: each cell's distance from its two nearer neighbours.
        ///
        /// 0.20.1: by several threads, the rows dealt out in turn. A row only goes on where the one before it is done, and
        /// the one after it follows in the same way, so each cell sees just what it saw when one thread did it all.
        /// </summary>
        private void Sweep(float c, int sx, int sz)
        {
            _swc = c; _swx = sx; _swz = sz;
            _swN = Nx * Nz < 8000 ? 1 : ParallelFor.Slices;
            if (_swN < 2) { Rows(0, 1); return; }
            if (_swAt.Length < Nz) _swAt = new int[Nz * 2];
            for (int j = 0; j < Nz; j++) _swAt[j] = 0;
            _swAt[0] = Nx;
            ParallelFor.Run(_swN, _sweep ?? (_sweep = Rows), 2);
        }

        /// <summary>The rows of thread `from`; all of them when there is but one.</summary>
        private unsafe void Rows(int from, int to)
        {
            int nx = Nx, nz = Nz, sx = _swx, sz = _swz;
            float c = _swc;
            bool alone = to - from >= _swN;
            int first = alone ? 1 : 1 + from, by = alone ? 1 : _swN;
            fixed (float* d = _d)
            for (int jj = first; jj < nz - 1; jj += by)
            {
                int j = sz > 0 ? jj : nz - 1 - jj;
                for (int at = 1; at < nx - 1; at += Block)
                {
                    int end = at + Block < nx - 1 ? at + Block : nx - 1;
                    if (!alone)
                        for (int spin = 0; System.Threading.Thread.VolatileRead(ref _swAt[jj - 1]) < end; spin++)
                            if (spin < 2000) System.Threading.Thread.SpinWait(4); else System.Threading.Thread.Sleep(0);
                    for (int ii = at; ii < end; ii++)
                    {
                        int k = j * nx + (sx > 0 ? ii : nx - 1 - ii);
                        float v = d[k];
                        if (v <= 0f) continue;
                        float x = d[k - 1] < d[k + 1] ? d[k - 1] : d[k + 1], z = d[k - nx] < d[k + nx] ? d[k - nx] : d[k + nx];
                        // outside counts as the edge itself
                        if (x < 0f) x = 0f;
                        if (z < 0f) z = 0f;
                        float r;
                        float gap = x - z;
                        if (gap <= -c) r = x + c;
                        else if (gap >= c) r = z + c;
                        else r = 0.5f * (x + z + (float)System.Math.Sqrt(2f * c * c - gap * gap));
                        if (r < v) d[k] = r;
                    }
                    if (!alone) System.Threading.Thread.VolatileWrite(ref _swAt[jj], end);
                }
            }
        }

        private float[] _ba, _bt;
        private int _bs;
        private System.Action<int, int> _across, _along;

        /// <summary>A box blur of this many cells to each side, along both ways.</summary>
        private void Blur(float[] a, float[] t, int s)
        {
            _ba = a; _bt = t; _bs = s;
            ParallelFor.Run(Nz, _across ?? (_across = Across), 32);
            ParallelFor.Run(Nx, _along ?? (_along = Along), 32);
        }

        private unsafe void Across(int from, int to)
        {
            int nx = Nx, s = _bs;
            float by = 1f / (2 * s + 1);
            fixed (float* a0 = _ba, t0 = _bt)
                for (int j = from; j < to; j++)
                {
                    float* a = a0 + j * nx, t = t0 + j * nx;
                    float sum = a[0] * (s + 1);
                    for (int i = 1; i <= s; i++) sum += a[i < nx ? i : nx - 1];
                    for (int i = 0; i < nx; i++)
                    {
                        t[i] = sum * by;
                        int on = i + s + 1, off = i - s;
                        sum += a[on < nx ? on : nx - 1] - a[off > 0 ? off : 0];
                    }
                }
        }

        private unsafe void Along(int from, int to)
        {
            int nx = Nx, nz = Nz, s = _bs;
            float by = 1f / (2 * s + 1);
            fixed (float* a = _ba, t = _bt)
                for (int i = from; i < to; i++)
                {
                    float sum = t[i] * (s + 1);
                    for (int j = 1; j <= s; j++) sum += t[(j < nz ? j : nz - 1) * nx + i];
                    for (int j = 0; j < nz; j++)
                    {
                        a[j * nx + i] = sum * by;
                        int on = j + s + 1, off = j - s;
                        sum += t[(on < nz ? on : nz - 1) * nx + i] - t[(off > 0 ? off : 0) * nx + i];
                    }
                }
        }

        /// <summary>How far inside the edge a point is (m, from the box's middle); 0 or below: outside.</summary>
        public float At(float x, float z)
        {
            if (Nx == 0) return -1f;
            float u = (x + Hx) * Nx / (2f * Hx) - 0.5f, v = (z + Hz) * Nz / (2f * Hz) - 0.5f;
            if (!(u >= 0f && v >= 0f && u < Nx - 1 && v < Nz - 1)) return -1f;
            int i = (int)u, j = (int)v, k = j * Nx + i;
            u -= i; v -= j;
            float a = D[k] + (D[k + 1] - D[k]) * u, b = D[k + Nx] + (D[k + Nx + 1] - D[k + Nx]) * u;
            return a + (b - a) * v;
        }

        /// <summary>m2 of water, for the tests.</summary>
        public float Area()
        {
            int n = 0;
            for (int k = 0; k < Nx * Nz; k++) if (D[k] > 0f) n++;
            return Nx == 0 ? 0f : n * (2f * Hx / Nx) * (2f * Hz / Nz);
        }

        // ------------------------------------------------------------------ in scenes

        public byte[] Write()
        {
            using (var ms = new System.IO.MemoryStream())
            using (var w = new System.IO.BinaryWriter(ms))
            {
                int first = First();
                w.Write(1);
                w.Write(Dabs.Count - first);
                for (int i = first; i < Dabs.Count; i++)
                {
                    var d = Dabs[i];
                    w.Write(d.X); w.Write(d.Z); w.Write(d.R); w.Write((byte)(d.What | (d.On && i > first ? 4 : 0)));
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        public void Read(byte[] raw)
        {
            var l = new List<Dab>();
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(raw)))
            {
                if (r.ReadInt32() != 1) return;
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    var d = new Dab { X = r.ReadSingle(), Z = r.ReadSingle(), R = r.ReadSingle() };
                    byte f = r.ReadByte();
                    d.What = (byte)(f & 3); d.On = (f & 4) != 0;
                    l.Add(d);
                }
            }
            Set(l);
        }
    }
}
