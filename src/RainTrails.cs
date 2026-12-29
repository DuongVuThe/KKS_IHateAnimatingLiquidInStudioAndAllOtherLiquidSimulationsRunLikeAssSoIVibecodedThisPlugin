// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// One dynamic mesh of quads (four points each), rebuilt each frame. Quads left over from an earlier, busier frame
    /// are folded onto one point and drawn as nothing. 16-bit indices: at most 16,000 quads.
    /// </summary>
    internal sealed class QuadMesh
    {
        public const int Most = 16000;

        private readonly string _name;
        private GameObject _go;
        private Mesh _mesh;
        private Material _mat;
        public Vector3[] V = new Vector3[0], N = new Vector3[0];
        public Vector2[] Uv = new Vector2[0], Uv2 = new Vector2[0], Uv3 = new Vector2[0], Uv4 = new Vector2[0];
        public Color[] C = new Color[0];
        private int _cap, _used, _q;
        private Vector3 _min, _max;
        private readonly bool _uv3, _uv4, _byHand;

        /// <summary>`byHand`: no renderer of its own; whoever has it draws Mesh with Mat.</summary>
        public QuadMesh(string name, bool uv3, bool uv4 = false, bool byHand = false) { _name = name; _uv3 = uv3; _uv4 = uv4; _byHand = byHand; }

        public Mesh Mesh => _mesh;
        public Material Mat => _mat;

        public int Count => _q;

        public void Begin() { _q = 0; _min = Vector3.one * 1e9f; _max = -_min; }

        /// <summary>The first point of a new quad, -1 = full.</summary>
        public int Next()
        {
            if (_q >= Most) return -1;
            if (_q >= _cap) Grow(_q + 1);
            return 4 * _q++;
        }

        /// <summary>Room for exactly `n` quads, filled by the caller (on worker threads, each its own); gives how many fit.</summary>
        public int Reserve(int n)
        {
            n = Mathf.Min(n, Most);
            if (n > _cap) Grow(n);
            _q = n;
            return n;
        }

        public void Bound(Vector3 p, float r)
        {
            _min = Vector3.Min(_min, p - new Vector3(r, r, r));
            _max = Vector3.Max(_max, p + new Vector3(r, r, r));
        }

        public void End(Shader shader, Texture tex)
        {
            if (_q == 0 || shader == null) { Hide(); return; }
            for (int k = _q * 4; k < _used * 4; k++) { V[k] = V[0]; N[k] = Vector3.up; Uv2[k] = Vector2.zero; C[k] = Color.clear; }
            _used = _q;
            if (RainTrails.NoUpload) return;
            Show(shader, tex);
            _mesh.vertices = V;
            _mesh.normals = N;
            _mesh.uv = Uv;
            _mesh.uv2 = Uv2;
            if (_uv3) _mesh.uv3 = Uv3;
            if (_uv4) _mesh.uv4 = Uv4;
            _mesh.colors = C;
            var b = new Bounds(); b.SetMinMax(_min, _max);
            _mesh.bounds = b;
        }

        private void Grow(int n)
        {
            int cap = Mathf.Max(256, _cap);
            while (cap < n) cap *= 2;
            cap = Mathf.Min(cap, Most);
            System.Array.Resize(ref V, cap * 4);
            System.Array.Resize(ref N, cap * 4);
            System.Array.Resize(ref Uv, cap * 4);
            System.Array.Resize(ref Uv2, cap * 4);
            if (_uv3) System.Array.Resize(ref Uv3, cap * 4);
            if (_uv4) System.Array.Resize(ref Uv4, cap * 4);
            System.Array.Resize(ref C, cap * 4);
            for (int k = _cap * 4; k < cap * 4; k++) { V[k] = _cap > 0 ? V[0] : Vector3.zero; N[k] = Vector3.up; }
            // the new quads are drawn as nothing until used
            _used = Mathf.Max(_used, _cap);
            _cap = cap;
            if (_mesh != null) Triangles();
        }

        private void Triangles()
        {
            var t = new int[_cap * 6];
            for (int i = 0; i < _cap; i++)
            {
                int a = i * 4, k = i * 6;
                t[k] = a; t[k + 1] = a + 2; t[k + 2] = a + 1;
                t[k + 3] = a + 1; t[k + 4] = a + 2; t[k + 5] = a + 3;
            }
            _mesh.Clear();
            _mesh.vertices = V;
            _mesh.normals = N;
            _mesh.uv = Uv;
            _mesh.uv2 = Uv2;
            if (_uv3) _mesh.uv3 = Uv3;
            if (_uv4) _mesh.uv4 = Uv4;
            _mesh.colors = C;
            _mesh.triangles = t;
        }

        private void Show(Shader shader, Texture tex)
        {
            if (_byHand)
            {
                if (_mesh != null) return;
                _mesh = new Mesh { name = _name };
                _mesh.MarkDynamic();
                _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = _name };
                Triangles();
                return;
            }
            if (_go == null)
            {
                _go = new GameObject(_name) { layer = 10 };
                Object.DontDestroyOnLoad(_go);
                _mesh = new Mesh { name = _name };
                _mesh.MarkDynamic();
                _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var r = _go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = _name };
                if (tex != null) _mat.mainTexture = tex;
                r.sharedMaterial = _mat;
                Triangles();
            }
            if (!_go.activeSelf) _go.SetActive(true);
        }

        public void Hide() { if (_go != null && _go.activeSelf) _go.SetActive(false); }

        /// <summary>0.25.0: when it is drawn; -1: as its shader says.</summary>
        public void Queue(int q) { if (_mat != null && _queue != q) { _queue = q; _mat.renderQueue = q; } }
        private int _queue = -1;

        public void Dispose()
        {
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (_mat != null) Object.Destroy(_mat);
            _go = null; _mesh = null; _mat = null;
        }
    }

    /// <summary>
    /// What rain draws (0.10.1, 0.11.0): the falling drops with their trails, flat strips turned to face whichever camera
    /// draws them (in the shader); the splash pictures standing where drops hit; the wet patches they leave. Built each
    /// frame from RainSet as the goo's splats are made, so they go with bodies like the goo on them.
    /// </summary>
    internal sealed class RainTrails
    {
        private readonly QuadMesh _trails = new QuadMesh("stringgoo_raintrails", true);
        private readonly QuadMesh _splash = new QuadMesh("stringgoo_rainsplash", true, true);
        private readonly QuadMesh _wet = new QuadMesh("stringgoo_wetpatches", true, true);
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();

        /// <summary>Trails drawn in the last frame, splashes and patches, and what making them took (for the tests).</summary>
        public int Count, Heads, Splashes, Patches;
        public float MsLast;
        /// <summary>For the tests: trails, splashes, patches.</summary>
        public readonly float[] MsParts = new float[3];
        /// <summary>For the tests: all is worked out but not handed to the meshes.</summary>
        public static bool NoUpload;

        // the atlas: 16 splash frames of 128x64 in four rows (0-5 into liquid, 6-10 and 11-15 off something hard), then two blots of 120x120
        private const float AtlasPx = 512f;
        private static readonly int[] FirstFrame = { 0, 6, 11 }, Frames = { 6, 5, 5 };
        // where the splash stands in its picture, from the bottom
        private static readonly float[] Ground = { 0.28f, 0.227f, 0.227f };

        public void Build(GooSystem sys, GooRenderer draw)
        {
            _sw.Reset(); _sw.Start();
            var rain = sys.Rain;
            Looks(sys);
            // a sea is as good as solid and writes depth: drops and splashes over it are drawn after it
            int queue = sys.Puddles.SeaQueue();
            _trails.Queue(queue); _splash.Queue(queue);
            BuildTrails(sys, rain, draw.RainTrailShader);
            MsParts[0] = (float)_sw.Elapsed.TotalMilliseconds;
            BuildSplashes(sys, rain, draw.RainSplashShader, draw.RainAtlas);
            MsParts[1] = (float)_sw.Elapsed.TotalMilliseconds - MsParts[0];
            BuildPatches(sys, rain, draw.WetPatchShader, draw.RainAtlas);
            MsLast = (float)_sw.Elapsed.TotalMilliseconds;
            MsParts[2] = MsLast - MsParts[0] - MsParts[1];
        }

        private static Color Tint(GooSystem sys, int em)
        {
            Vector4 cv = sys.ColourOf(em);
            return new Color(cv.x, cv.y, cv.z, cv.w);
        }

        // 0.12.0: each source's look of its drops, splashes and patches, worked out once a frame. Vertex colours are
        // 8-bit, so they get the finished colour (lightened by see-through, then tinted); brightness and scene light
        // go in a uv channel.
        private Color[] _dropCol = new Color[16], _sprCol = new Color[16], _wetTint = new Color[16], _emCol = new Color[16];
        private Vector2[] _dropLit = new Vector2[16], _sprLit = new Vector2[16];
        private float[] _emWet = new float[16];

        private static Color Lighter(Color c, float clear, float amount)
        {
            Color w = Color.Lerp(c, Color.white, 0.6f);
            return Color.Lerp(c, w, Mathf.Clamp01(clear * amount));
        }

        private void Looks(GooSystem sys)
        {
            var es = sys.Emitters;
            if (_emCol.Length < es.Count)
            {
                int n = es.Count * 2;
                _dropCol = new Color[n]; _sprCol = new Color[n]; _wetTint = new Color[n]; _emCol = new Color[n];
                _dropLit = new Vector2[n]; _sprLit = new Vector2[n]; _emWet = new float[n];
            }
            for (int e = 0; e < es.Count; e++)
            {
                var em = es[e];
                Color c = Tint(sys, e);
                float clear = c.a;
                // 0.25.0: spray off the sea is white, however dark the water is
                if (em.IsPuddle && em[Pm.SeaHigh] > 0f) c = Color.Lerp(c, new Color(0.9f, 0.95f, 1f, clear), 0.85f);
                _emCol[e] = c;
                Color d = Lighter(c, clear, 1f);
                _dropCol[e] = new Color(d.r * em[Pm.RainR], d.g * em[Pm.RainG], d.b * em[Pm.RainB], 1f);
                _dropLit[e] = new Vector2(em[Pm.RainBright], em[Pm.RainLight]);
                Color sp = Lighter(c, clear, 1f);
                _sprCol[e] = new Color(sp.r * em[Pm.SprR], sp.g * em[Pm.SprG], sp.b * em[Pm.SprB], 1f);
                _sprLit[e] = new Vector2(em[Pm.SprBright], em[Pm.SprLight]);
                _wetTint[e] = new Color(em[Pm.WetR], em[Pm.WetG], em[Pm.WetB], 1f);
                _emWet[e] = em[Pm.WetAlpha];
            }
        }

        private void BuildTrails(GooSystem sys, RainSet rain, Shader shader)
        {
            Count = Heads = 0;
            var m = _trails;
            m.Begin();
            if (shader == null) { m.Hide(); return; }
            var D = rain.D;
            var es = sys.Emitters;
            for (int i = 0; i < rain.DCount; i++)
            {
                int em = D[i].Em;
                if (em < 0 || em >= es.Count) continue;
                var p = es[em].P;
                Vector3 vel = D[i].V, head = D[i].P;
                float speed = vel.magnitude;
                Vector3 dir = speed > 1e-4f ? vel / speed : Vector3.down;
                var col = _dropCol[em];
                var lit = _dropLit[em];
                int k;
                // the drop itself: a small round dot (Drop drawn size, longer along its fall by Drop stretch)
                float dropA = p[(int)Pm.DropAlpha];
                if (dropA > 0f)
                {
                    k = m.Next();
                    if (k < 0) break;
                    float r = p[(int)Pm.DropLook] * D[i].R, rl = r * Mathf.Max(1f, p[(int)Pm.DropStretch]);
                    m.V[k] = head + dir * rl; m.V[k + 1] = m.V[k]; m.V[k + 2] = head - dir * rl; m.V[k + 3] = m.V[k + 2];
                    m.Uv[k] = new Vector2(-1f, 2f); m.Uv[k + 1] = new Vector2(1f, 2f); m.Uv[k + 2] = new Vector2(-1f, 3f); m.Uv[k + 3] = new Vector2(1f, 3f);
                    var hw = new Vector2(r, dropA);
                    for (int j = 0; j < 4; j++) { m.N[k + j] = dir; m.Uv2[k + j] = hw; m.Uv3[k + j] = lit; m.C[k + j] = col; }
                    m.Bound(head, rl);
                    Heads++;
                }
                // its trail: the way it came in Trail length 30ths of a second, never from above where it started, at most half a metre
                float length = p[(int)Pm.RainStreak], strength = p[(int)Pm.TrailAlpha];
                if (length <= 0f || strength <= 0f || speed < 0.2f) continue;
                float len = Mathf.Min(Mathf.Min(speed * length / 30f, speed * Mathf.Max(0f, D[i].Age)), 0.5f);   // two at a time: the three-value Min makes an array each call
                float half = D[i].R * p[(int)Pm.TrailWidth];
                if (len < 2f * half || half <= 0f) continue;
                k = m.Next();
                if (k < 0) break;
                Vector3 axis = dir * len, tail = head - axis;
                m.V[k] = head; m.V[k + 1] = head; m.V[k + 2] = tail; m.V[k + 3] = tail;
                m.Uv[k] = new Vector2(-1f, 0f); m.Uv[k + 1] = new Vector2(1f, 0f); m.Uv[k + 2] = new Vector2(-1f, 1f); m.Uv[k + 3] = new Vector2(1f, 1f);
                var w = new Vector2(half, strength);
                for (int j = 0; j < 4; j++) { m.N[k + j] = axis; m.Uv2[k + j] = w; m.Uv3[k + j] = lit; m.C[k + j] = col; }
                m.Bound(tail, half);
                Count++;
            }
            m.End(shader, null);
        }

        /// <summary>Where a splash or patch on a mesh is now (it follows the body); false: its mesh is hidden.</summary>
        private static bool Follow(GooSystem sys, int surf, ref Anchor at, ref Vector3 p, ref Vector3 n)
        {
            if (surf < 0) return true;
            if (sys.Hidden(surf)) return false;
            var ms = sys.Strands.Skin.Meshes;
            if (surf >= ms.Count || !ms[surf].Alive) return true;
            Vector3 q, nn;
            if (ms[surf].Where(ref at, out q, out nn)) { p = q; n = nn; }
            return true;
        }

        private void BuildSplashes(GooSystem sys, RainSet rain, Shader shader, Texture tex)
        {
            Splashes = 0;
            var m = _splash;
            m.Begin();
            if (shader == null || tex == null) { m.Hide(); return; }
            var S = rain.S;
            var es = sys.Emitters;
            const float inset = 0.5f / AtlasPx;
            for (int i = 0; i < rain.SCount; i++)
            {
                int em = S[i].Em;
                if (em < 0 || em >= es.Count) continue;
                if (!Follow(sys, S[i].Surf, ref S[i].At, ref S[i].P, ref S[i].N)) continue;
                int kind = Mathf.Clamp(S[i].Kind, 0, 2);
                float t = Mathf.Clamp01(S[i].Age / Mathf.Max(1e-3f, S[i].Life));
                int f = FirstFrame[kind] + Mathf.Min(Frames[kind] - 1, (int)(t * Frames[kind]));
                float x = (f % 4) * 128f, y = (f / 4) * 64f;
                float u0 = x / AtlasPx + inset, u1 = (x + 128f) / AtlasPx - inset, vt = 1f - y / AtlasPx - inset, vb = 1f - (y + 64f) / AtlasPx + inset;
                int k = m.Next();
                if (k < 0) break;
                var col = _sprCol[em];
                // the last fifth of its life it fades
                col.a = es[em][Pm.SprAlpha] * (1f - Mathf.Clamp01((t - 0.8f) / 0.2f));
                var w = new Vector2(0.5f * S[i].Size, Ground[kind]);
                // the normal's length: Splash height
                float tall = Mathf.Max(0.05f, es[em][Pm.SprHeight]);
                Vector3 up = S[i].N.sqrMagnitude > 1e-8f ? S[i].N.normalized * tall : Vector3.up * tall;
                var lit = _sprLit[em];
                for (int j = 0; j < 4; j++) { m.V[k + j] = S[i].P; m.N[k + j] = up; m.Uv2[k + j] = w; m.Uv4[k + j] = lit; m.C[k + j] = col; }
                m.Uv[k] = new Vector2(-1f, 0f); m.Uv[k + 1] = new Vector2(1f, 0f); m.Uv[k + 2] = new Vector2(-1f, 1f); m.Uv[k + 3] = new Vector2(1f, 1f);
                m.Uv3[k] = new Vector2(u0, vb); m.Uv3[k + 1] = new Vector2(u1, vb); m.Uv3[k + 2] = new Vector2(u0, vt); m.Uv3[k + 3] = new Vector2(u1, vt);
                m.Bound(S[i].P, S[i].Size * Mathf.Max(1f, tall));
                Splashes++;
            }
            m.End(shader, tex);
        }

        private GooSystem _sys;
        private System.Action<int, int> _patchPart;
        private int _drawn;

        private void BuildPatches(GooSystem sys, RainSet rain, Shader shader, Texture tex)
        {
            Patches = 0;
            var m = _wet;
            m.Begin();
            if (shader == null || tex == null || rain.WCount == 0) { m.Hide(); return; }
            int n = m.Reserve(rain.WCount);
            _sys = sys; _drawn = 0;
            // each patch its own quad (one that is not drawn now is folded to nothing): on worker threads, as stuck goo follows
            ParallelFor.Run(n, _patchPart ?? (_patchPart = PatchPart), 64);
            _sys = null;
            Patches = _drawn;
            var W = rain.W;
            for (int i = 0; i < n; i++) m.Bound(W[i].P, W[i].Size);
            m.End(shader, tex);
        }

        private void PatchPart(int from, int to)
        {
            var sys = _sys;
            var m = _wet;
            var W = sys.Rain.W;
            var es = sys.Emitters;
            int ne = es.Count, drawn = 0;
            for (int i = from; i < to; i++)
            {
                int k = 4 * i;
                int em = W[i].Em;
                float a = 0f;
                if (em >= 0 && em < ne && Follow(sys, W[i].Surf, ref W[i].At, ref W[i].P, ref W[i].N))
                {
                    float t = W[i].Age / Mathf.Max(1e-3f, W[i].Life);
                    // wet at once, dries over the later part of its life
                    a = _emWet[em] * Mathf.Clamp01(W[i].Age / 0.06f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.7f)));
                }
                if (a <= 0.003f)
                {
                    for (int j = 0; j < 4; j++) { m.V[k + j] = W[i].P; m.Uv2[k + j] = Vector2.zero; m.C[k + j] = Color.clear; }
                    continue;
                }
                Vector3 n = W[i].N.sqrMagnitude > 1e-6f ? W[i].N.normalized : Vector3.up;
                Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(n, t1);
                float c = Mathf.Cos(W[i].Turn), s = Mathf.Sin(W[i].Turn), h = 0.5f * W[i].Size;
                Vector3 u = t1 * c + t2 * s;
                Vector3 ax = u * h, bx = Vector3.Cross(n, u) * h;
                Vector3 o = W[i].P + n * 0.0003f;
                m.V[k] = o - ax - bx; m.V[k + 1] = o + ax - bx; m.V[k + 2] = o - ax + bx; m.V[k + 3] = o + ax + bx;
                float x = W[i].Look * 128f + 4f, y = 260f;
                float u0 = x / AtlasPx, u1 = (x + 120f) / AtlasPx, vt = 1f - y / AtlasPx, vb = 1f - (y + 120f) / AtlasPx;
                m.Uv3[k] = new Vector2(u0, vb); m.Uv3[k + 1] = new Vector2(u1, vb); m.Uv3[k + 2] = new Vector2(u0, vt); m.Uv3[k + 3] = new Vector2(u1, vt);
                var col = _wetTint[em];
                col.a = a;
                // floor, items and clothes go darker when wet (Darkening); bare skin hardly, it shines more
                var e = es[em];
                bool bare = W[i].Bare;
                var look = new Vector2((bare ? 1.6f : 1f) * e[Pm.WetShine], bare ? e[Pm.WetSkinDark] : e[Pm.WetDark]);
                var src = _emCol[em];
                var rg = new Vector2(src.r, src.g);
                var b4 = new Vector2(src.b, 0f);
                for (int j = 0; j < 4; j++) { m.N[k + j] = n; m.Uv[k + j] = look; m.Uv2[k + j] = rg; m.Uv4[k + j] = b4; m.C[k + j] = col; }
                drawn++;
            }
            System.Threading.Interlocked.Add(ref _drawn, drawn);
        }

        public void Hide() { Count = Heads = Splashes = Patches = 0; _trails.Hide(); _splash.Hide(); _wet.Hide(); }

        public void Dispose() { _trails.Dispose(); _splash.Dispose(); _wet.Dispose(); }
    }
}
