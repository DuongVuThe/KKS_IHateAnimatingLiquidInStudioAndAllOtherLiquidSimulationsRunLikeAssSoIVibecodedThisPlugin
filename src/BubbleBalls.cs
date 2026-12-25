// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.15.0: the bubbles of one source as round balls in one mesh, drawn with the material of the item its goo is drawn
    /// with (GooMesh does the goo), so any shader works. A popping one breaks into a few tiny balls that fly out and shrink.
    /// </summary>
    internal sealed class BubbleBalls
    {
        private GameObject _go;
        private MeshRenderer _rend;
        private Mesh _mesh;
        private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<Vector4> _tan = new List<Vector4>();
        private readonly List<Color> _c = new List<Color>();
        private readonly List<int> _t = new List<int>();

        private const int MaxVerts = 65000;        // KK: no more corners in a mesh
        private const int Bits = 6;                // balls a burst one breaks into

        public int Vertices => _v.Count;
        public Material Shown => _rend != null && _rend.enabled ? _rend.sharedMaterial : null;
        public Bounds Box => _rend != null ? _rend.bounds : new Bounds();

        public void Begin() { _v.Clear(); _n.Clear(); _uv.Clear(); _tan.Clear(); _c.Clear(); _t.Clear(); }

        public void Add(ref Bubble b, Camera cam, float detail, float uvScale, float wobble)
        {
            float uv = 1f / Mathf.Max(0.005f, uvScale);
            if (b.Pop < 0f) { Ball(b.P, b.Now, b.Seed, wobble, Fine(cam, b.P, b.Now, detail), uv); return; }
            float t = Mathf.Clamp01(b.Pop / BubbleSet.PopTime), grow = 1f - (1f - t) * (1f - t);
            float r = 0.17f * b.Now * (1f - t);
            if (r < 1e-5f) return;
            for (int k = 0; k < Bits; k++)
            {
                // evenly round it, turned by its own number
                float y = 1f - (2f * k + 1f) / Bits, s = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), a = 2.399963f * k + 6.2831853f * b.Seed;
                Vector3 way = new Vector3(Mathf.Cos(a) * s, y, Mathf.Sin(a) * s);
                Ball(b.P + way * (b.Now * (0.85f + 0.7f * grow)), r * (0.7f + 0.6f * Mathf.Repeat(b.Seed * 7f + 0.37f * k, 1f)), b.Seed, 0f, Mathf.Min(1, Fine(cam, b.P, r, detail)), uv);
            }
        }

        /// <summary>How finely a ball is cut: by how big it is on the screen.</summary>
        private static int Fine(Camera cam, Vector3 p, float r, float detail)
        {
            if (cam == null) return 2;
            float d = Mathf.Max(0.01f, Vector3.Dot(p - cam.transform.position, cam.transform.forward));
            float share = detail * r * Mathf.Abs(cam.projectionMatrix.m11) / (cam.orthographic ? 1f : d);      // of half the picture's height
            return share > 0.06f ? 3 : share > 0.012f ? 2 : 1;
        }

        private void Ball(Vector3 p, float r, float seed, float wobble, int fine, float uv)
        {
            Vector3[] u; int[] tri;
            Unit(fine, out u, out tri);
            int at = _v.Count;
#if !KKS
            if (at + u.Length > MaxVerts) return;
#endif
            // it trembles along an axis of its own
            float a = seed * 40f, h = Mathf.Cos(seed * 91f), s = Mathf.Sqrt(Mathf.Max(0f, 1f - h * h));
            Vector3 axis = new Vector3(Mathf.Cos(a) * s, h, Mathf.Sin(a) * s);
            float side = 1f - 0.5f * wobble, along = 1.5f * wobble;
            float su = seed * 7.3f, sv = seed * 3.1f;
            for (int i = 0; i < u.Length; i++)
            {
                Vector3 n = u[i], q = (n * side + axis * (along * Vector3.Dot(n, axis))) * r;
                _v.Add(p + q);
                _n.Add(n);
                // its texture goes along with it
                _uv.Add(new Vector2((q.x + 0.5f * q.z) * uv + su, (q.y + 0.5f * q.z) * uv + sv));
                Vector3 tan = Mathf.Abs(n.y) < 0.99f ? new Vector3(n.z, 0f, -n.x).normalized : Vector3.right;
                _tan.Add(new Vector4(tan.x, tan.y, tan.z, 1f));
                _c.Add(new Color(1f, 1f, Mathf.Abs(n.y), 1f));
            }
            for (int i = 0; i < tri.Length; i++) _t.Add(at + tri[i]);
        }

        public void End(Material mat)
        {
            if (_t.Count == 0 || mat == null) { Hide(); return; }
            if (_go == null)
            {
                _go = new GameObject("stringgoo_balls") { layer = 10 };
                Object.DontDestroyOnLoad(_go);
#if KKS
                _mesh = new Mesh { name = "StringGooBalls", indexFormat = IndexFormat.UInt32 };
#else
                _mesh = new Mesh { name = "StringGooBalls" };
#endif
                _mesh.MarkDynamic();
                _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _rend = _go.AddComponent<MeshRenderer>();
                _rend.shadowCastingMode = ShadowCastingMode.On;
                _rend.receiveShadows = true;
            }
            _mesh.Clear();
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

        public void Hide() { if (_rend != null) _rend.enabled = false; }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_go != null) Object.Destroy(_go);
            _mesh = null; _go = null; _rend = null;
        }

        // ------------------------------------------------------------------ a ball of radius 1

        private static readonly Vector3[][] UnitV = new Vector3[4][];
        private static readonly int[][] UnitT = new int[4][];

        /// <summary>An icosahedron whose triangles are cut in four `fine` times: 42, 162 or 642 corners.</summary>
        private static void Unit(int fine, out Vector3[] v, out int[] t)
        {
            fine = Mathf.Clamp(fine, 0, 3);
            if (UnitV[fine] == null) Make(fine);
            v = UnitV[fine]; t = UnitT[fine];
        }

        private static void Make(int fine)
        {
            const float g = 1.618034f;
            var v = new List<Vector3>
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var t = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int f = 0; f < fine; f++)
            {
                var half = new Dictionary<long, int>();
                var n = new List<int>(t.Count * 4);
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Half(v, half, a, b), bc = Half(v, half, b, c), ca = Half(v, half, c, a);
                    n.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = n;
            }
            // seen from outside
            for (int i = 0; i < t.Count; i += 3)
                if (Vector3.Dot(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]), v[t[i]]) < 0f) { int q = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = q; }
            UnitV[fine] = v.ToArray(); UnitT[fine] = t.ToArray();
        }

        private static int Half(List<Vector3> v, Dictionary<long, int> known, int a, int b)
        {
            long key = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
            int i;
            if (known.TryGetValue(key, out i)) return i;
            v.Add((v[a] + v[b]).normalized);
            return known[key] = v.Count - 1;
        }
    }
}
