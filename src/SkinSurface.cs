// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>An infinite or finite plane: the floor, or one of the Plane Collider plugin's.</summary>
    internal struct GooPlane
    {
        public Vector3 Point, Normal, AxisA, AxisB;
        public float Strength, HalfA, HalfB;
        public bool Infinite, TwoSided;
        /// <summary>The plugin's own floor (each source has it on or off); otherwise a Plane Collider plane.</summary>
        public bool Floor;

        public float Distance(Vector3 p)
        {
            var o = p - Point;
            if (!Infinite && (Mathf.Abs(Vector3.Dot(o, AxisA)) > HalfA || Mathf.Abs(Vector3.Dot(o, AxisB)) > HalfB))
                return float.MaxValue;
            return Vector3.Dot(o, Normal);
        }
    }

    /// <summary>Where something lies on a surface, so that it follows it.</summary>
    internal struct Anchor
    {
        public Vector3 P, N;         // rigid item: point in its own unscaled space, and normal. Skinned: P = weights of the three vertices
        public int A, B, C;          // skinned: the vertices of the triangle (of the full mesh)
    }

    internal struct GooHit
    {
        public int Surf;             // index in SkinSet.Meshes, -1 = a plane
        public int Plane;            // -1 = none
        public Anchor At;
        public Vector3 Point, Normal;
        public float Dist;           // signed: below 0 = behind the surface
    }

    /// <summary>
    /// The collision shape of a mesh: few triangles in a grid of small cells, searched from the point outwards.
    ///
    /// Positions have the item's scale in them but not its place, so one shape serves wherever the item goes.
    /// </summary>
    internal class ColliderShape
    {
        public Vector3[] V;
        public int[] T;              // indices into V
        public int[] Orig;           // V index -> vertex of the full mesh
        public Vector3 Min, Max;
        private float _cell, _inv;
        private int _nx, _ny, _nz;
        private int[] _start, _ref;
        // a box tree instead of the grid, for shapes that deform: its boxes are refitted, never rebuilt
        private Vector3[] _bmin, _bmax;
        private int[] _left, _count, _treeT;        // inner: first child; leaf: first triangle and how many
        private int _nodes;
        public bool Tree;

        private byte[] _gap;         // how many cells from here to the nearest one with triangles in it

        private const int MaxGap = 6;

        public int Triangles => T.Length / 3;

        // ------------------------------------------------------------------ making it (on any thread)

        /// <summary>Merges points that are close together until few enough triangles are left; 0 = as it is.</summary>
        public static ColliderShape Make(Vector3[] v, Vector3[] n, int[] t, int most, bool tree)
        {
            var s = new ColliderShape();
            int[] keep = null, tri = t;
            if (most > 0 && t.Length / 3 > most)
            {
                Vector3 lo, hi;
                Box(v, out lo, out hi);
                float size = Mathf.Max(hi.x - lo.x, Mathf.Max(hi.y - lo.y, hi.z - lo.z));
                float c = Mathf.Max(0.0015f, size / 400f);
                for (int it = 0; it < 24; it++)
                {
                    tri = Cluster(v, n, t, c, lo, out keep);
                    if (tri.Length / 3 <= most) break;
                    c *= 1.25f;
                }
            }
            // only the points still used
            var map = new Dictionary<int, int>();
            var pos = new List<Vector3>();
            var orig = new List<int>();
            s.T = new int[tri.Length];
            for (int i = 0; i < tri.Length; i++)
            {
                int k;
                if (!map.TryGetValue(tri[i], out k))
                {
                    map[tri[i]] = k = pos.Count;
                    pos.Add(v[tri[i]]);
                    orig.Add(tri[i]);
                }
                s.T[i] = k;
            }
            s.V = pos.ToArray();
            s.Orig = orig.ToArray();
            s.Tree = tree;
            if (tree) s.MakeTree(); else s.Grid();
            return s;
        }

        /// <summary>The same triangles with the full mesh's points somewhere else (0.16.0: the mesh as it was made).</summary>
        public ColliderShape With(Vector3[] full)
        {
            if (!Tree) return null;
            var s = new ColliderShape { T = T, Orig = Orig, Tree = true, V = new Vector3[V.Length], _left = _left, _count = _count, _treeT = _treeT, _nodes = _nodes };
            for (int i = 0; i < Orig.Length; i++) { if (Orig[i] >= full.Length) return null; s.V[i] = full[Orig[i]]; }
            s._bmin = new Vector3[_bmin.Length]; s._bmax = new Vector3[_bmax.Length];
            s.Refit();
            return s;
        }

        private static void Box(Vector3[] v, out Vector3 lo, out Vector3 hi)
        {
            lo = Vector3.one * 1e9f; hi = -lo;
            for (int i = 0; i < v.Length; i++) { lo = Vector3.Min(lo, v[i]); hi = Vector3.Max(hi, v[i]); }
        }

        private struct Key : IEquatable<Key>
        {
            public int X, Y, Z, F;
            public bool Equals(Key o) => X == o.X && Y == o.Y && Z == o.Z && F == o.F;
            public override int GetHashCode() { unchecked { return (X * 73856093) ^ (Y * 19349663) ^ (Z * 83492791) ^ (F * 2654435); } }
        }

        private static int Group(List<Vector3> mid, List<int> num, List<Vector3> side, Vector3 n)
        {
            mid.Add(Vector3.zero); num.Add(0); side.Add(n);
            return mid.Count - 1;
        }

        private static int[] Cluster(Vector3[] v, Vector3[] n, int[] t, float c, Vector3 lo, out int[] keep)
        {
            var sum = new Dictionary<Key, int>();
            var of = new int[v.Length];
            var mid = new List<Vector3>();
            var num = new List<int>();
            var side = new List<Vector3>();
            bool hasN = n != null && n.Length == v.Length;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 q = (v[i] - lo) / c;
                var k = new Key { X = (int)q.x, Y = (int)q.y, Z = (int)q.z, F = 0 };
                int id;
                if (!sum.TryGetValue(k, out id)) { sum[k] = id = Group(mid, num, side, hasN ? n[i] : Vector3.zero); }
                else if (hasN && Vector3.Dot(n[i], side[id]) < -0.2f)
                {
                    // the other side of a thin plate: not merged with this one
                    k.F = 1;
                    if (!sum.TryGetValue(k, out id)) { sum[k] = id = Group(mid, num, side, n[i]); }
                }
                of[i] = id;
                mid[id] += v[i];
                num[id]++;
            }
            // the real point nearest the middle stands for the group
            keep = new int[mid.Count];
            var best = new float[mid.Count];
            for (int i = 0; i < best.Length; i++) best[i] = float.MaxValue;
            for (int i = 0; i < v.Length; i++)
            {
                int id = of[i];
                float d = (v[i] - mid[id] / num[id]).sqrMagnitude;
                if (d < best[id]) { best[id] = d; keep[id] = i; }
            }
            var res = new List<int>();
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                int a = keep[of[t[i]]], b = keep[of[t[i + 1]]], d = keep[of[t[i + 2]]];
                if (a == b || b == d || a == d) continue;
                res.Add(a); res.Add(b); res.Add(d);
            }
            return res.ToArray();
        }

        private static int Fl(float f) { int i = (int)f; return f < i ? i - 1 : i; }

        /// <summary>Sorts the triangles into cells. For a skinned item again after each bake.</summary>
        public void Grid()
        {
            Box(V, out Min, out Max);
            Vector3 d = Max - Min;
            float size = Mathf.Max(d.x, Mathf.Max(d.y, d.z));
            int tris = Mathf.Max(1, T.Length / 3);
            // about as wide as a triangle, never finer than 4 mm or more than a hundred or so cells across
            float area = 2f * (d.x * d.y + d.y * d.z + d.z * d.x);
            _cell = Mathf.Clamp(1.4f * Mathf.Sqrt(area / tris), Mathf.Max(0.004f, size / 110f), Mathf.Max(0.012f, size / 4f));
            while (true)
            {
                _nx = (int)(d.x / _cell) + 1; _ny = (int)(d.y / _cell) + 1; _nz = (int)(d.z / _cell) + 1;
                if ((long)_nx * _ny * _nz <= 600000) break;
                _cell *= 1.2f;
            }
            _inv = 1f / _cell;
            int cells = _nx * _ny * _nz;
            if (_start == null || _start.Length != cells + 1) _start = new int[cells + 1]; else Array.Clear(_start, 0, cells + 1);
            if (_gap == null || _gap.Length != cells) _gap = new byte[cells];
            int total = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    for (int i = 0; i < cells; i++) _start[i + 1] += _start[i];
                    total = _start[cells];
                    if (_ref == null || _ref.Length < total) _ref = new int[total + total / 4 + 16];
                }
                for (int k = T.Length - 3; k >= 0; k -= 3)
                {
                    Vector3 a = V[T[k]] - Min, b = V[T[k + 1]] - Min, c = V[T[k + 2]] - Min;
                    int x0 = Cl(Mathf.Min(a.x, Mathf.Min(b.x, c.x)), _nx), x1 = Cl(Mathf.Max(a.x, Mathf.Max(b.x, c.x)), _nx);
                    int y0 = Cl(Mathf.Min(a.y, Mathf.Min(b.y, c.y)), _ny), y1 = Cl(Mathf.Max(a.y, Mathf.Max(b.y, c.y)), _ny);
                    int z0 = Cl(Mathf.Min(a.z, Mathf.Min(b.z, c.z)), _nz), z1 = Cl(Mathf.Max(a.z, Mathf.Max(b.z, c.z)), _nz);
                    bool wide = x1 - x0 > 1 || y1 - y0 > 1 || z1 - z0 > 1;
                    Vector3 pn = Vector3.zero;
                    float pr = 0f;
                    if (wide)
                    {
                        // a big slanted triangle: only the cells its plane goes through
                        pn = Vector3.Cross((b - a) * 100f, (c - a) * 100f).normalized;
                        pr = 0.5f * _cell * (Mathf.Abs(pn.x) + Mathf.Abs(pn.y) + Mathf.Abs(pn.z)) + 1e-5f;
                    }
                    for (int z = z0; z <= z1; z++)
                    for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (wide && Mathf.Abs(Vector3.Dot(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * _cell - a, pn)) > pr) continue;
                        int i = (z * _ny + y) * _nx + x;
                        if (pass == 0) _start[i + 1]++;
                        else _ref[--End(i)] = k;
                    }
                }
                if (pass == 0) { _cursor = _cursor != null && _cursor.Length >= cells ? _cursor : new int[cells]; _primed = false; }
            }
            Gaps(cells);
        }

        private int[] _cursor;
        private bool _primed;

        private ref int End(int i)
        {
            if (!_primed)
            {
                int cells = _nx * _ny * _nz;
                Array.Copy(_start, 1, _cursor, 0, cells);
                _primed = true;
            }
            return ref _cursor[i];
        }

        private int Cl(float f, int n) { int i = (int)(f * _inv); return i < 0 ? 0 : i >= n ? n - 1 : i; }

        private void Gaps(int cells)
        {
            for (int i = 0; i < cells; i++) _gap[i] = _start[i + 1] > _start[i] ? (byte)0 : (byte)MaxGap;
            // two sweeps of a chamfer transform: a count of cells, never more than the real one
            for (int z = 0; z < _nz; z++) for (int y = 0; y < _ny; y++) for (int x = 0; x < _nx; x++) Relax(x, y, z, 1);
            for (int z = _nz - 1; z >= 0; z--) for (int y = _ny - 1; y >= 0; y--) for (int x = _nx - 1; x >= 0; x--) Relax(x, y, z, -1);
        }

        private void Relax(int x, int y, int z, int s)
        {
            int i = (z * _ny + y) * _nx + x, g = _gap[i];
            if (g == 0) return;
            for (int k = 0; k < 13; k++)
            {
                int dx = Near[k * 3] * -s, dy = Near[k * 3 + 1] * -s, dz = Near[k * 3 + 2] * -s;
                int a = x + dx, b = y + dy, c = z + dz;
                if (a < 0 || b < 0 || c < 0 || a >= _nx || b >= _ny || c >= _nz) continue;
                int v = _gap[(c * _ny + b) * _nx + a] + 1;
                if (v < g) g = v;
            }
            _gap[i] = (byte)g;
        }

        // the 13 neighbours that come later in x, y, z order
        private static readonly int[] Near = { 1, 0, 0, -1, 1, 0, 0, 1, 0, 1, 1, 0, -1, -1, 1, 0, -1, 1, 1, -1, 1, -1, 0, 1, 0, 0, 1, 1, 0, 1, -1, 1, 1, 0, 1, 1, 1, 1, 1 };

        private void MakeTree()
        {
            int n = T.Length / 3;
            _treeT = new int[n];
            var mid = new Vector3[n];
            for (int i = 0; i < n; i++) { _treeT[i] = i * 3; mid[i] = (V[T[i * 3]] + V[T[i * 3 + 1]] + V[T[i * 3 + 2]]) / 3f; }
            int most = Mathf.Max(2, 2 * n);
            _left = new int[most]; _count = new int[most]; _bmin = new Vector3[most]; _bmax = new Vector3[most];
            _nodes = 1;
            Divide(0, 0, n, mid);
            Refit();
        }

        // .NET 3.5 (KK) has no Comparer.Create
        private sealed class ByAxis : IComparer<int>
        {
            public Vector3[] Mid; public int Ax;
            public int Compare(int x, int y) => Mid[x / 3][Ax].CompareTo(Mid[y / 3][Ax]);
        }
        private readonly ByAxis _byAxis = new ByAxis();

        private void Divide(int node, int from, int n, Vector3[] mid)
        {
            if (n <= 4) { _left[node] = from; _count[node] = n; return; }
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            for (int i = from; i < from + n; i++) { Vector3 m = mid[_treeT[i] / 3]; lo = Vector3.Min(lo, m); hi = Vector3.Max(hi, m); }
            Vector3 d = hi - lo;
            int ax = d.x > d.y && d.x > d.z ? 0 : d.y > d.z ? 1 : 2;
            _byAxis.Mid = mid; _byAxis.Ax = ax;
            Array.Sort(_treeT, from, n, _byAxis);
            int l = _nodes;
            _nodes += 2;
            _left[node] = l; _count[node] = 0;
            Divide(l, from, n / 2, mid);
            Divide(l + 1, from + n / 2, n - n / 2, mid);
        }

        /// <summary>The boxes after the points have moved. Children come after their parents, so backwards.</summary>
        public unsafe void Refit()
        {
            fixed (Vector3* v = V, lo = _bmin, hi = _bmax)
            fixed (int* tri = T, left = _left, count = _count, order = _treeT)
                for (int k = _nodes - 1; k >= 0; k--)
                {
                    if (count[k] == 0 && _nodes > 1)
                    {
                        int l = left[k];
                        Vector3* a = lo + l, b = a + 1, o = lo + k;
                        o->x = a->x < b->x ? a->x : b->x; o->y = a->y < b->y ? a->y : b->y; o->z = a->z < b->z ? a->z : b->z;
                        a = hi + l; b = a + 1; o = hi + k;
                        o->x = a->x > b->x ? a->x : b->x; o->y = a->y > b->y ? a->y : b->y; o->z = a->z > b->z ? a->z : b->z;
                        continue;
                    }
                    float ax = 1e9f, ay = 1e9f, az = 1e9f, bx = -1e9f, by = -1e9f, bz = -1e9f;
                    int end = left[k] + count[k];
                    for (int i = left[k]; i < end; i++)
                    {
                        int* t = tri + order[i];
                        for (int c = 0; c < 3; c++)
                        {
                            Vector3* p = v + t[c];
                            float x = p->x, y = p->y, z = p->z;
                            if (x < ax) ax = x; if (x > bx) bx = x;
                            if (y < ay) ay = y; if (y > by) by = y;
                            if (z < az) az = z; if (z > bz) bz = z;
                        }
                    }
                    lo[k].x = ax; lo[k].y = ay; lo[k].z = az;
                    hi[k].x = bx; hi[k].y = by; hi[k].z = bz;
                }
            Min = _bmin[0]; Max = _bmax[0];
        }

        /// <summary>0.18.0: only the box round all of it (nothing searches the shape; a puddle looks at its points).</summary>
        public unsafe void Bound()
        {
            float ax = 1e9f, ay = 1e9f, az = 1e9f, bx = -1e9f, by = -1e9f, bz = -1e9f;
            fixed (Vector3* v = V)
                for (Vector3* p = v, end = v + V.Length; p < end; p++)
                {
                    float x = p->x, y = p->y, z = p->z;
                    if (x < ax) ax = x; if (x > bx) bx = x;
                    if (y < ay) ay = y; if (y > by) by = y;
                    if (z < az) az = z; if (z > bz) bz = z;
                }
            Min = new Vector3(ax, ay, az); Max = new Vector3(bx, by, bz);
        }

        [ThreadStatic] private static int[] _stack;

        private static unsafe float BoxDist(Vector3* a, Vector3* b, float px, float py, float pz)
        {
            float x = px < a->x ? a->x - px : px > b->x ? px - b->x : 0f, y = py < a->y ? a->y - py : py > b->y ? py - b->y : 0f, z = pz < a->z ? a->z - pz : pz > b->z ? pz - b->z : 0f;
            return x * x + y * y + z * z;
        }

        private unsafe int ClosestTree(Vector3 p, float look, out Vector3 point, out Vector3 bary, out float dist)
        {
            point = bary = Vector3.zero;
            dist = look;
            float best = look * look, px = p.x, py = p.y, pz = p.z;
            int found = -1, sp = 0;
            var stack = _stack ?? (_stack = new int[96]);
            fixed (Vector3* v = V, lo = _bmin, hi = _bmax)
            fixed (int* st = stack, tri = T, left = _left, count = _count, order = _treeT)
            {
                if (BoxDist(lo, hi, px, py, pz) < best) st[sp++] = 0;
                while (sp > 0)
                {
                    int k = st[--sp];
                    if (BoxDist(lo + k, hi + k, px, py, pz) >= best) continue;
                    if (count[k] == 0 && _nodes > 1)
                    {
                        int l = left[k];
                        float a = BoxDist(lo + l, hi + l, px, py, pz), b = BoxDist(lo + l + 1, hi + l + 1, px, py, pz);
                        // the nearer one is looked at first
                        if (a < b) { if (b < best) st[sp++] = l + 1; if (a < best) st[sp++] = l; }
                        else { if (a < best) st[sp++] = l; if (b < best) st[sp++] = l + 1; }
                        continue;
                    }
                    int end = left[k] + count[k];
                    for (int i = left[k]; i < end; i++)
                    {
                        int t = order[i];
                        int* c3 = tri + t;
                        Vector3 b, c;
                        SkinSet.ClosestOnTri(&p, v + c3[0], v + c3[1], v + c3[2], out c, out b);
                        float x = px - c.x, y = py - c.y, z = pz - c.z, d = x * x + y * y + z * z;
                        if (d >= best) continue;
                        best = d; found = t; point = c; bary = b;
                    }
                }
            }
            if (found >= 0) dist = Mathf.Sqrt(best);
            return found;
        }

        // ------------------------------------------------------------------ asking it

        /// <summary>The closest point within `look`; p in the shape's space. Returns the triangle, -1 = none.</summary>
        public int Closest(Vector3 p, float look, out Vector3 point, out Vector3 bary, out float dist)
        {
            if (Tree) return ClosestTree(p, look, out point, out bary, out dist);
            point = bary = Vector3.zero;
            dist = look;
            if (p.x < Min.x - look || p.y < Min.y - look || p.z < Min.z - look || p.x > Max.x + look || p.y > Max.y + look || p.z > Max.z + look) return -1;
            Vector3 q = p - Min;
            int cx = Cl(q.x, _nx), cy = Cl(q.y, _ny), cz = Cl(q.z, _nz);
            // how far outside the grid, or from the walls of its own cell
            float fx = q.x - cx * _cell, fy = q.y - cy * _cell, fz = q.z - cz * _cell;
            float wall = Mathf.Min(Mathf.Min(Mathf.Min(fx, _cell - fx), Mathf.Min(fy, _cell - fy)), Mathf.Min(fz, _cell - fz));
            int gap = _gap[(cz * _ny + cy) * _nx + cx];
            int rings = (int)(look * _inv) + 1;
            if (wall < 0f) { rings += 1; }
            float best = look * look;
            int found = -1;
            for (int k = gap; k <= rings; k++)
            {
                float lb = k == 0 ? 0f : Mathf.Max(0f, (k - 1) * _cell + Mathf.Max(0f, wall));
                if (wall < 0f) lb = Mathf.Max(0f, (k - 2) * _cell);
                if (lb * lb > best) break;
                int z0 = Mathf.Max(0, cz - k), z1 = Mathf.Min(_nz - 1, cz + k), y0 = Mathf.Max(0, cy - k), y1 = Mathf.Min(_ny - 1, cy + k), x0 = Mathf.Max(0, cx - k), x1 = Mathf.Min(_nx - 1, cx + k);
                for (int z = z0; z <= z1; z++)
                {
                    bool ez = z == cz - k || z == cz + k;
                    for (int y = y0; y <= y1; y++)
                    {
                        bool ey = ez || y == cy - k || y == cy + k;
                        int row = (z * _ny + y) * _nx;
                        int step = ey || k == 0 ? 1 : 2 * k;
                        for (int x = ey || k == 0 ? x0 : cx - k; x <= x1; x += step)
                        {
                            if (x < 0) continue;
                            int i = row + x;
                            int to = _start[i + 1];
                            for (int r = _start[i]; r < to; r++)
                            {
                                int t = _ref[r];
                                Vector3 b;
                                Vector3 c = SkinSet.ClosestOnTri(p, V[T[t]], V[T[t + 1]], V[T[t + 2]], out b);
                                float d = (p - c).sqrMagnitude;
                                if (d >= best) continue;
                                best = d;
                                found = t;
                                point = c;
                                bary = b;
                            }
                        }
                    }
                }
            }
            if (found >= 0) dist = Mathf.Sqrt(best);
            return found;
        }

        public Vector3 Normal(int t)
        {
            Vector3 a = V[T[t]];
            // millimetre triangles: scaled up so normalizing does not give zero
            Vector3 c = Vector3.Cross((V[T[t + 1]] - a) * 1000f, (V[T[t + 2]] - a) * 1000f);
            float l = c.magnitude;
            return l > 1e-9f ? c / l : Vector3.up;
        }

        // ---- 0.22.0: which side a point is on. Where the closest point is on an edge or a corner, the triangle that was
        // found may face away though its neighbour does not: of all that meet there, the one the point is most squarely
        // in front of (or behind) tells

        private int[] _spot, _meetAt, _meet;       // point -> its place (points at the same place share one); triangles at each place
        private readonly object _meetLock = new object();

        private void FindMeets()
        {
            lock (_meetLock)
            {
                if (_meetAt != null) return;
                var at = new Dictionary<Vector3, int>();
                var spot = new int[V.Length];
                for (int i = 0; i < V.Length; i++)
                {
                    int k;
                    var p = new Vector3(Mathf.Round(V[i].x * 5e4f), Mathf.Round(V[i].y * 5e4f), Mathf.Round(V[i].z * 5e4f));
                    if (!at.TryGetValue(p, out k)) at[p] = k = at.Count;
                    spot[i] = k;
                }
                var from = new int[at.Count + 1];
                for (int i = 0; i < T.Length; i++) from[spot[T[i]] + 1]++;
                for (int i = 0; i < at.Count; i++) from[i + 1] += from[i];
                var next = (int[])from.Clone();
                var meet = new int[T.Length];
                for (int i = 0; i < T.Length; i++) meet[next[spot[T[i]]]++] = i - i % 3;
                _spot = spot; _meet = meet;
                Thread.MemoryBarrier();
                _meetAt = from;
            }
        }

        /// <summary>As Normal, but nothing for a triangle with next to no area: those (at the poles of balls) face anywhere.</summary>
        public Vector3 Way(int t)
        {
            Vector3 a = V[T[t]], c = Vector3.Cross((V[T[t + 1]] - a) * 1000f, (V[T[t + 2]] - a) * 1000f);
            float l = c.magnitude;
            return l > 1e-3f ? c / l : Vector3.zero;
        }

        /// <summary>The triangle that tells which side p is on, when `t` is the closest one, at `at`.</summary>
        public int Telling(Vector3 p, int t, Vector3 at, Vector3 bary, float dist)
        {
            Vector3 way = p - at;
            float most = Mathf.Abs(Vector3.Dot(way, Way(t)));
            if (dist < 1e-6f || most > 0.95f * dist) return t;
            if (_meetAt == null) FindMeets();
            int one = -1, two = -1;
            for (int c = 0; c < 3; c++)
                if (bary[c] > 1e-4f) { int k = _spot[T[t + c]]; if (one < 0) one = k; else if (k != one) two = k; }
            if (one < 0) return t;
            int best = t;
            for (int k = _meetAt[one]; k < _meetAt[one + 1]; k++)
            {
                int u = _meet[k];
                if (u == t || (two >= 0 && _spot[T[u]] != two && _spot[T[u + 1]] != two && _spot[T[u + 2]] != two)) continue;
                float d = Mathf.Abs(Vector3.Dot(way, Way(u)));
                if (d > most) { most = d; best = u; }
            }
            return best;
        }

        /// <summary>The nearest triangle a ray goes through. By several threads (0.20.1): of two as near, the first one, as ever.</summary>
        public float Ray(Vector3 o, Vector3 d, out int tri, out Vector3 bary)
        {
            tri = -1; bary = Vector3.zero;
            float best = 1e9f;
            _ro = o; _rd = d; _rn = 0;
            ParallelFor.Run(T.Length / 3, _rayPart ?? (_rayPart = RayPart), 1024);
            for (int k = 0; k < _rn; k++)
                if (_rt[k] < best || (_rt[k] == best && _rk[k] >= 0 && _rk[k] < tri)) { best = _rt[k]; tri = _rk[k]; bary = _rb[k]; }
            return best;
        }

        private static Vector3 _ro, _rd;
        private static int _rn;
        private static readonly float[] _rt = new float[64];
        private static readonly int[] _rk = new int[64];
        private static readonly Vector3[] _rb = new Vector3[64];
        private Action<int, int> _rayPart;

        private void RayPart(int from, int to)
        {
            int at = Interlocked.Increment(ref _rn) - 1, tri = -1;
            Vector3 o = _ro, d = _rd, bary = Vector3.zero;
            float best = 1e9f;
            for (int k = 3 * from; k < 3 * to; k += 3)
            {
                Vector3 a = V[T[k]], e1 = V[T[k + 1]] - a, e2 = V[T[k + 2]] - a;
                Vector3 p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (det > -1e-12f && det < 1e-12f) continue;
                float inv = 1f / det;
                Vector3 s = o - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(d, q) * inv;
                if (v < 0f || u + v > 1f) continue;
                float t = Vector3.Dot(e2, q) * inv;
                if (t <= 0.01f || t >= best) continue;
                best = t; tri = k; bary = new Vector3(1f - u - v, u, v);
            }
            _rt[at] = best; _rk[at] = tri; _rb[at] = bary;
        }
    }

    /// <summary>One renderer of a Studio item goo lands on.</summary>
    internal class SkinMesh
    {
        public Renderer Rend;
        public int OwnerKey = -1;          // Studio key of the item
        public string Path = "";           // path of the renderer under it
        public int Users;                  // blobs and pieces lying on it
        public string Problem = "";

        private readonly SkinnedMeshRenderer _smr;
        private readonly MeshFilter _mf;
        private Mesh _bake;
        private readonly List<Vector3> _local = new List<Vector3>();
        private Mesh _of;
        private Vector3 _scale;
        private float _nextScale;
        private int _most = -1;
        private volatile ColliderShape _shape, _made;
        private volatile bool _busy;
        private Vector3[] _full;           // full vertices, scaled, in the item's space
        private int[] _fullT;
        private float _boneSum = float.NaN;
        private int _bakedFrame = -100;

        public bool Skinned => _smr != null;
        public Quaternion Rot = Quaternion.identity, Inv = Quaternion.identity;
        public Vector3 Pos, BMin, BMax, Scale = Vector3.one;
        public bool Alive => Rend != null;
        public ChaControl Cha;             // the character it is part of
        public bool Bare;                  // 0.11.0: a character's body or face (wet patches shine more than they darken)
        /// <summary>Which sources' goo lands on it (by emitter index); null = every one.</summary>
        public bool[] For;
        /// <summary>0.22.0: which sources' goo it only catches on its outside; from inside it flies out. OutAll: goo without a source.</summary>
        public bool[] OutFor;
        public bool OutAll, AnyOut;

        public bool OutOnly(int em) => AnyOut && (em >= 0 && OutFor != null && em < OutFor.Length ? OutFor[em] : OutAll);

        // where it was when the goo last took a step: goo it moves over did not come from inside it
        private Vector3 _wasPos;
        private Quaternion _wasRot = Quaternion.identity, _wasInv = Quaternion.identity;
        private Vector3[] _wasV;
        private ColliderShape _wasOf;
        /// <summary>How far anything of it can have moved since then.</summary>
        public float Shift;

        public void Remember(int no)
        {
            _wasNo = no; _wasOf = _shape; _wasPos = Pos; _wasRot = Rot; _wasInv = Inv;
            if (_smr == null || _shape == null) return;
            if (_wasV == null || _wasV.Length != _shape.V.Length) _wasV = new Vector3[_shape.V.Length];
            Array.Copy(_shape.V, _wasV, _wasV.Length);
        }

        // it was near the goo in its last step too, with the same shape
        private bool _was;
        private int _wasNo = -1;

        public void Moved(int no)
        {
            Shift = 0f;
            _was = _wasNo == no && _wasOf != null && _wasOf == _shape;
            if (!_was) return;
            Vector3 lo = _shape.Min, hi = _shape.Max;
            float far = Mathf.Max(lo.magnitude, hi.magnitude) + (hi - lo).magnitude;
            Shift = (Pos - _wasPos).magnitude + Mathf.Min(2f, Quaternion.Angle(Rot, _wasRot) * 0.01745f) * far;
            if (_smr != null) Shift += 0.02f;
        }

        /// <summary>1.0.4: how far any place of it went since the last frame it was asked in, by some of its points; much, when that is not known.</summary>
        public float Gone()
        {
            int now = Time.frameCount;
            if (_goneAt == now) return _gone;
            bool known = _goneAt >= now - 2 && _goneOf == _shape;
            _goneAt = now; _goneOf = _shape;
            var v = _shape.V;
            int n = Mathf.Min(64, v.Length);
            float most = 0f;
            for (int k = 0; k < n; k++)
            {
                Vector3 p = ToWorld(v[(int)((long)k * v.Length / n)]);
                most = Mathf.Max(most, (p - _goneV[k]).sqrMagnitude);
                _goneV[k] = p;
            }
            most = Mathf.Sqrt(most);
            return _gone = known ? (most < 1e-5f ? 0f : 1.25f * most + 0.0005f) : 0.03f;
        }
        private int _goneAt = -9;
        private float _gone;
        private ColliderShape _goneOf;
        private readonly Vector3[] _goneV = new Vector3[64];

        public Vector3 WasLocal(Vector3 p) => _wasInv * (p - _wasPos);

        /// <summary>
        /// Does something that goes `move` in this step get away from the place `at` of the triangle, in all the steps
        /// until the item is moved again? The item goes its whole way of the frame at once, before the first of them.
        /// </summary>
        private bool GetsAway(Vector3 move, int looks, int tri, Vector3 at, Vector3 bary, Vector3 n)
        {
            Vector3 old = at;
            if (_smr != null) { int[] c = _shape.T; old = _wasV[c[tri]] * bary.x + _wasV[c[tri + 1]] * bary.y + _wasV[c[tri + 2]] * bary.z; }
            Vector3 wall = ToWorld(at) - (_wasPos + _wasRot * old);
            return Vector3.Dot(Inv * (move * looks - wall), n) > 0f;
        }

        /// <summary>
        /// How far in front (above 0) or behind this surface a point is, NaN = not within `look` of it. `fresh`: when the
        /// goo took its last step; then `q` is the point in the item's space of then (of a skinned one: `was`).
        /// </summary>
        private float Side(Vector3 q, Vector3 was, float look, bool fresh)
        {
            Vector3 at, bary; float d;
            int t = _shape.Closest(q, look, out at, out bary, out d);
            if (t < 0) return float.NaN;
            int u = _shape.Telling(q, t, at, bary, d);
            if (fresh && _smr != null && _was)
            {
                int[] c = _shape.T;
                Vector3 a = _wasV[c[u]], n = Vector3.Cross((_wasV[c[u + 1]] - a) * 1000f, (_wasV[c[u + 2]] - a) * 1000f);
                return Vector3.Dot(was - a, n.normalized);
            }
            return Vector3.Dot(q - at, _shape.Normal(u)) < 0f ? -d : d;
        }

        /// <summary>
        /// Outside only: does something of radius `r` going from `from` to `to` meet its outer side? What comes from
        /// inside goes through. `side`: what is known of it, 0 = nothing, 1 = it is outside (it stays there, however far a
        /// moving wall or a string pushed it in), 2 = it comes from inside
        /// and is not clear of the wall yet. `fresh`: 0, or in the first step since the item was moved, how many steps it stays there. Any thread.
        /// </summary>
        public bool Meet(Vector3 from, Vector3 to, float r, float deep, int fresh, ref sbyte side, out int tri, out Vector3 at, out Vector3 bary, out Vector3 normal, out float dist, out float along)
        {
            tri = -1; at = bary = normal = Vector3.zero; dist = 0f; along = 1f;
            var s = _shape;
            bool first = fresh > 0 && _was;
            Vector3 was = first ? WasLocal(from) : ToLocal(from);
            Vector3 q0 = first && _smr == null ? was : ToLocal(from), way = ToLocal(to) - q0, prev = q0;
            int bits = Mathf.Clamp(Mathf.CeilToInt(way.magnitude / 0.014f - 0.01f), 1, 16);
            float look = Mathf.Max(r, deep);
            for (int k = 1; k <= bits; k++, prev = q0 + way * ((float)(k - 1) / bits))
            {
                Vector3 q = k == bits ? q0 + way : q0 + way * ((float)k / bits);
                float d;
                int t = s.Closest(q, look, out at, out bary, out d);
                if (t < 0) { if (side == 2) side = 0; continue; }
                Vector3 n = s.Way(s.Telling(q, t, at, bary, d));
                bool behind = Vector3.Dot(q - at, n) < 0f;
                if (behind ? d > deep : d > r) { if (!behind) side = 1; continue; }
                bool now = first && k == 1;
                float f = Side(prev, was, (q - prev).magnitude + d + 0.001f + (now ? Shift : 0f), now);
                if (side != 1 && (float.IsNaN(f) ? side == 2 : f < 0f)) { side = 2; continue; }
                // just out through the wall: it lands only when it comes back
                if (side == 2 && !behind && Vector3.Dot(q - prev, n) > -0.0002f) continue;
                if (first && GetsAway(to - from, fresh, t, at, bary, n)) { side = 2; continue; }
                side = 1;
                normal = n.sqrMagnitude > 0.5f ? n : s.Normal(t);
                tri = t; dist = behind ? -d : d; along = (float)k / bits;
                return true;
            }
            return false;
        }

        /// <summary>The whole character is hidden; what lies on it is hidden with it.</summary>
        public bool OwnerHidden => Cha != null && !Cha.visibleAll;
        /// <summary>Does what lies on it stay on it? Not when it was taken off, or is another mesh now.</summary>
        public bool Holds => Rend != null && _swapped != Time.frameCount && (Cha == null || OwnerHidden || Shown);
        private int _swapped = -1;
        /// <summary>Its mesh was swapped for another this frame, and goo lies on it: to be put onto the new one.</summary>
        public bool Swapped;
        private int _of0, _of1;            // points and triangle corners of the mesh it is made for
        public bool Shown => Rend != null && Rend.enabled && Rend.gameObject.activeInHierarchy;
        public bool Ready => _shape != null;
        public int Triangles => _shape != null ? _shape.Triangles : 0;
        /// <summary>It was put where it is this frame.</summary>
        public bool Posed => _rawFrame == Time.frameCount;
        public int FullTriangles => _fullT != null ? _fullT.Length / 3 : 0;
        public ColliderShape Shape => _shape;

        public SkinMesh(Renderer r)
        {
            Rend = r;
            _smr = r as SkinnedMeshRenderer;
            if (_smr == null && r != null) _mf = r.GetComponent<MeshFilter>();
        }

        private Mesh Shared => _smr != null ? _smr.sharedMesh : _mf != null ? _mf.sharedMesh : null;

        /// <summary>
        /// Where it is now; makes or remakes its shape when needed. Once per frame. With `defer`, the points of a
        /// skinned shape are left to be moved together with those of the other meshes (true: Skin and Done follow).
        /// </summary>
        public bool Frame(int most, bool wait, bool near, bool defer = false, bool goo = true)
        {
            var t = Rend.transform;
            Pos = t.position; Rot = t.rotation; Inv = Quaternion.Inverse(Rot);
            if (_smr == null || _shape == null) { var b = Rend.bounds; BMin = b.min; BMax = b.max; }
            var m = Shared;
            if (m == null || (!m.isReadable && _smr == null)) { Problem = m == null ? "no mesh" : "its mesh cannot be read"; return false; }
            Vector3 sc = t.lossyScale;
            Scale = sc;
            if (_smr == null && OnBody) Ahead();
            bool scaled = _smr == null && (sc - _scale).sqrMagnitude > 1e-8f && Time.realtimeSinceStartup > _nextScale;
            if (m != _of || scaled || most != _most)
            {
                if (!near && Users == 0) return false;
                if (_busy) { if (wait || Users > 0) while (_busy) Thread.Sleep(0); else return false; }
                // another mesh: the corners goo is tied to mean other places now. A copy of the same one keeps it.
                // What lies on it is put onto the new one where it is (BubbleBody swaps a body's mesh when it sets it
                // up or lets it go); only when the new shape cannot be had at once does it fall
                bool other = _smr != null && _of0 > 0 && (m.vertexCount != _of0 || Corners(m) != _of1);
                var before = _rest;
                int had = _of0;
                bool wasLive = _live;
                Prepare(m, sc, most, wait || (other && Users > 0));
                if (_smr != null && other && !_live && !wasLive) _before = before;
                else if (_smr != null)
                {
                    // one of the two may be a mesh that cannot be read: BubbleBody's finer mesh begins with its points
                    if (_rest == null && before != null && before.Length >= _of0) { _rest = new Vector3[_of0]; Array.Copy(before, _rest, _of0); }
                    if (before == null && _rest != null && _rest.Length >= had) before = _rest;
                    _before = other ? before : null;
                }
                if (other) { if (Users > 0 && _shape != null) Swapped = true; else _swapped = Time.frameCount; }
            }
            else if (_busy && wait) while (_busy) Thread.Sleep(0);
            if (_made != null) { _shape = _made; _made = null; _boneSum = float.NaN; _mixStale = true; _loose = false; }
            // what goo runs on must be where the goo is
            if (_smr != null && _shape != null && ((near && goo) || Users > 0)) return Rebake(wait || Users > 0, defer);
            return false;
        }

        /// <summary>Points of its shape waiting to be moved (after Frame gave true).</summary>
        public int ToSkin => _shape != null ? _shape.V.Length : 0;

        /// <summary>Moves points from..to of its shape from its bones: on any thread.</summary>
        public void Skin(int from, int to) => DoSkin(from, to);

        /// <summary>After its points were moved: the shape's boxes, then its own box. On any thread.</summary>
        public void Done()
        {
            if (Loose && _shape.Tree) { _shape.Bound(); _loose = true; }
            else { _shape.Refit(); _loose = false; }
            _mixStale = false;
            RealBox();
            MsMove = (float)_skinSw.Elapsed.TotalMilliseconds;
        }

        /// <summary>0.18.0: nothing searches the shapes in this frame (only a puddle looks at their points): their trees of
        /// boxes are not brought up to date. Set by SkinSet.</summary>
        internal static bool Loose;
        private bool _loose;

        private readonly System.Diagnostics.Stopwatch _skinSw = new System.Diagnostics.Stopwatch();

        private static int Corners(Mesh m)
        {
            int n = 0;
            for (int i = 0; i < m.subMeshCount; i++) n += (int)m.GetIndexCount(i);
            return n;
        }

        // ---- is goo near it? The bounds Unity keeps for a character's mesh cannot be trusted

        private Vector3 _boxMin, _boxMax;
        private int _boxFrame = -100;

        public bool Near(Vector3 min, Vector3 max)
        {
            if (_smr == null)
            {
                var b = Rend.bounds;
                return Meet(b.min, b.max, min, max);
            }
            if (Time.frameCount - _boxFrame > 12)
            {
                _boxFrame = Time.frameCount - (Rend.GetInstanceID() & 3);
                var b = Rend.bounds;
                _boxMin = b.min; _boxMax = b.max;
                var bones = _bones ?? (_bones = _smr.bones);
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) continue;
                    Vector3 p = bones[i].position;
                    _boxMin = Vector3.Min(_boxMin, p); _boxMax = Vector3.Max(_boxMax, p);
                }
                _boxMin -= Vector3.one * 0.25f; _boxMax += Vector3.one * 0.25f;
            }
            if (!Meet(_boxMin, _boxMax, min, max)) return false;
            // where its points are is known from a moment ago
            return _shape == null || Time.frameCount - _bakedFrame > 3 || Meet(BMin - Vector3.one * 0.08f, BMax + Vector3.one * 0.08f, min, max);
        }

        private static bool Meet(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            return a0.x < b1.x && a1.x > b0.x && a0.y < b1.y && a1.y > b0.y && a0.z < b1.z && a1.z > b0.z;
        }

        /// <summary>The box its points are in now.</summary>
        private void RealBox()
        {
            var s = _shape;
            Vector3 c = (s.Min + s.Max) * 0.5f, e = (s.Max - s.Min) * 0.5f;
            Vector3 x = Rot * new Vector3(e.x, 0f, 0f), y = Rot * new Vector3(0f, e.y, 0f), z = Rot * new Vector3(0f, 0f, e.z);
            Vector3 h = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)) + Vector3.one * 0.004f;
            Vector3 w = Pos + Rot * c;
            BMin = w - h; BMax = w + h;
        }

        private void Prepare(Mesh m, Vector3 sc, int most, bool wait)
        {
            _of = m; _scale = sc; _most = most;
            _mixStale = true; _loose = false;
            // a mesh BubbleBody writes every frame: its points are read again whenever it did
            _live = _smr != null && BubbleBridge.Reshapes(m);
            _srcStamp = BubbleBridge.Stamp;
            _stale = false;
            _of0 = m.vertexCount; _of1 = Corners(m);
            _deltas = null;
            _nextScale = Time.realtimeSinceStartup + 0.5f;
            Problem = "";
            Vector3[] n;
            if (_smr != null)
            {
                if (_bake == null) _bake = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                _smr.BakeMesh(_bake);
                _full = _bake.vertices;
                n = _bake.normals;
                _fullT = _bake.triangles;
                _bones = _smr.bones;
                _canSkin = false;
                _bySkin = false;
                if (m.isReadable)
                {
                    _weights = m.boneWeights; _bind = m.bindposes; _src = m.vertices;
                    _canSkin = _weights.Length == _src.Length && _src.Length == _full.Length && _bind.Length <= _bones.Length && _bind.Length > 0;
                    for (int i = 0; i < _bind.Length && _canSkin; i++) if (_bones[i] == null) _canSkin = false;
                }
                if (!_canSkin) { _bind = null; _weights = null; _src = null; }
                _rest = _live ? BubbleBridge.RestOf(m) : _src;
                if (_rest != null && _rest.Length != _of0) _rest = null;
                _restShape = null;
                _fullSum = float.NaN;
                ForgetMoved();
            }
            else
            {
                var v = m.vertices;
                n = m.normals;
                _fullT = m.triangles;
                for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], sc);
                // a mirrored item has its triangles the other way round
                if (sc.x * sc.y * sc.z < 0f)
                    for (int i = 0; i + 2 < _fullT.Length; i += 3) { int x = _fullT[i]; _fullT[i] = _fullT[i + 1]; _fullT[i + 1] = x; }
                _full = v;
            }
            var vv = _full; var tt = _fullT;
            if (wait)
            {
                _made = null;
                _shape = ColliderShape.Make(vv, n, tt, most, _smr != null);
                _boneSum = float.NaN;
                return;
            }
            // a rigid item keeps its old shape until the new one is made
            if (_smr != null) _shape = null;
            _busy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _made = ColliderShape.Make(vv, n, tt, most, _smr != null); }
                catch (Exception e) { Problem = e.Message; }
                _busy = false;
            });
        }

        // ---- 0.16.0: where goo is on the mesh as it was made. Another mesh of the same body is found there, whatever the
        // pose, the sag, the hits and the dents are

        private Vector3[] _rest, _before;
        private ColliderShape _restShape;

        /// <summary>The mesh's points as it was made (never to be written); null when they cannot be read.</summary>
        public Vector3[] Rest => _rest;
        public int Points => _of0;
        public int CornersNow => _of1;

        /// <summary>The place of an anchor on a mesh with these points as it was made.</summary>
        public static bool RestPlace(Vector3[] rest, ref Anchor a, out Vector3 p, out Vector3 n)
        {
            p = n = Vector3.zero;
            if (rest == null || a.A < 0 || a.B < 0 || a.C < 0 || a.A >= rest.Length || a.B >= rest.Length || a.C >= rest.Length) return false;
            Vector3 x = rest[a.A], y = rest[a.B], z = rest[a.C];
            p = x * a.P.x + y * a.P.y + z * a.P.z;
            Vector3 c = Vector3.Cross((y - x) * 1000f, (z - x) * 1000f);
            n = c.sqrMagnitude > 1e-12f ? c.normalized : Vector3.zero;
            if (a.N.x < -0.5f) n = -n;
            return true;
        }

        /// <summary>To be called once before AtRest is used on worker threads.</summary>
        public bool RestReady()
        {
            if (_restShape == null && _rest != null && _shape != null) _restShape = _shape.With(_rest);
            return _restShape != null;
        }

        /// <summary>The anchor at this place of the mesh as it was made (after RestReady; any thread).</summary>
        public bool AtRest(Vector3 p, Vector3 n, out Anchor a)
        {
            a = new Anchor();
            Vector3 at, bary;
            float d;
            int t = _restShape.Closest(p, 0.03f, out at, out bary, out d);
            if (t < 0) return false;
            a = MakeAnchor(t, bary, at);
            if (Vector3.Dot(_restShape.Normal(t), n) < -0.15f) Turn(ref a);
            return true;
        }

        /// <summary>Its mesh was just swapped: an anchor on the one before, on the one of now.</summary>
        public bool Carry(ref Anchor a)
        {
            Vector3 p, n;
            Anchor b;
            if (!RestPlace(_before, ref a, out p, out n) || !RestReady() || !AtRest(p, n, out b)) return false;
            a = b;
            return true;
        }

        private bool _live, _stale;          // another plugin writes its points (BubbleBody); they changed since the shape was moved
        private int _srcStamp;
        private readonly List<Vector3> _srcList = new List<Vector3>();
        /// <summary>Whether another plugin reshapes this mesh every frame (BubbleBody).</summary>
        public bool Live => _live;
        public float MsRead;

        private BoneWeight[] _weights;
        private Matrix4x4[] _bind, _skin;
        private bool _canSkin;
        private Vector3[] _src;
        private Transform[] _bones;
        private Action<int, int> _doSkin;
        public float MsMove;

        /// <summary>
        /// A skinned item moves its shape when its bones moved against it. Only the points of the simplified shape are
        /// moved, from the bones; a mesh with blend shapes in use is baked whole instead.
        /// </summary>
        /// <summary>True: its points are to be moved by the caller (defer), then Done.</summary>
        private bool Rebake(bool every, bool defer)
        {
            float sum = Matrices();
            bool skin = _bySkin;
            RealBox();
            if (Mathf.Abs(sum - _boneSum) < 1e-5f && !_stale)
            {
                _bakedFrame = Time.frameCount;
                if (_loose && !Loose) { _shape.Refit(); _loose = false; }
                return false;
            }
            if (!every && Time.frameCount - _bakedFrame < 2) return false;
            _boneSum = sum;
            _stale = false;
            _bakedFrame = Time.frameCount;
            _skinSw.Reset(); _skinSw.Start();
            var s = _shape;
            if (skin)
            {
                if (_blends > 0 && (_mix == null || _mix.Length != s.V.Length)) { _mix = new Vector3[s.V.Length]; _mixStale = true; }
                if (defer) return true;
                ParallelFor.Run(s.V.Length, _doSkin ?? (_doSkin = DoSkin), 256);
            }
            else
            {
                _smr.BakeMesh(_bake);
                _bake.GetVertices(_local);
                _fullSum = sum;
                if (_local.Count != _full.Length) return false;
                _local.CopyTo(_full);
                for (int i = 0; i < s.V.Length; i++) s.V[i] = _full[s.Orig[i]];
            }
            Done();
            return false;
        }

        // blend shapes in use: how strong, and how far each moves every point
        private struct Blend { public float W; public Vector3[] D; }
        private Blend[] _blend = new Blend[8];
        private int _blends, _blendsWas;
        // 0.18.0: the shape's points with the blend shapes in, kept until one of those changes (a face has many)
        private Vector3[] _mix;
        private bool _mixStale = true;
        private Dictionary<int, Vector3[]> _deltas;

        /// <summary>The blend shapes in use now; false when one cannot be worked out from its points.</summary>
        private bool Shapes(ref float sum)
        {
            _blends = 0;
            bool ok = true;
            int count = _of.blendShapeCount;
            for (int i = 0; i < count; i++)
            {
                float w = _smr.GetBlendShapeWeight(i);
                sum += w * (0.01f + 0.001f * i);
                if (Mathf.Abs(w) <= 0.01f || !_canSkin) { if (Mathf.Abs(w) > 0.01f) ok = false; continue; }
                if (_of.GetBlendShapeFrameCount(i) != 1) { ok = false; continue; }
                if (_deltas == null) _deltas = new Dictionary<int, Vector3[]>();
                Vector3[] d;
                if (!_deltas.TryGetValue(i, out d))
                {
                    d = new Vector3[_of.vertexCount];
                    _of.GetBlendShapeFrameVertices(i, 0, d, null, null);
                    _deltas[i] = d;
                }
                if (_blends >= _blend.Length) Array.Resize(ref _blend, _blend.Length * 2);
                float full = _of.GetBlendShapeFrameWeight(i, 0);
                var b = new Blend { W = full != 0f ? w / full : 0f, D = d };
                if (_blend[_blends].W != b.W || _blend[_blends].D != d) _mixStale = true;
                _blend[_blends++] = b;
            }
            if (_blends != _blendsWas) { _blendsWas = _blends; _mixStale = true; }
            return ok;
        }

        /// <summary>Where it and its bones are now. What lies on it needs this every frame, and again when bones are moved late.</summary>
        public float Matrices() => Matrices(false);

        /// <summary>
        /// `late`: at the end of the frame, after whatever moves bones for drawing only (Squish, Jiggle, BubbleBody's push).
        /// 0.16.0: how far they moved it is kept, and the next frame's goo is worked out on the body moved like that:
        /// goo lands on the skin that is seen, not beside it.
        /// </summary>
        public float Matrices(bool late)
        {
            long t0 = Prof.Now;
            try { return MatricesNow(late); }
            finally { Prof.Lap(Prof.Matrices, t0); }
        }

        // how far the end of the last frame moved each bone (skinned), or the whole mesh (rigid)
        private Matrix4x4[] _raw, _lag;
        private bool[] _lags, _flat;               // moved at all; pressed flat: _lag is what to add, not what to turn by
        private bool _anyLag;
        private int _lagFrame = -10, _rawFrame = -10;
        private Vector3 _rawPos, _lagPos;
        private Quaternion _rawRot = Quaternion.identity, _lagRot = Quaternion.identity;
        private float _fullSum = float.NaN;        // of the bones as they were when the full points were baked

        /// <summary>For the tests: it was moved after LateUpdate in the last frame.</summary>
        public bool MovedLate => _anyLag;

        private void ForgetMoved() { _anyLag = false; _lagFrame = _rawFrame = -10; }

        /// <summary>A rigid mesh on a character: as it will probably be drawn.</summary>
        private void Ahead()
        {
            _rawFrame = Time.frameCount; _rawPos = Pos; _rawRot = Rot;
            if (!_anyLag || _lagFrame != Time.frameCount - 1) return;
            BMin += _lagPos; BMax += _lagPos;
            Pos += _lagPos; Rot = _lagRot * Rot; Inv = Quaternion.Inverse(Rot);
        }

        private float _nextOn;
        private bool _onBody;

        /// <summary>Part of a character, or an item hung on one: bones carry it, also those moved late.</summary>
        public bool OnBody
        {
            get
            {
                if (Cha != null) return true;
                if (Rend == null) return false;
                if (Time.realtimeSinceStartup > _nextOn) { _nextOn = Time.realtimeSinceStartup + 1f; _onBody = Rend.GetComponentInParent<ChaControl>() != null; }
                return _onBody;
            }
        }

        private float MatricesNow(bool late)
        {
            var t = Rend.transform;
            Pos = t.position; Rot = t.rotation; Inv = Quaternion.Inverse(Rot);
            if (_smr == null)
            {
                if (!late) return 0f;
                Scale = t.lossyScale;
                _anyLag = false;
                if (_rawFrame == Time.frameCount && (Pos != _rawPos || Quaternion.Angle(Rot, _rawRot) > 0.01f))
                {
                    _anyLag = true; _lagFrame = Time.frameCount;
                    _lagPos = Pos - _rawPos; _lagRot = Rot * Quaternion.Inverse(_rawRot);
                }
                return 0f;
            }
            if (_of == null) return 0f;
            if (_live) Reread();
            float sum = 0f;
            bool skin = Shapes(ref sum) && _canSkin;
            if (_bones == null) _bones = _smr.bones;
            var w2l = Matrix4x4.TRS(Pos, Rot, Vector3.one).inverse;
            if (_skin == null || _skin.Length != _bones.Length) { _skin = new Matrix4x4[_bones.Length]; _raw = new Matrix4x4[_bones.Length]; _lag = new Matrix4x4[_bones.Length]; _lags = new bool[_bones.Length]; _flat = new bool[_bones.Length]; ForgetMoved(); }
            Used();
            bool ahead = !late && _anyLag && _lagFrame == Time.frameCount - 1, learn = late && _rawFrame == Time.frameCount, any = false;
            // only the bones that move a point of it: a piece of clothing lists the whole body's
            for (int j = 0; j < _usedN; j++)
            {
                int i = _used[j];
                if (_bones[i] == null) continue;
                var l2w = _bones[i].localToWorldMatrix;
                Matrix4x4 x;
                Times(ref w2l, ref l2w, out x);
                if (_bind != null && i < _bind.Length) { l2w = x; Times(ref l2w, ref _bind[i], out x); }
                if (!late) { _raw[i] = x; if (ahead && _lags[i]) { if (_flat[i]) Plus(ref x, ref _lag[i]); else x = _lag[i] * x; } }
                else if (learn)
                {
                    _lags[i] = Apart(ref x, ref _raw[i]);
                    if (_lags[i])
                    {
                        // 1.0.5: a bone pressed flat (the breasts of a flat chest) has no way back: its inverse is rounding
                        // noise, and threw the goo on it metres away. Only how far it was shifted is kept then
                        _flat[i] = Flat(ref _raw[i]);
                        if (_flat[i]) { _lag[i] = x; Minus(ref _lag[i], ref _raw[i]); }
                        else _lag[i] = x * _raw[i].inverse;
                        any = true;
                    }
                }
                _skin[i] = x;
                sum += (x.m03 + 2f * x.m13 + 3f * x.m23 + x.m00 + 1.7f * x.m11 + 2.3f * x.m12 + 0.7f * x.m21) * (1f + (i & 31) * 0.13f);
            }
            _bySkin = skin;
            if (!late) { _rawFrame = Time.frameCount; }
            else
            {
                if (learn) { _anyLag = any; _lagFrame = Time.frameCount; }
                // its points are baked, not worked out from the bones: baked again where goo lies on it and bones went on
                if (!skin && Users > 0 && _shape != null && (!(Mathf.Abs(sum - _fullSum) < 1e-5f) || _stale)) { _fullSum = sum; BakeAgain(); }
            }
            return sum;
        }

        /// <summary>a * b, quicker when b's last row is 0 0 0 1 (every bone's is).</summary>
        private static void Times(ref Matrix4x4 a, ref Matrix4x4 b, out Matrix4x4 r)
        {
            if (b.m30 != 0f || b.m31 != 0f || b.m32 != 0f || b.m33 != 1f || a.m30 != 0f || a.m31 != 0f || a.m32 != 0f || a.m33 != 1f) { r = a * b; return; }
            r.m00 = a.m00 * b.m00 + a.m01 * b.m10 + a.m02 * b.m20;
            r.m01 = a.m00 * b.m01 + a.m01 * b.m11 + a.m02 * b.m21;
            r.m02 = a.m00 * b.m02 + a.m01 * b.m12 + a.m02 * b.m22;
            r.m03 = a.m00 * b.m03 + a.m01 * b.m13 + a.m02 * b.m23 + a.m03;
            r.m10 = a.m10 * b.m00 + a.m11 * b.m10 + a.m12 * b.m20;
            r.m11 = a.m10 * b.m01 + a.m11 * b.m11 + a.m12 * b.m21;
            r.m12 = a.m10 * b.m02 + a.m11 * b.m12 + a.m12 * b.m22;
            r.m13 = a.m10 * b.m03 + a.m11 * b.m13 + a.m12 * b.m23 + a.m13;
            r.m20 = a.m20 * b.m00 + a.m21 * b.m10 + a.m22 * b.m20;
            r.m21 = a.m20 * b.m01 + a.m21 * b.m11 + a.m22 * b.m21;
            r.m22 = a.m20 * b.m02 + a.m21 * b.m12 + a.m22 * b.m22;
            r.m23 = a.m20 * b.m03 + a.m21 * b.m13 + a.m22 * b.m23 + a.m23;
            r.m30 = 0f; r.m31 = 0f; r.m32 = 0f; r.m33 = 1f;
        }

        /// <summary>Its three axes lie (nearly) in one plane, or one of them is nothing: it cannot be undone.</summary>
        private static bool Flat(ref Matrix4x4 m)
        {
            float x = m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20, y = m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21, z = m.m02 * m.m02 + m.m12 * m.m12 + m.m22 * m.m22;
            float det = m.m00 * (m.m11 * m.m22 - m.m12 * m.m21) - m.m01 * (m.m10 * m.m22 - m.m12 * m.m20) + m.m02 * (m.m10 * m.m21 - m.m11 * m.m20);
            float most = Mathf.Max(x, Mathf.Max(y, z));
            return Mathf.Abs(det) <= 0.01f * most * Mathf.Sqrt(most);
        }

        private static void Plus(ref Matrix4x4 a, ref Matrix4x4 b)
        {
            a.m00 += b.m00; a.m01 += b.m01; a.m02 += b.m02; a.m03 += b.m03;
            a.m10 += b.m10; a.m11 += b.m11; a.m12 += b.m12; a.m13 += b.m13;
            a.m20 += b.m20; a.m21 += b.m21; a.m22 += b.m22; a.m23 += b.m23;
        }

        private static void Minus(ref Matrix4x4 a, ref Matrix4x4 b)
        {
            a.m00 -= b.m00; a.m01 -= b.m01; a.m02 -= b.m02; a.m03 -= b.m03;
            a.m10 -= b.m10; a.m11 -= b.m11; a.m12 -= b.m12; a.m13 -= b.m13;
            a.m20 -= b.m20; a.m21 -= b.m21; a.m22 -= b.m22; a.m23 -= b.m23;
        }

        private static bool Apart(ref Matrix4x4 a, ref Matrix4x4 b)
        {
            return Mathf.Abs(a.m03 - b.m03) + Mathf.Abs(a.m13 - b.m13) + Mathf.Abs(a.m23 - b.m23) > 2e-6f
                || Mathf.Abs(a.m00 - b.m00) + Mathf.Abs(a.m01 - b.m01) + Mathf.Abs(a.m02 - b.m02) + Mathf.Abs(a.m10 - b.m10) + Mathf.Abs(a.m11 - b.m11) + Mathf.Abs(a.m12 - b.m12)
                 + Mathf.Abs(a.m20 - b.m20) + Mathf.Abs(a.m21 - b.m21) + Mathf.Abs(a.m22 - b.m22) > 2e-5f;
        }

        /// <summary>The full points where the mesh is now, for the places goo lies at.</summary>
        private void BakeAgain()
        {
            _smr.BakeMesh(_bake);
            _bake.GetVertices(_local);
            if (_local.Count == _full.Length) _local.CopyTo(_full);
        }

        private int[] _used;
        private int _usedN;
        private Transform[] _usedOf;
        private BoneWeight[] _usedW;

        /// <summary>Which bones have weight on a point of it; all when that cannot be told (baked whole).</summary>
        private void Used()
        {
            if (_used == null || _usedOf != _bones || _usedW != _weights)
            {
                _usedOf = _bones; _usedW = _weights;
                var on = new bool[_bones.Length];
                if (_weights != null && _canSkin)
                    foreach (var w in _weights)
                    {
                        if (w.weight0 > 0f && w.boneIndex0 < on.Length) on[w.boneIndex0] = true;
                        if (w.weight1 > 0f && w.boneIndex1 < on.Length) on[w.boneIndex1] = true;
                        if (w.weight2 > 0f && w.boneIndex2 < on.Length) on[w.boneIndex2] = true;
                        if (w.weight3 > 0f && w.boneIndex3 < on.Length) on[w.boneIndex3] = true;
                    }
                else for (int i = 0; i < on.Length; i++) on[i] = true;
                _used = new int[on.Length];
                _usedN = 0;
                for (int i = 0; i < on.Length; i++) if (on[i]) _used[_usedN++] = i;
            }
        }

        private bool _bySkin;

        /// <summary>The mesh's own points again, when BubbleBody has written them since they were read.</summary>
        private void Reread()
        {
            int st = BubbleBridge.Stamp;
            if (st == _srcStamp) return;
            _srcStamp = st;
            // baked whole: the bake reads the mesh itself
            if (_src == null) { _stale = true; return; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            _of.GetVertices(_srcList);
            if (_srcList.Count == _src.Length) { _srcList.CopyTo(_src); _stale = true; _mixStale = true; }
            MsRead = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        private void DoSkin(int from, int to)
        {
            if (to <= from) return;
            if (_blends > 0 && _mixStale)
                for (int i = from, k; i < to; i++) { k = _shape.Orig[i]; Mixed(k, out _mix[i]); }
            SkinFast(from, to);
        }

        /// <summary>A point of the full mesh with the blend shapes in.</summary>
        private void Mixed(int i, out Vector3 v)
        {
            v = _src[i];
            for (int k = 0; k < _blends; k++) { Vector3 d = _blend[k].D[i]; float bw = _blend[k].W; v.x += d.x * bw; v.y += d.y * bw; v.z += d.z * bw; }
        }

        /// <summary>As Skinned1 for each point of the shape, without its calls and checks (the same numbers to the last bit).</summary>
        private unsafe void SkinFast(int from, int to)
        {
            bool mixed = _blends > 0;
            int bones = _skin.Length;
            fixed (Vector3* o = _shape.V, src = mixed ? _mix : _src)
            fixed (int* orig = _shape.Orig)
            fixed (BoneWeight* ws = _weights)
            fixed (Matrix4x4* ms = _skin)
                for (int i = from; i < to; i++)
                {
                    int k = orig[i];
                    Vector3* v = mixed ? src + i : src + k;
                    BoneWeight* bw = ws + k;
                    // Unity keeps a bone weight as four floats, then four ints
                    float* w = (float*)bw;
                    int* b = (int*)(w + 4);
                    Vector3 r; r.x = 0f; r.y = 0f; r.z = 0f;
                    for (int j = 0; j < 4; j++)
                    {
                        if (w[j] <= 0f || b[j] >= bones) continue;
                        Matrix4x4* m = ms + b[j];
                        r.x += w[j] * (m->m00 * v->x + m->m01 * v->y + m->m02 * v->z + m->m03);
                        r.y += w[j] * (m->m10 * v->x + m->m11 * v->y + m->m12 * v->z + m->m13);
                        r.z += w[j] * (m->m20 * v->x + m->m21 * v->y + m->m22 * v->z + m->m23);
                    }
                    o[i] = r;
                }
        }

        /// <summary>Where a point of the full mesh is, from its bones.</summary>
        private unsafe void Skinned1(int i, out Vector3 r)
        {
            Vector3 v;
            if (_blends > 0) Mixed(i, out v); else v = _src[i];
            r.x = 0f; r.y = 0f; r.z = 0f;
            fixed (BoneWeight* bw = &_weights[i])
            fixed (Matrix4x4* ms = _skin)
            {
                float* w = (float*)bw;
                int* b = (int*)(w + 4);
                int bones = _skin.Length;
                for (int j = 0; j < 4; j++)
                {
                    if (w[j] <= 0f || b[j] >= bones) continue;
                    Matrix4x4* m = ms + b[j];
                    r.x += w[j] * (m->m00 * v.x + m->m01 * v.y + m->m02 * v.z + m->m03);
                    r.y += w[j] * (m->m10 * v.x + m->m11 * v.y + m->m12 * v.z + m->m13);
                    r.z += w[j] * (m->m20 * v.x + m->m21 * v.y + m->m22 * v.z + m->m23);
                }
            }
        }

        public Vector3 ToLocal(Vector3 p) => Inv * (p - Pos);
        public Vector3 ToWorld(Vector3 p) => Pos + Rot * p;

        /// <summary>Where an anchor is now; false when it cannot be told.</summary>
        public bool Where(ref Anchor a, out Vector3 p, out Vector3 n)
        {
            p = n = Vector3.zero;
            if (_smr == null) { p = Pos + Rot * Vector3.Scale(a.P, Scale); n = Rot * a.N; return true; }
            if (_full == null || a.A >= _full.Length || a.B >= _full.Length || a.C >= _full.Length) return false;
            Vector3 x, y, z;
            if (_bySkin && _skin != null) { Skinned1(a.A, out x); Skinned1(a.B, out y); Skinned1(a.C, out z); }
            else { x = _full[a.A]; y = _full[a.B]; z = _full[a.C]; }
            p = Pos + Rot * (x * a.P.x + y * a.P.y + z * a.P.z);
            Vector3 c = Vector3.Cross((y - x) * 1000f, (z - x) * 1000f);
            n = c.sqrMagnitude > 1e-12f ? Rot * c.normalized : Vector3.up;
            if (a.N.x < -0.5f) n = -n;
            return true;
        }

        /// <summary>The other side of the surface at this anchor (of a skinned mesh: N.x = -1).</summary>
        public void Turn(ref Anchor a)
        {
            if (_smr == null) a.N = -a.N;
            else a.N = new Vector3(a.N.x < -0.5f ? 0f : -1f, 0f, 0f);
        }

        private Vector3 Unscale(Vector3 v) => new Vector3(Mathf.Abs(_scale.x) > 1e-6f ? v.x / _scale.x : 0f, Mathf.Abs(_scale.y) > 1e-6f ? v.y / _scale.y : 0f, Mathf.Abs(_scale.z) > 1e-6f ? v.z / _scale.z : 0f);

        public Anchor MakeAnchor(int tri, Vector3 bary, Vector3 point)
        {
            var s = _shape;
            if (_smr == null) return new Anchor { P = Unscale(point), N = s.Normal(tri) };
            return new Anchor { P = bary, A = s.Orig[s.T[tri]], B = s.Orig[s.T[tri + 1]], C = s.Orig[s.T[tri + 2]] };
        }

        /// <summary>An anchor of 0.1: a triangle of the full mesh and weights.</summary>
        public bool FromOld(int tri, Vector3 bary, out Anchor a)
        {
            a = new Anchor();
            if (_fullT == null || tri < 0 || tri + 2 >= _fullT.Length) return false;
            int i = _fullT[tri], j = _fullT[tri + 1], k = _fullT[tri + 2];
            if (_smr != null) { a.P = bary; a.A = i; a.B = j; a.C = k; return true; }
            Vector3 x = _full[i], y = _full[j], z = _full[k];
            a.P = Unscale(x * bary.x + y * bary.y + z * bary.z);
            Vector3 c = Vector3.Cross((y - x) * 1000f, (z - x) * 1000f);
            a.N = c.sqrMagnitude > 1e-12f ? c.normalized : Vector3.up;
            return true;
        }

        public int OldTriangleIndices => _fullT != null ? _fullT.Length : 0;

        public void Dispose()
        {
            if (_bake != null) UnityEngine.Object.Destroy(_bake);
            _bake = null;
        }
    }

    /// <summary>Every surface goo can touch, and the search for the closest point on them.</summary>
    internal class SkinSet
    {
        public readonly List<SkinMesh> Meshes = new List<SkinMesh>();
        public readonly List<GooPlane> Planes = new List<GooPlane>();
        /// <summary>0 fast, 1 normal, 2 exact.</summary>
        public int Detail = 1;
        public int Used, TrisLast, Questions;

        private SkinMesh[] _ready = new SkinMesh[16];
        private int[] _readyAt = new int[16];
        private int _n;

        public bool AnyReady => _n > 0;

        /// <summary>Per emitter: its goo lands on the floor / on Plane Collider planes. Goo without a source on all.</summary>
        public bool[] FloorFor = new bool[0], PlanesFor = new bool[0];

        /// <summary>Does goo of this emitter land on this mesh? (-1: goo without a source lands on all.)</summary>
        public bool Uses(SkinMesh s, int em) => em < 0 || s.For == null || em >= s.For.Length || s.For[em];

        public bool Uses(GooPlane p, int em)
        {
            var f = p.Floor ? FloorFor : PlanesFor;
            return em < 0 || em >= f.Length || f[em];
        }

        private static readonly int[] Limits = { 2500, 10000, 0 };

        public int Most => Limits[Mathf.Clamp(Detail, 0, 2)];

        // a body needs more: on a coarse one drops run apart at the edges of its triangles
        private static readonly int[] CharaLimits = { 8000, 12000, 0 };

        public int MostOf(SkinMesh m) => m.Cha != null ? CharaLimits[Mathf.Clamp(Detail, 0, 2)] : Most;

        /// <summary>Places the meshes. `min`..`max`: where the goo is. `wait`: do not go on before every shape is made.</summary>
        /// <summary>Meshes swapped for others in the last Frame, with goo on them: it is to be put onto the new ones.</summary>
        public readonly List<int> SwappedNow = new List<int>();

        public void Frame(Vector3 min, Vector3 max, bool any, bool wait, bool goo = true)
        {
            _n = 0;
            _anyOut = false;
            SwappedNow.Clear();
            TrisLast = 0;
            Questions = 0;
            if (_nearOf.Length < Meshes.Count) _nearOf = new sbyte[Meshes.Count * 2];
            for (int i = 0; i < Meshes.Count; i++)
            {
                var s = Meshes[i];
                _nearOf[i] = 0;
                if (!s.Alive) continue;
                // a hidden character still carries its goo along
                bool shown = s.Shown;
                if (!shown && !(s.Users > 0 && s.OwnerHidden)) continue;
                bool near = shown && any && s.Near(min, max);
                _nearOf[i] = (sbyte)(near ? 1 : 0);
                if (s.Frame(MostOf(s), wait, near, true, goo)) { if (_pend >= _pending.Length) Array.Resize(ref _pending, _pend * 2); _pending[_pend++] = s; }
                if (s.Swapped) { s.Swapped = false; SwappedNow.Add(i); }
            }
            Finish();
            for (int i = 0; i < Meshes.Count; i++)
            {
                var s = Meshes[i];
                if (!s.Alive || i >= _nearOf.Length || _nearOf[i] != 1 || !s.Ready) continue;
                if (_n >= _ready.Length) { Array.Resize(ref _ready, _n * 2); Array.Resize(ref _readyAt, _n * 2); }
                _ready[_n] = s; _readyAt[_n++] = i;
                TrisLast += s.Triangles;
                if (s.AnyOut) { s.Moved(_steps); _anyOut = true; }
            }
            Used = _n;
        }

        // 0.22.0: outside only
        private bool _anyOut;
        private int _steps;
        /// <summary>In the first look at the surfaces since they were moved: how many looks there are till they are moved again; else 0.</summary>
        public int Fresh;

        /// <summary>After a frame's steps: where the surfaces were in them.</summary>
        public void Remember()
        {
            _steps++;
            if (!_anyOut) return;
            for (int i = 0; i < _n; i++) if (_ready[i].AnyOut) _ready[i].Remember(_steps);
        }

        /// <summary>Is there anything near that this goo only lands on from outside?</summary>
        public bool AnyOutside(int em)
        {
            if (_anyOut) for (int i = 0; i < _n; i++) if (_ready[i].OutOnly(em) && Uses(_ready[i], em)) return true;
            return false;
        }

        public const short OfAll = -2;

        /// <summary>
        /// What free goo that goes from `from` to `to` meets there, as Closest, but goo from inside something that is
        /// outside only goes through it. `side`: see SkinMesh.Meet, `of`: of which mesh when it is 1 (OfAll: of every one); the goo keeps both
        /// from step to step. Any thread.
        /// </summary>
        public bool ClosestFrom(Vector3 from, Vector3 to, float reach, float deep, int fresh, ref sbyte side, ref short of, out GooHit hit, int em)
        {
            hit = new GooHit { Surf = -1, Plane = -1, Dist = float.MaxValue };
            float look = Mathf.Max(reach, deep), best = look;
            bool found = false;
            sbyte after = 0;
            short known = -1;
            Questions++;
            for (int i = 0; i < _n; i++)
            {
                var s = _ready[i];
                if (em >= 0 && !Uses(s, em)) continue;
                bool out1 = s.OutOnly(em);
                float pad = out1 && fresh > 0 ? look + s.Shift : look;
                if (to.x < s.BMin.x - pad || to.y < s.BMin.y - pad || to.z < s.BMin.z - pad || to.x > s.BMax.x + pad || to.y > s.BMax.y + pad || to.z > s.BMax.z + pad) continue;
                Vector3 at, bary, n;
                float d;
                int t;
                if (out1)
                {
                    float along;
                    sbyte mine = side == 1 && of != _readyAt[i] && of != OfAll ? (sbyte)0 : side;
                    bool met = s.Meet(from, to, reach, deep, fresh, ref mine, out t, out at, out bary, out n, out d, out along);
                    if (mine == 2 || after == 0 || (mine == 1 && after == 1 && of == _readyAt[i])) { after = mine; known = (short)_readyAt[i]; }
                    if (!met) continue;
                }
                else
                {
                    Vector3 q = s.ToLocal(to);
                    t = s.Shape.Closest(q, look, out at, out bary, out d);
                    if (t < 0) continue;
                    n = s.Shape.Normal(t);
                    if (Vector3.Dot(q - at, n) < 0f) d = -d;
                    if (d < 0f ? -d > deep : d > reach) continue;
                }
                if (Mathf.Abs(d) >= best) continue;
                best = Mathf.Abs(d);
                found = true;
                hit.Surf = _readyAt[i];
                hit.At = s.MakeAnchor(t, bary, at);
                hit.Point = s.ToWorld(at);
                if (out1 && !s.Skinned) hit.At.N = n;
                hit.Dist = d;
                hit.Normal = s.Rot * n;
            }
            of = side == 1 && after == 1 && of == OfAll ? OfAll : known;
            side = after;
            if (found && CatchesOutside(hit.Surf, em)) { side = 1; of = (short)hit.Surf; }
            return OnPlanes(to, reach, em, ref hit, found);
        }

        // skinned meshes whose points are moved together, on worker threads
        private SkinMesh[] _pending = new SkinMesh[16];
        private sbyte[] _nearOf = new sbyte[16];
        private int _pend;
        private int[] _upTo = new int[17];
        private Action<int, int> _skinAll, _doneAll;

        private void Finish()
        {
            if (_pend == 0) return;
            long t0 = Prof.Now;
            FinishNow();
            Prof.Lap(Prof.SkinWork, t0);
        }

        private void FinishNow()
        {
            if (_upTo.Length < _pend + 1) _upTo = new int[_pend * 2 + 1];
            _upTo[0] = 0;
            for (int k = 0; k < _pend; k++) _upTo[k + 1] = _upTo[k] + _pending[k].ToSkin;
            ParallelFor.Run(_upTo[_pend], _skinAll ?? (_skinAll = SkinAll), 256);
            ParallelFor.Run(_pend, _doneAll ?? (_doneAll = DoneAll), 2);
            for (int k = 0; k < _pend; k++) _pending[k] = null;
            _pend = 0;
        }

        /// <summary>Points from..to of all the meshes waiting, counted one mesh after the other.</summary>
        private void SkinAll(int from, int to)
        {
            int k = 0;
            while (k < _pend - 1 && _upTo[k + 1] <= from) k++;
            for (int i = from; i < to;)
            {
                while (_upTo[k + 1] <= i) k++;
                int end = Math.Min(to, _upTo[k + 1]);
                _pending[k].Skin(i - _upTo[k], end - _upTo[k]);
                i = end;
            }
        }

        private void DoneAll(int from, int to)
        {
            for (int k = from; k < to; k++) _pending[k].Done();
        }

        /// <summary>Bones may have moved since Frame: what goo lies on is where it is now.</summary>
        public void Refresh()
        {
            for (int i = 0; i < Meshes.Count; i++)
            {
                var m = Meshes[i];
                // also those goo may land on next frame: how far their bones were moved late
                if (m.Alive && m.Ready && (m.Users > 0 || (i < _nearOf.Length && _nearOf[i] == 1 && m.Posed)) && (m.Skinned || m.OnBody)) m.Matrices(true);
            }
        }

        /// <summary>Is there anything goo lies on, or could land on, that bones carry?</summary>
        public bool AnyOnBones()
        {
            for (int i = 0; i < Meshes.Count; i++)
            {
                var m = Meshes[i];
                if (!m.Alive) continue;
                if (m.Users > 0 ? m.Skinned || m.OnBody : i < _nearOf.Length && _nearOf[i] == 1 && m.Posed && (m.Skinned || m.OnBody)) return true;
            }
            return false;
        }

        /// <summary>The mesh `surf` was just swapped for another: an anchor on the old one, on the new one.</summary>
        public bool Carry(int surf, ref Anchor a) => surf >= 0 && surf < Meshes.Count && Meshes[surf].Carry(ref a);

        /// <summary>The plane this point lies on, -1 = none.</summary>
        public int PlaneAt(Vector3 p, int em = -1)
        {
            int at = -1;
            float best = 0.02f;
            for (int i = 0; i < Planes.Count; i++)
            {
                if (!Uses(Planes[i], em)) continue;
                float d = Planes[i].Distance(p);
                if (d == float.MaxValue || Mathf.Abs(d) > best) continue;
                best = Mathf.Abs(d);
                at = i;
            }
            return at;
        }

        /// <summary>The closest surface within reach. Behind a surface counts as a hit (below 0) down to `deep`.</summary>
        /// <summary>As before 0.5.0 (for other code built against it): what any goo lands on.</summary>
        public bool Closest(Vector3 p, float reach, float deep, out GooHit hit) => Closest(p, reach, deep, out hit, -1);

        public bool Closest(Vector3 p, float reach, float deep, out GooHit hit, int em) => Nearest(p, reach, deep, out hit, em, false);

        /// <summary>1.0.4: how far any surface of `em` near this box went since the last frame.</summary>
        public float Went(Vector3 min, Vector3 max, int em)
        {
            float most = 0f;
            for (int i = 0; i < _n; i++)
            {
                var s = _ready[i];
                if (!Uses(s, em)) continue;
                float g = s.Gone(), pad = g + 0.05f;
                if (g <= most || max.x < s.BMin.x - pad || max.y < s.BMin.y - pad || max.z < s.BMin.z - pad || min.x > s.BMax.x + pad || min.y > s.BMax.y + pad || min.z > s.BMax.z + pad) continue;
                most = g;
            }
            return most;
        }

        /// <summary>`within`: also from well inside something that is outside only (what lies on it already).</summary>
        public bool Nearest(Vector3 p, float reach, float deep, out GooHit hit, int em, bool within)
        {
            hit = new GooHit { Surf = -1, Plane = -1, Dist = float.MaxValue };
            float look = Mathf.Max(reach, deep), best = look;
            bool found = false;
            Questions++;
            for (int i = 0; i < _n; i++)
            {
                var s = _ready[i];
                if (em >= 0 && !Uses(s, em)) continue;
                if (p.x < s.BMin.x - best || p.y < s.BMin.y - best || p.z < s.BMin.z - best || p.x > s.BMax.x + best || p.y > s.BMax.y + best || p.z > s.BMax.z + best) continue;
                Vector3 q = s.ToLocal(p), at, bary;
                float d;
                int t = s.Shape.Closest(q, best, out at, out bary, out d);
                if (t < 0) continue;
                // outside only: nothing is put on it from inside
                if (_anyOut && !within && d > 0.004f && s.OutOnly(em) && Vector3.Dot(q - at, s.Shape.Normal(s.Shape.Telling(q, t, at, bary, d))) < 0f) continue;
                best = d;
                found = true;
                hit.Surf = _readyAt[i];
                hit.At = s.MakeAnchor(t, bary, at);
                hit.Point = s.ToWorld(at);
                Vector3 n = s.Shape.Normal(t);
                hit.Dist = Vector3.Dot(q - at, n) < 0f ? -d : d;
                hit.Normal = s.Rot * n;
            }
            if (found && (hit.Dist < 0f ? -hit.Dist > deep : hit.Dist > reach)) found = false;
            return OnPlanes(p, reach, em, ref hit, found);
        }

        private bool CatchesOutside(int surf, int em) => surf >= 0 && Meshes[surf].OutOnly(em);

        private bool OnPlanes(Vector3 p, float reach, int em, ref GooHit hit, bool found)
        {
            for (int i = 0; i < Planes.Count; i++)
            {
                var pl = Planes[i];
                if (!Uses(pl, em)) continue;
                float d = pl.Distance(p);
                if (d == float.MaxValue) continue;
                Vector3 n = pl.Normal;
                if (pl.TwoSided && d < 0f) { d = -d; n = -n; }
                if (d > reach || d < -0.25f) continue;
                if (found && Mathf.Abs(hit.Dist) < Mathf.Abs(d) && d > 0f) continue;
                found = true;
                hit.Surf = -1; hit.Plane = i; hit.Point = p - n * d; hit.Normal = n; hit.Dist = d;
                hit.At = new Anchor { P = hit.Point, N = n };
            }
            return found;
        }

        /// <summary>
        /// 0.11.0, for rain: the first surface a drop of `em` (radius `r`) meets on its way from `a` to `b` this step.
        /// Planes and the floor exactly; meshes, only those whose box the way passes, at points at most 1.4 cm apart
        /// as LookAhead looks (behind a surface counts down to 1.8 cm). `at`: how far along, 0..1. Only reads: any thread.
        /// </summary>
        public bool Sweep(Vector3 a, Vector3 b, float r, int em, out GooHit hit, out float at)
        {
            hit = new GooHit { Surf = -1, Plane = -1, Dist = float.MaxValue };
            at = 2f;
            Vector3 move = b - a;
            for (int i = 0; i < Planes.Count; i++)
            {
                var pl = Planes[i];
                if (!Uses(pl, em)) continue;
                Vector3 n = pl.Normal;
                float da = Vector3.Dot(a - pl.Point, n), db = Vector3.Dot(b - pl.Point, n);
                if (pl.TwoSided && da < 0f) { da = -da; db = -db; n = -n; }
                // from behind it, or never within reach of it
                if (da < -0.002f || db > r) continue;
                float t = da <= r ? 0f : (da - r) / (da - db);
                if (t >= at) continue;
                Vector3 p = a + move * t;
                if (pl.Distance(p) == float.MaxValue) continue;
                at = t;
                hit.Surf = -1; hit.Plane = i; hit.Normal = n;
                hit.Point = p - n * Vector3.Dot(p - pl.Point, n);
                hit.Dist = r;
                hit.At = new Anchor { P = hit.Point, N = n };
            }
            const float deep = 0.018f;
            float look = Mathf.Max(r, deep), len = move.magnitude;
            Vector3 lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
            int bits = len > 0.014f ? Mathf.Min(16, Mathf.CeilToInt(len / 0.014f)) : 1;
            for (int i = 0; i < _n; i++)
            {
                var s = _ready[i];
                if (em >= 0 && !Uses(s, em)) continue;
                if (_anyOut && s.OutOnly(em))
                {
                    float pad = look + (Fresh > 0 ? s.Shift : 0f);
                    if (hi.x < s.BMin.x - pad || hi.y < s.BMin.y - pad || hi.z < s.BMin.z - pad || lo.x > s.BMax.x + pad || lo.y > s.BMax.y + pad || lo.z > s.BMax.z + pad) continue;
                    sbyte side = 2;
                    int tr; Vector3 pp, ba, nn; float dd, along;
                    if (!s.Meet(a, b, r, deep, Fresh, ref side, out tr, out pp, out ba, out nn, out dd, out along) || along >= at) continue;
                    at = along;
                    hit.Surf = _readyAt[i]; hit.Plane = -1;
                    hit.At = s.MakeAnchor(tr, ba, pp);
                    hit.Point = s.ToWorld(pp);
                    hit.Dist = dd;
                    hit.Normal = s.Rot * nn;
                    if (!s.Skinned) hit.At.N = nn;
                    continue;
                }
                if (hi.x < s.BMin.x - look || hi.y < s.BMin.y - look || hi.z < s.BMin.z - look || lo.x > s.BMax.x + look || lo.y > s.BMax.y + look || lo.z > s.BMax.z + look) continue;
                for (int k = 1; k <= bits; k++)
                {
                    float t = (float)k / bits;
                    if (t >= at) break;
                    Vector3 p = a + move * t;
                    if (p.x < s.BMin.x - look || p.y < s.BMin.y - look || p.z < s.BMin.z - look || p.x > s.BMax.x + look || p.y > s.BMax.y + look || p.z > s.BMax.z + look) continue;
                    Vector3 q = s.ToLocal(p), pt, bary;
                    float d;
                    int tri = s.Shape.Closest(q, look, out pt, out bary, out d);
                    if (tri < 0) continue;
                    Vector3 nn = s.Shape.Normal(tri);
                    float sd = Vector3.Dot(q - pt, nn) < 0f ? -d : d;
                    if (sd < 0f ? -sd > deep : sd > r) continue;
                    at = t;
                    hit.Surf = _readyAt[i]; hit.Plane = -1;
                    hit.At = s.MakeAnchor(tri, bary, pt);
                    hit.Point = s.ToWorld(pt);
                    hit.Dist = sd;
                    hit.Normal = s.Rot * nn;
                    break;
                }
            }
            return at <= 1f;
        }

        /// <summary>
        /// The closest place on this mesh only. `up`: the side the goo is on now; thin layers have two, and on the way
        /// over them goo does not come out on the other one.
        /// </summary>
        /// <summary>
        /// `within`: something of it is known to be this near (goo that lay there a moment ago): that far is looked first,
        /// which finds the same place with much less searching.
        /// </summary>
        public bool ClosestOn(int surf, Vector3 p, float reach, Vector3 up, out GooHit hit, float within = float.MaxValue)
        {
            hit = new GooHit { Surf = -1, Plane = -1 };
            if (surf < 0 || surf >= Meshes.Count) return false;
            var s = Meshes[surf];
            if (!s.Alive || !s.Ready || !s.Shown) return false;
            Vector3 q = s.ToLocal(p), at, bary;
            float d;
            Questions++;
            int t = -1;
            at = bary = Vector3.zero; d = 0f;
            if (within < reach) t = s.Shape.Closest(q, within, out at, out bary, out d);
            if (t < 0) t = s.Shape.Closest(q, reach, out at, out bary, out d);
            if (t < 0) return false;
            hit.Surf = surf;
            hit.At = s.MakeAnchor(t, bary, at);
            hit.Point = s.ToWorld(at);
            Vector3 n = s.Shape.Normal(t);
            hit.Dist = Vector3.Dot(q - at, n) < 0f ? -d : d;
            hit.Normal = s.Rot * n;
            if (Vector3.Dot(hit.Normal, up) < -0.15f) { hit.Normal = -hit.Normal; hit.Dist = -hit.Dist; s.Turn(ref hit.At); }
            return true;
        }

        internal static unsafe Vector3 ClosestOnTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 bary)
        {
            Vector3 at;
            ClosestOnTri(&p, &a, &b, &c, out at, out bary);
            return at;
        }

        private static void Set(out Vector3 v, float x, float y, float z) { v.x = x; v.y = y; v.z = z; }

        internal static unsafe void ClosestOnTri(Vector3* p, Vector3* a, Vector3* b, Vector3* c, out Vector3 at, out Vector3 bary)
        {
            float abx = b->x - a->x, aby = b->y - a->y, abz = b->z - a->z, acx = c->x - a->x, acy = c->y - a->y, acz = c->z - a->z, apx = p->x - a->x, apy = p->y - a->y, apz = p->z - a->z;
            float d1 = abx * apx + aby * apy + abz * apz, d2 = acx * apx + acy * apy + acz * apz;
            if (d1 <= 0f && d2 <= 0f) { Set(out bary, 1, 0, 0); at = *a; return; }
            float bpx = p->x - b->x, bpy = p->y - b->y, bpz = p->z - b->z;
            float d3 = abx * bpx + aby * bpy + abz * bpz, d4 = acx * bpx + acy * bpy + acz * bpz;
            if (d3 >= 0f && d4 <= d3) { Set(out bary, 0, 1, 0); at = *b; return; }
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            {
                float v = d1 / (d1 - d3);
                Set(out bary, 1 - v, v, 0);
                Set(out at, a->x + abx * v, a->y + aby * v, a->z + abz * v); return;
            }
            float cpx = p->x - c->x, cpy = p->y - c->y, cpz = p->z - c->z;
            float d5 = abx * cpx + aby * cpy + abz * cpz, d6 = acx * cpx + acy * cpy + acz * cpz;
            if (d6 >= 0f && d5 <= d6) { Set(out bary, 0, 0, 1); at = *c; return; }
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            {
                float w = d2 / (d2 - d6);
                Set(out bary, 1 - w, 0, w);
                Set(out at, a->x + acx * w, a->y + acy * w, a->z + acz * w); return;
            }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            {
                float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                Set(out bary, 0, 1 - w, w);
                Set(out at, b->x + (c->x - b->x) * w, b->y + (c->y - b->y) * w, b->z + (c->z - b->z) * w); return;
            }
            float den = 1f / (va + vb + vc);
            float vv = vb * den, ww = vc * den;
            Set(out bary, 1 - vv - ww, vv, ww);
            Set(out at, a->x + abx * vv + acx * ww, a->y + aby * vv + acy * ww, a->z + abz * vv + acz * ww); return;
        }

        public void Dispose()
        {
            foreach (var m in Meshes) m.Dispose();
            Meshes.Clear();
        }
    }
}
