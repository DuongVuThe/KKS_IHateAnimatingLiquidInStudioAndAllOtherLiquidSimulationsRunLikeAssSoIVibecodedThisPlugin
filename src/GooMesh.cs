// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// The goo of one emitter as a camera-facing mesh, so any shader can draw it.
    ///
    /// The same splats the built-in renderer uses are added up on a screen grid here, and the grid is cut at the
    /// same threshold (marching squares). Points sit at the goo's own depth, bulged towards the camera, so items in
    /// front hide it and lit shaders see a rounded surface. Built once per frame for the studio camera.
    /// </summary>
    internal class GooMesh
    {
        private GameObject _go;
        private MeshRenderer _rend;
        private Mesh _mesh;
        private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<Vector4> _tan = new List<Vector4>();
        private readonly List<Color> _c = new List<Color>();
        private readonly List<int> _t = new List<int>();

        private float[] _f = new float[0], _z = new float[0], _w = new float[0], _r = new float[0], _near = new float[0], _h = new float[0], _s = new float[0];
        // 0.21.0: the goo behind the nearest one, as in the shaders: it fills what the nearest leaves empty round itself
        private float[] _bz = new float[0], _bw = new float[0], _br = new float[0], _bs = new float[0], _bh = new float[0];
        private int[] _at = new int[0], _ex = new int[0], _ey = new int[0];
        private int _gw, _gh;

        public readonly List<Splat> Splats = new List<Splat>();
        public int Triangles => _t.Count / 3;
        public int Vertices => _v.Count;
        /// <summary>KK: more than a mesh can hold there (65,000 corners); some of it was left out.</summary>
        public bool Full;
        private const int MaxVerts = 65000;
        public Material Shown => _rend != null && _rend.enabled ? _rend.sharedMaterial : null;

        public void Hide() { if (_rend != null) _rend.enabled = false; }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_go != null) Object.Destroy(_go);
            _mesh = null; _go = null; _rend = null;
        }

        private void Make(int layer)
        {
            if (_go != null) return;
            _go = new GameObject("stringgoo_mesh");
            Object.DontDestroyOnLoad(_go);
            _go.layer = layer;
#if KKS
            _mesh = new Mesh { name = "StringGoo", indexFormat = IndexFormat.UInt32 };
#else
            // Unity 5.6 has 16-bit indices only
            _mesh = new Mesh { name = "StringGoo" };
#endif
            _mesh.MarkDynamic();
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _rend = _go.AddComponent<MeshRenderer>();
            _rend.shadowCastingMode = ShadowCastingMode.On;
            _rend.receiveShadows = true;
        }

        private struct Proj { public float x, y, d, ux, uy, vx, vy, bx, by, lx, ly, lim, rad, hole, weight, white, film; }

        public void Build(Camera cam, Material mat, float detail, float uvScale, float iso, float range, float bias)
        {
            Make(10);
            if (Splats.Count == 0 || cam == null) { _mesh.Clear(); _rend.enabled = false; return; }

            // a grid over the goo's part of the screen; a cell is a fixed share of the picture's height
            float rows = 300f * Mathf.Clamp(detail, 0.2f, 2.5f), least = Mathf.Max(1.1f, GooRenderer.MinPixels(iso));
            Matrix4x4 view = cam.worldToCameraMatrix;
            float py = Mathf.Abs(cam.projectionMatrix.m11) * 0.5f * rows, px = py;       // cells per unit at distance 1
            float halfW = 0.5f * rows * cam.aspect + 4f, halfH = 0.5f * rows + 4f;
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            int count = Splats.Count;
            if (_pr.Length < count) _pr = new Proj[Mathf.NextPowerOfTwo(count)];
            var pr = _pr;
            _n0 = count;
            for (int i = 0; i < count; i++)
            {
                pr[i] = new Proj();
                var s = Splats[i];
                // an item's material cannot be see-through in parts: there, what turns see-through gets thinner
                if (s.hole < 0f) { s.radius *= Mathf.Sqrt(Mathf.Max(0f, 1f + s.hole)); s.hole = 0f; }
                pr[i].rad = s.radius; pr[i].hole = s.hole; pr[i].weight = s.weight; pr[i].white = s.white; pr[i].film = s.layer > 0.1f && s.layer < 0.9f ? 1f : 0f;
                Vector3 p = view.MultiplyPoint3x4(s.pos);
                float d = -p.z;
                pr[i].d = d;
                if (d < cam.nearClipPlane) { pr[i].d = -1f; continue; }
                float k = px / d;
                pr[i].x = p.x * k; pr[i].y = p.y * k;
                // the two half axes of the splat on screen, as in GooCommon.cginc
                float ax = 1f, ay = 0f, la = 1f, lb = 1f;
                Vector3 m = view.MultiplyVector(s.nrm);
                float l = Mathf.Sqrt(m.x * m.x + m.y * m.y);
                if (s.flat < -0.001f && l > 1e-4f) { ax = m.x / l; ay = m.y / l; la = Mathf.Max(1f, -s.flat * l); }
                else if (s.flat > 0.001f && l > 1e-4f) { ax = m.x / l; ay = m.y / l; la = Mathf.Lerp(1f, Mathf.Max(0.28f, Mathf.Abs(m.z)), s.flat); }
                la *= s.radius * k; lb *= s.radius * k;
                if (s.flat > 0.001f)
                {
                    // lying on a surface it leans with it: how much further away per cell to the right and up
                    float nz = m.z >= 0f ? Mathf.Max(m.z, 0.15f) : Mathf.Min(m.z, -0.15f);
                    pr[i].lx = s.flat * m.x / nz / k; pr[i].ly = s.flat * m.y / nz / k; pr[i].lim = 2.5f * s.radius;
                }
                // thinner than a cell would fall through the grid
                la = Mathf.Max(la, least); lb = Mathf.Max(lb, least);
                pr[i].ux = ax / la; pr[i].uy = ay / la; pr[i].vx = -ay / lb; pr[i].vy = ax / lb;
                pr[i].bx = Mathf.Abs(ax) * la + Mathf.Abs(ay) * lb; pr[i].by = Mathf.Abs(ay) * la + Mathf.Abs(ax) * lb;
                x0 = Mathf.Min(x0, pr[i].x - pr[i].bx); x1 = Mathf.Max(x1, pr[i].x + pr[i].bx);
                y0 = Mathf.Min(y0, pr[i].y - pr[i].by); y1 = Mathf.Max(y1, pr[i].y + pr[i].by);
            }
            x0 = Mathf.Max(x0, -halfW); x1 = Mathf.Min(x1, halfW); y0 = Mathf.Max(y0, -halfH); y1 = Mathf.Min(y1, halfH);
            if (x1 <= x0 || y1 <= y0) { _mesh.Clear(); _rend.enabled = false; return; }
            int ox = Mathf.FloorToInt(x0) - 1, oy = Mathf.FloorToInt(y0) - 1;
            _gw = Mathf.CeilToInt(x1) + 2 - ox; _gh = Mathf.CeilToInt(y1) + 2 - oy;
            int cells = _gw * _gh;
            if (_f.Length < cells)
            {
                _f = new float[cells]; _z = new float[cells]; _w = new float[cells]; _r = new float[cells]; _near = new float[cells]; _h = new float[cells]; _s = new float[cells];
                _bz = new float[cells]; _bw = new float[cells]; _br = new float[cells]; _bs = new float[cells]; _bh = new float[cells];
                _at = new int[cells]; _ex = new int[cells]; _ey = new int[cells];
            }
            System.Array.Clear(_f, 0, cells); System.Array.Clear(_z, 0, cells); System.Array.Clear(_w, 0, cells); System.Array.Clear(_r, 0, cells); System.Array.Clear(_s, 0, cells);
            System.Array.Clear(_bz, 0, cells); System.Array.Clear(_bw, 0, cells); System.Array.Clear(_br, 0, cells); System.Array.Clear(_bs, 0, cells); System.Array.Clear(_bh, 0, cells);
            for (int i = 0; i < cells; i++) { _near[i] = 1e6f; _at[i] = -1; _ex[i] = -1; _ey[i] = -1; }

            _ox = ox; _oy = oy; _range = range;
            for (_pass = 0; _pass < 2; _pass++) ParallelFor.Run(_gh, _fill ?? (_fill = Fill), 24);
            _iso = iso; _bias = bias;
            ParallelFor.Run(_gh, _done ?? (_done = Finish), 24);
            Mesh(cam, view, mat, px, ox, oy, iso, uvScale);
        }

        private Proj[] _pr = new Proj[0];
        private int _n0;
        private int _ox, _oy, _pass;
        private float _range;
        private float _iso, _bias;
        private System.Action<int, int> _fill, _done;

        /// <summary>Adds up the splats in rows from..to of the grid; a thread per band of rows.</summary>
        private void Fill(int from, int to)
        {
            int pass = _pass, ox = _ox, oy = _oy;
            float range = _range;
            var pr = _pr;
                int count = _n0;
                for (int i = 0; i < count; i++)
                {
                    if (pr[i].d < 0f || pr[i].y + pr[i].by - oy < from || pr[i].y - pr[i].by - oy > to) continue;
                    var q = pr[i];
                    if (pass == 0 && q.hole > 0f) continue;
                    int ax = Mathf.Max(0, Mathf.FloorToInt(q.x - q.bx) - ox), bx = Mathf.Min(_gw - 1, Mathf.CeilToInt(q.x + q.bx) - ox);
                    int ay = Mathf.Max(from, Mathf.FloorToInt(q.y - q.by) - oy), by = Mathf.Min(to - 1, Mathf.CeilToInt(q.y + q.by) - oy);
                    for (int y = ay; y <= by; y++)
                    {
                        float dy = y + oy - q.y;
                        int row = y * _gw;
                        for (int x = ax; x <= bx; x++)
                        {
                            float dx = x + ox - q.x;
                            float a = dx * q.ux + dy * q.uy, b = dx * q.vx + dy * q.vy;
                            float d2 = a * a + b * b;
                            if (d2 >= 1f) continue;
                            int c = row + x;
                            float far = q.d + Mathf.Clamp(dx * q.lx + dy * q.ly, -q.lim, q.lim);
                            if (pass == 0)
                            {
                                if (d2 < (q.film > 0f ? 0.12f : 0.98f) && far < _near[c]) _near[c] = far;
                                continue;
                            }
                            float behind = far - _near[c] - 1.5f * q.rad - 0.08f * q.film;
                            float k = (1f - d2) * (1f - d2);
                            if (behind > range)
                            {
                                if (q.hole > 0f) _bh[c] += k * q.hole;
                                else { float bw = k * q.weight; _bs[c] += bw; _bz[c] += bw * far; _bw[c] += bw * q.white; _br[c] += bw * q.rad; }
                                k *= Mathf.Clamp01(2f - behind / range);
                            }
                            if (q.hole > 0f) { _f[c] -= k * q.hole * Mathf.Max(1f, _f[c]); continue; }
                            float w = k * q.weight;
                            _f[c] += w; _s[c] += w; _z[c] += w * far; _w[c] += w * q.white; _r[c] += w * q.rad;
                        }
                    }
                }

        }

        /// <summary>Height towards the camera: the goo's own depth, in front of what it lies on, bulged by how thick the field is.</summary>
        private void Finish(int from, int to)
        {
            float iso = _iso, bias = _bias;
            int end = to * _gw;
            for (int c = from * _gw; c < end; c++)
            {
                if (_bs[c] > 1e-6f && _f[c] < iso)
                {
                    float bf = _bs[c] - _bh[c] * Mathf.Max(1f, _bs[c]);
                    if (bf >= iso) { _f[c] = bf; _s[c] = _bs[c]; _z[c] = _bz[c]; _w[c] = _bw[c]; _r[c] = _br[c]; }
                }
                if (_s[c] <= 1e-6f) { _h[c] = 0f; continue; }
                float f = _f[c];
                float sum = _s[c];
                float r = _r[c] / sum, z = _z[c] / sum;
                if (z > 0f) z -= bias + 0.45f * r;
                _z[c] = z; _r[c] = r; _w[c] = _w[c] / sum;
                _h[c] = z > 0f ? -z + 0.75f * r * Mathf.Sqrt(Mathf.Clamp(f - 0.5f * iso, 0f, 1.6f)) : 0f;
            }

        }

        private void Mesh(Camera cam, Matrix4x4 view, Material mat, float px, int ox, int oy, float iso, float uvScale)
        {
            _v.Clear(); _n.Clear(); _uv.Clear(); _c.Clear(); _t.Clear(); _tan.Clear();
            Matrix4x4 inv = view.inverse;
            Vector3 cr = inv.MultiplyVector(Vector3.right), cu = inv.MultiplyVector(Vector3.up), cb = inv.MultiplyVector(Vector3.forward);
            Vector3 eye = cam.transform.position;
            var g = new Cut { px = px, ox = ox, oy = oy, iso = iso, eye = eye, cr = cr, cu = cu, cb = cb, uv = 1f / Mathf.Max(0.005f, uvScale) };

            int gw = _gw;
            var ff = _f;
            for (int y = 0; y < _gh - 1; y++)
                for (int x = 0; x < gw - 1; x++)
                {
                    int c = y * gw + x;
                    if (ff[c] <= iso && ff[c + 1] <= iso && ff[c + gw] <= iso && ff[c + gw + 1] <= iso) continue;
                    bool a = _f[c] > iso, b = _f[c + 1] > iso, d = _f[c + _gw] > iso, e = _f[c + _gw + 1] > iso;
                    // round the cell: corners that are in, crossings between in and out
                    int n = 0;
                    if (a) _ring[n++] = Corner(ref g, x, y);
                    if (a != b) _ring[n++] = Edge(ref g, x, y, true);
                    if (b) _ring[n++] = Corner(ref g, x + 1, y);
                    if (b != e) _ring[n++] = Edge(ref g, x + 1, y, false);
                    if (e) _ring[n++] = Corner(ref g, x + 1, y + 1);
                    if (e != d) _ring[n++] = Edge(ref g, x, y + 1, true);
                    if (d) _ring[n++] = Corner(ref g, x, y + 1);
                    if (d != a) _ring[n++] = Edge(ref g, x, y, false);
                    for (int k = 2; k < n; k++) { _t.Add(_ring[0]); _t.Add(_ring[k]); _t.Add(_ring[k - 1]); }
                }

            _mesh.Clear();
#if !KKS
            Full = _v.Count > MaxVerts;
            if (Full)
            {
                // what does not fit is left out, whole triangles at a time
                int w = 0;
                for (int i = 0; i + 2 < _t.Count; i += 3)
                    if (_t[i] < MaxVerts && _t[i + 1] < MaxVerts && _t[i + 2] < MaxVerts) { _t[w++] = _t[i]; _t[w++] = _t[i + 1]; _t[w++] = _t[i + 2]; }
                _t.RemoveRange(w, _t.Count - w);
                _v.RemoveRange(MaxVerts, _v.Count - MaxVerts); _n.RemoveRange(MaxVerts, _n.Count - MaxVerts); _uv.RemoveRange(MaxVerts, _uv.Count - MaxVerts);
                _tan.RemoveRange(MaxVerts, _tan.Count - MaxVerts); _c.RemoveRange(MaxVerts, _c.Count - MaxVerts);
            }
#endif
            if (_t.Count == 0) { _rend.enabled = false; return; }
            _mesh.SetVertices(_v);
            _mesh.SetNormals(_n);
            _mesh.SetUVs(0, _uv);
            _mesh.SetTangents(_tan);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t, 0);
            _mesh.RecalculateBounds();
            if (_rend.sharedMaterial != mat) _rend.sharedMaterial = mat;
            _rend.enabled = true;
        }

        private readonly int[] _ring = new int[8];


        private struct Cut { public float px, iso, uv; public int ox, oy; public Vector3 eye, cr, cu, cb; }

        private int Corner(ref Cut g, int x, int y)
        {
            int c = y * _gw + x;
            if (_at[c] >= 0) return _at[c];
            return _at[c] = Put(ref g, x, y, _h[c], Slope(ref g, x, y), _w[c], _f[c]);
        }

        private int Edge(ref Cut g, int x, int y, bool across)
        {
            int c = y * _gw + x, o = across ? c + 1 : c + _gw;
            var memo = across ? _ex : _ey;
            if (memo[c] >= 0) return memo[c];
            float t = Mathf.Clamp01((g.iso - _f[c]) / (_f[o] - _f[c]));
            bool cin = _f[c] > g.iso;
            int i = cin ? c : o;                                  // depth from the side that is goo
            float fx = x + (across ? t : 0f), fy = y + (across ? 0f : t);
            Vector3 s = Slope(ref g, i % _gw, i / _gw);
            // the rim turns away from the camera
            Vector2 outw = across ? new Vector2(cin ? 1f : -1f, 0f) : new Vector2(0f, cin ? 1f : -1f);
            s.x += outw.x * 1.2f; s.y += outw.y * 1.2f;
            float rim = -_z[i];
            return memo[c] = Put(ref g, fx, fy, rim, s, _w[i], g.iso);
        }

        /// <summary>The way the surface faces, in view space before normalizing.</summary>
        private Vector3 Slope(ref Cut g, int x, int y)
        {
            int c = y * _gw + x;
            float h = _h[c];
            float l = x > 0 && _f[c - 1] > 0.05f ? _h[c - 1] : h, r = x < _gw - 1 && _f[c + 1] > 0.05f ? _h[c + 1] : h;
            float b = y > 0 && _f[c - _gw] > 0.05f ? _h[c - _gw] : h, t = y < _gh - 1 && _f[c + _gw] > 0.05f ? _h[c + _gw] : h;
            float cell = Mathf.Max(1e-6f, _z[c] / g.px);
            return new Vector3(Mathf.Clamp(-(r - l) / (2f * cell), -3f, 3f), Mathf.Clamp(-(t - b) / (2f * cell), -3f, 3f), 1f);
        }

        private int Put(ref Cut g, float x, float y, float h, Vector3 slope, float white, float f)
        {
            float d = -h, k = d / g.px;
            float vx = (x + g.ox) * k, vy = (y + g.oy) * k;
            Vector3 p = g.eye + g.cr * vx + g.cu * vy - g.cb * d;
            Vector3 n = (g.cr * slope.x + g.cu * slope.y + g.cb * slope.z).normalized;
            _v.Add(p);
            _n.Add(n);
            // the texture lies in the world, so it does not swim with the camera
            Vector3 a = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            _uv.Add(new Vector2(p.x + 0.5f * p.z, p.y + 0.5f * p.z) * g.uv);
            Vector3 tan = Vector3.Cross(n, g.cu).normalized;
            _tan.Add(new Vector4(tan.x, tan.y, tan.z, 1f));
            _c.Add(new Color(white, Mathf.Clamp01(f), a.y, 1f));
            return _v.Count - 1;
        }
    }
}
