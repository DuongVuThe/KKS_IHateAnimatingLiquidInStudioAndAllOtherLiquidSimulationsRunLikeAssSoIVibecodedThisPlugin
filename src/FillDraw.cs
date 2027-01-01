// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.23.0: draws a fill: its blobs go into a texture that lies in the shape's plane, once a frame; one flat piece in the
    /// scene shows it, shaded as the source's goo is and cut off at the wall.
    /// </summary>
    internal sealed class FillDraw
    {
        private readonly QuadMesh _dots = new QuadMesh("stringgoo_fill", true, true, true), _wall = new QuadMesh("stringgoo_fill_wall", false, false, true), _flat = new QuadMesh("stringgoo_fill_flat", false, false, true), _skin = new QuadMesh("stringgoo_fill_skin", true, false, true);
        private RenderTexture _tex, _tone, _whirl;
        private CommandBuffer _cb;
        private bool _any, _goo, _hasSkin, _got;
        private float _grow = 1f;          // how far the balloon has swollen

        private const float PerBlob = 7f;            // texels from blob to blob
        private const int Snap = 64, MostTex = 1024;

        private static readonly int TexId = Shader.PropertyToID("_FillTex"), TexelId = Shader.PropertyToID("_FillTexel"), XId = Shader.PropertyToID("_FillX"), YId = Shader.PropertyToID("_FillY"),
            OwnId = Shader.PropertyToID("_FillOwn"), WallId = Shader.PropertyToID("_FillWall"), OverId = Shader.PropertyToID("_FillOver"), BiasId = Shader.PropertyToID("_FillBias"),
            LightDir = Shader.PropertyToID("_LightDirView"), SceneLight = Shader.PropertyToID("_SceneLight"), FadeId = Shader.PropertyToID("_GooFade");

        /// <summary>For the tests.</summary>
        public int W, H, Dots;
        public bool Any => _any;
        /// <summary>Where it may be, however it is turned round the source's aim.</summary>
        public Bounds Box;
        private Fill _fill;

        private struct Dab { public Vector2 P, V; public float S, W, Crowd, Gone, Tone, Born, Seed; public Vector2 Dir; public bool Air; public float La, Lb; }
        // 1.0.4: whirls in the goo
        private struct Arm { public Vector2 P; public float R, Way, Turn, S, Wind; }
        private Arm[] _arm = new Arm[16];
        private int _arms;
        private readonly QuadMesh _whirls = new QuadMesh("stringgoo_fill_whirls", true, true, true);
        private static readonly int WhirlId = Shader.PropertyToID("_FillWhirl"), StirId = Shader.PropertyToID("_FillStir");
        private Dab[] _dab = new Dab[0];
        private readonly Vector2[] _p = new Vector2[FillShape.N], _n = new Vector2[FillShape.N];
        private Vector2 _min, _max;
        private float _s, _gap, _big, _w;
        private int _seen = -1, _made = -1;
        private FillSim _of;
        // 0.24.0: half a shape, with depth
        private bool _deep;
        private static readonly int ToneId = Shader.PropertyToID("_FillTone"), DeepId = Shader.PropertyToID("_FillDeep");
        private readonly RenderTargetIdentifier[] _two = new RenderTargetIdentifier[2];

        /// <summary>
        /// Takes in what there is to be drawn, at `weight`: in the seam of a recording twice, the pass's own goo and that of the
        /// one before running out. False: nothing new since the last time.
        /// </summary>
        public void Take(Fill fill, float weight, bool more)
        {
            var sim = fill.Sim;
            if (!more)
            {
                Dots = 0; _w = weight;
                _hasSkin = fill.Skin;
                if (weight >= 1f && _made >= 0 && _of == sim && _made == sim.Seen) { _seen = _made; return; }
                _seen = weight >= 1f && sim != null ? sim.Seen : -1; _made = -1; _of = sim; _got = false; _arms = 0;
            }
            else { _seen = _made = -1; }
            if (sim == null || !fill.Shown || weight < 0.002f) return;
            var sh = sim.Shape;
            bool first = !_got;
            _got = true;
            _grow = first ? fill.Sway.Big : Mathf.Lerp(fill.Sway.Big, _grow, _w);
            if (first)
            {
                System.Array.Copy(sh.P, _p, FillShape.N); System.Array.Copy(sh.Nrm, _n, FillShape.N);
                _min = sh.Min; _max = sh.Max; _s = sim.S; _gap = sh.Gap; _big = Mathf.Sqrt(Mathf.Max(1e-8f, sh.Area));
                _deep = sim.Depth > 0f;
            }
            float fit = 1f;
            if (!first)
            {
                // both in one shape between theirs, or one's wall would be seen in the other's goo
                float big = Mathf.Sqrt(Mathf.Max(1e-8f, sh.Area)), mid = Mathf.Lerp(big, _big, _w), was = mid / _big;
                fit = mid / big;
                for (int i = 0; i < Dots; i++) { _dab[i].P *= was; _dab[i].S *= was; _dab[i].La *= was; _dab[i].Lb *= was; }
                for (int i = 0; i < _arms; i++) { _arm[i].P *= was; _arm[i].R *= was; }
                for (int i = 0; i < FillShape.N; i++)
                {
                    _p[i] = Vector2.Lerp(sh.P[i], _p[i], _w); _n[i] = Vector2.Lerp(sh.Nrm[i], _n[i], _w).normalized;
                    if (i == 0) _min = _max = _p[0]; else { _min = Vector2.Min(_min, _p[i]); _max = Vector2.Max(_max, _p[i]); }
                }
            }
            for (int i = 0; _deep && i < sim.Whirls; i++)
            {
                var h = sim.Wh[i];
                if (h.S <= 0.004f) continue;
                if (_arms == _arm.Length) System.Array.Resize(ref _arm, 2 * _arms);
                _arm[_arms++] = new Arm { P = h.P * fit, R = h.R * fit, Way = h.Way, Turn = h.Turn, S = h.S * weight, Wind = h.Wound };
            }
            if (_deep) sim.Airs();
            int air = _deep ? sim.AirN : 0;
            if (_dab.Length < Dots + sim.Count + air) System.Array.Resize(ref _dab, Dots + sim.Count + air + 256);
            var A = sim.A;
            float last = sim.Given ? 0f : -1e9f;
            if (!sim.Given) for (int i = 0; i < sim.Count; i++) if (A[i].Born > last) last = A[i].Born;
            for (int i = 0; i < sim.Count; i++) if (!_deep || A[i].Jet == 0) _dab[Dots++] = new Dab { P = A[i].P * fit, V = A[i].V, S = sim.S * fit, W = weight, Crowd = A[i].Crowd, Gone = 1f - A[i].Fade, Tone = A[i].Tone, Born = Mathf.Max(-4f, A[i].Born - last), Seed = A[i].Seed, Dir = A[i].Dir };
            for (int i = 0; i < air; i++) { var d = sim.Air[i]; _dab[Dots++] = new Dab { P = d.P * fit, S = sim.S * fit, W = weight * d.W, Gone = d.Gone, Tone = d.Tone, Dir = d.D, Air = true, La = d.La * fit, Lb = d.Lb * fit }; }
        }

        private float _per;
        private Vector2 _lo;

        /// <summary>Makes the pictures, once per frame (and only when there is something new).</summary>
        public void Finish(Fill fill, Shader shader)
        {
            _any = false;
            var e = fill.E;
            bool same = _seen >= 0 && _seen == _made && _tex != null && _tex.IsCreated();
            if (!same) _dotted = Dots > 0;
            _goo = _dotted && e.Look.Opacity > 0.001f;
            bool skin = _hasSkin && (_got || same);
            if (shader == null || !(_goo || skin) || !e.Src.Ok) { if (!same) _made = -1; return; }
            if (!same) Picture(shader);
            _made = _seen;

            // the flat piece in the scene
            _flat.Begin();
            // with depth in squares: each corner knows how the back wall leans there
            int cut = _deep ? Squares : 1;
            float all = 1f / cut;
            if (_deep)
                for (int y = 0, k = 0; y <= cut; y++)
                    for (int x = 0; x <= cut; x++, k++) _lean[k] = fill.Sim.Lean(new Vector2(_lo.x + x * all * W / _per, _lo.y + y * all * H / _per));
            float size = fill.Size * _grow;
            Vector3 o0 = fill.At + fill.X * (_lo.x * size) + fill.Y * (_lo.y * size), ox = fill.X * (W / _per * size), oy = fill.Y * (H / _per * size);
            for (int y = 0; y < cut; y++)
                for (int x = 0; x < cut; x++)
                {
                    int f0 = _flat.Next();
                    for (int k = 0; k < 4; k++)
                    {
                        float u = (x + (k & 1)) * all, q = (y + (k >> 1)) * all;
                        Vector3 p = o0 + ox * u + oy * q;
                        _flat.V[f0 + k] = p;
                        _flat.Uv[f0 + k] = new Vector2(u, q);
                        _flat.Uv2[f0 + k] = _deep ? _lean[(y + (k >> 1)) * (cut + 1) + x + (k & 1)] : Vector2.zero;
                        if (x == 0 || y == 0 || x == cut - 1 || y == cut - 1) _flat.Bound(p, 0.01f);
                    }
                }
            _flat.End(shader, null);

            var m = _flat.Mat;
            var look = e.Look;
            look.Apply(m);
            m.SetFloat("_Relief", look.Relief);
            m.SetFloat("_LineWidth", look.LineWidth);
            m.SetFloat("_RimWidth", look.RimWidth);
            m.SetFloat("_GlowWidth", look.GlowWidth);
            m.SetFloat("_Contour", look.Contour);
            m.SetFloat(FadeId, look.Opacity);
            m.SetVector(OwnId, e.Colour);
            m.SetTexture(TexId, _tex);
            m.SetVector(TexelId, new Vector4(1f / W, 1f / H, W, H));
            m.SetFloat(WallId, Band * _s * _per);
            m.SetFloat(OverId, e[Pm.FsOver]);
            m.SetFloat(BiasId, Mathf.Max(0.0005f, look.Bias));
            if (_deep)
            {
                m.SetTexture(ToneId, _tone);
                m.SetFloat(StirId, _arms > 0 ? 1f : 0f);
                m.SetTexture(WhirlId, _arms > 0 ? (Texture)_whirl : Texture2D.blackTexture);
                m.SetVector(DeepId, new Vector4((_max.x - _min.x) * _per / 300f, Mathf.Clamp(e[Pm.FlFolds], 0f, 3f), Mathf.Clamp01(e[Pm.FlTones]), 0.45f * Mathf.Clamp(e[Pm.FlLayer] / 0.6f, 0.5f, 1.5f)));
            }
            if (skin) Skin(fill, shader, o0, ox, oy, same);
            _hasSkin = skin;
            float far = 0f;
            for (int k = 0; k < 4; k++) far = Mathf.Max(far, (o0 + ox * (k & 1) + oy * (k >> 1) - fill.At).magnitude);
            Box = new Bounds(fill.At, Vector3.one * (2f * far));
            _fill = fill;
            _any = true;
        }

        private bool _dotted;

        // ------------------------------------------------------------------ 1.0.4: the skin

        private const int Over = 12, Rows = FillShape.N / 4;
        private static readonly int SkinId = Shader.PropertyToID("_Skin"), SkinId2 = Shader.PropertyToID("_Skin2");
        private readonly Vector2[] _mid = new Vector2[Rows + 2];
        private readonly float[] _hw = new float[Rows + 2];

        /// <summary>
        /// Laid across the shape from its right wall to its left one, row by row from the opening to the far end, a little past
        /// the outline (the picture of the wall cuts it off). Its corners know how far the skin bulges out there, and how it leans.
        /// </summary>
        private void Skin(Fill fill, Shader shader, Vector3 o0, Vector3 ox, Vector3 oy, bool same)
        {
            // nothing new, seen from the same side: it is there already
            if (same && _skinHit == fill.E[Pm.BsHit] && _skinO == o0 && _skinX == ox && _skinY == oy && _skin.Mesh != null && _skin.Count > 0) { Look(fill); return; }
            _skinHit = fill.E[Pm.BsHit]; _skinO = o0; _skinX = ox; _skinY = oy;
            if (_skinHit > 0.5f) Dented(fill, o0, ox, oy, same); else Across(fill, o0, ox, oy);
            _skin.Bound(fill.At, 10f);
            _skin.End(shader, null);
            Look(fill);
        }

        private FillBulge _bulge;
        private bool _bulged;
        private float _skinHit;
        private Vector3 _skinO, _skinX, _skinY;
        private struct Node { public Vector3 V; public Vector2 Uv, Uv2, Uv3; }
        private Node[] _nodes = new Node[0];

        /// <summary>With dents, rows would run outside: squares over all that is inside instead.</summary>
        private void Dented(Fill fill, Vector3 o0, Vector3 ox, Vector3 oy, bool same)
        {
            const int N = FillShape.N;
            if (_bulge == null) _bulge = new FillBulge();
            var b = _bulge;
            if (!same || !_bulged) b.Make(_p, _min, _max);
            _bulged = true;
            float ew = _per / W, eh = _per / H, past = 0.5f * Band * _s;
            // the height of its middle is what counts
            float top = 0f;
            for (int k = 0; k < b.Nx * b.Ny; k++) top = Mathf.Max(top, b.U[k]);
            float broad = Mathf.Max(1e-4f, Mathf.Sqrt(top));
            // open: it ends straight across the opening
            bool open = _gap > 1e-4f;
            Vector2 mid = 0.5f * (_p[0] + _p[N - 1]), side = _p[0] - _p[N - 1];
            float half = 0.5f * side.magnitude + past;
            side = side.sqrMagnitude > 1e-12f ? side.normalized : new Vector2(1f, 0f);
            Vector2 inn = new Vector2(-side.y, side.x);
            if (Vector2.Dot(_p[4] + _p[N - 5] - 2f * mid, inn) < 0f) inn = -inn;
            _skin.Begin();
            float far = 1f / (broad * broad), lean = 0.5f / broad, cutBy = 1f / past;
            if (_nodes.Length < b.Nx * b.Ny) _nodes = new Node[b.Nx * b.Ny + 64];
            for (int y = 0, k = 0; y < b.Ny; y++)
                for (int x = 0; x < b.Nx; x++, k++)
                {
                    float px = b.Lo.x + x * b.Cell, py = b.Lo.y + y * b.Cell, cut = b.In[k] + past;
                    Vector2 uv = new Vector2((px - _lo.x) * ew, (py - _lo.y) * eh);
                    if (open)
                    {
                        Vector2 p = new Vector2(px, py) - mid;
                        float d = Vector2.Dot(p, inn);
                        if (d > -3f * b.Cell && Mathf.Abs(Vector2.Dot(p, side)) < half + b.Cell) cut = Mathf.Min(cut, d);
                    }
                    _nodes[k].V = o0 + ox * uv.x + oy * uv.y; _nodes[k].Uv = uv;
                    _nodes[k].Uv2 = new Vector2(b.U[k] * far, cut * cutBy); _nodes[k].Uv3 = b.Lean[k] * lean;
                }
            for (int y = 0; y < b.Ny - 1; y++)
                for (int x = 0; x < b.Nx - 1; x++)
                {
                    int k = y * b.Nx + x;
                    if (b.In[k] < -past && b.In[k + 1] < -past && b.In[k + b.Nx] < -past && b.In[k + b.Nx + 1] < -past) continue;
                    int quad = _skin.Next();
                    for (int c = 0; c < 4; c++)
                    {
                        int k1 = k + (c & 1) + (c >> 1) * b.Nx;
                        _skin.V[quad + c] = _nodes[k1].V; _skin.Uv[quad + c] = _nodes[k1].Uv; _skin.Uv2[quad + c] = _nodes[k1].Uv2; _skin.Uv3[quad + c] = _nodes[k1].Uv3;
                    }
                }
        }

        private void Across(Fill fill, Vector3 o0, Vector3 ox, Vector3 oy)
        {
            const int N = FillShape.N;
            float ew = _per / W, eh = _per / H, past = 0.9f * Band * _s, broad = 1e-4f;
            // the rows: 0 at the opening, the last one round the far end
            for (int r = 0; r <= Rows; r++)
            {
                int i = Mathf.Min(2 * r, N / 2 - 1);
                _mid[r] = 0.5f * (_p[i] + _p[N - 1 - i]);
                _hw[r] = 0.5f * (_p[i] - _p[N - 1 - i]).magnitude;
                broad = Mathf.Max(broad, _hw[r]);
            }
            _skin.Begin();
            for (int r = -1; r <= Rows; r++)
            {
                int k = Mathf.Max(0, r), i = Mathf.Min(2 * k, N / 2 - 1), j = N - 1 - i;
                Vector2 a = _p[i] - _n[i] * past, b = _p[j] - _n[j] * past, across = _p[i] - _p[j];
                across = across.sqrMagnitude > 1e-12f ? across.normalized : new Vector2(1f, 0f);
                if (r < 0)
                {
                    // over the edge of the opening, unless it is open
                    Vector2 y = new Vector2(across.y, -across.x);
                    if (y.y > 0f) y = -y;
                    y *= _gap > 1e-4f ? 0f : past;
                    // (the wall's band ends straight below it)
                    a = _p[i] + y; b = _p[j] + y;
                }
                // what runs out of it is not behind the skin any more
                else if (r == 0 && _gap > 1e-4f) { a = _p[i] + across * past; b = _p[j] - across * past; }
                // how it gets wider and narrower on the way in
                int k0 = Mathf.Max(0, k - 1), k1 = Mathf.Min(Rows, k + 1);
                Vector2 way = _mid[k1] - _mid[k0];
                float len = Mathf.Max(1e-5f, way.magnitude), opens = (_hw[k1] * _hw[k1] - _hw[k0] * _hw[k0]) / len;
                way /= len;
                for (int c = 0; c <= Over; c++)
                {
                    // closer together at the sides, where it bends away
                    float u = -Mathf.Cos(c * Mathf.PI / Over);
                    Vector2 p = Vector2.Lerp(b, a, 0.5f + 0.5f * u);
                    float x = Vector2.Dot(p - _mid[k], across), q = _hw[k] * _hw[k] - x * x;
                    Vector2 g = (across * (-2f * x) + way * opens) * (0.5f / broad), uv = new Vector2((p.x - _lo.x) * ew, (p.y - _lo.y) * eh), b2 = new Vector2(q / (broad * broad), 1f);
                    Vector3 v = o0 + ox * uv.x + oy * uv.y;
                    // the corners of the four pieces it belongs to
                    for (int side = 0; side < 4; side++)
                    {
                        int px = c - (side & 1), py = r - (side >> 1);
                        if (px < 0 || px >= Over || py < -1 || py >= Rows) continue;
                        int quad = 4 * ((py + 1) * Over + px);
                        while (_skin.Count <= quad / 4) _skin.Next();
                        quad += side;
                        _skin.V[quad] = v; _skin.Uv[quad] = uv; _skin.Uv2[quad] = b2; _skin.Uv3[quad] = g;
                    }
                }
            }
        }

        private void Look(Fill fill)
        {
            var e = fill.E;
            var m = _skin.Mat;
            m.SetTexture(TexId, _tex);
            m.SetVector(TexelId, new Vector4(1f / W, 1f / H, W, H));
            m.SetFloat(OverId, e[Pm.FsOver]);
            m.SetFloat(BiasId, Mathf.Max(0.0005f, e.Look.Bias));
            m.SetFloat("_Light", e.Look.Light);
            float wide = _grow * (1f + fill.Sim.Shape.Grow), thin = Mathf.Lerp(1f, 1f / Mathf.Max(1f, wide * wide), Mathf.Clamp01(e[Pm.BsThin]));
            m.SetVector(SkinId, new Vector4(e[Pm.BsR], e[Pm.BsG], e[Pm.BsB], Mathf.Clamp01(e[Pm.BsSee])));
            m.SetVector(SkinId2, new Vector4(Mathf.Clamp01(e[Pm.BsEdge]), Mathf.Clamp01(e[Pm.BsShine]), thin, 0f));
        }

        private const float Band = 2.4f;
        private const int Squares = 15;
        private readonly Vector2[] _lean = new Vector2[(Squares + 1) * (Squares + 1)];
        /// <summary>Pictures made so far, for the tests.</summary>
        public int Pictures;

        private Shader shader0;
        private void Picture(Shader shader)
        {
            shader0 = shader;
            Pictures++;
            float per = PerBlob / _s, edge = 2.5f * _s;
            float big = Mathf.Max(_max.x - _min.x, _max.y - _min.y) + 2f * edge;
            per = Mathf.Min(per, (MostTex - 2) / big);
            // on whole texels and in few sizes, so that nothing swims or is made anew while the shape changes
            Vector2 lo = new Vector2(Mathf.Floor((_min.x - edge) * per) / per, Mathf.Floor((_min.y - edge) * per) / per);
            int w = Mathf.Min(MostTex, Mathf.CeilToInt(((_max.x + edge - lo.x) * per + 1f) / Snap) * Snap), h = Mathf.Min(MostTex, Mathf.CeilToInt(((_max.y + edge - lo.y) * per + 1f) / Snap) * Snap);
            if (_tex == null || _tex.width < w || _tex.height < h || _tex.width > w + 3 * Snap || _tex.height > h + 3 * Snap)
            {
                Free();
                _tex = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "stringgoo_fill", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            }
            if (!_tex.IsCreated()) _tex.Create();
            if (_deep)
            {
                if (_tone == null) _tone = new RenderTexture(_tex.width, _tex.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "stringgoo_fill_tone", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                if (!_tone.IsCreated()) _tone.Create();
                if (_arms > 0 && _whirl == null) _whirl = new RenderTexture(_tex.width, _tex.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "stringgoo_fill_whirl", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                if (_arms > 0 && !_whirl.IsCreated()) _whirl.Create();
            }
            w = _tex.width; h = _tex.height;
            W = w; H = h; _per = per; _lo = lo;
            float sx = 2f * per / w, sy = 2f * per / h;

            // the blobs, drawn out along their way when they are fast
            _dots.Begin();
            int n = _dots.Reserve(Dots);
            if (_deep) Deep(n, sx, sy, lo);
            else for (int i = 0; i < n; i++)
            {
                Vector2 v = _dab[i].V, a = new Vector2(1f, 0f);
                float sp = v.magnitude, la = 1.55f * _dab[i].S, lb = la, wt = _dab[i].W * Mathf.Lerp(0.95f, 0.5f, _dab[i].Crowd);
                if (sp > 0.01f)
                {
                    float st = 1f + Mathf.Clamp(sp * 1.2f, 0f, 1.6f);
                    a = v / sp;
                    la *= st; lb *= Mathf.Pow(st, -0.35f); wt *= Mathf.Pow(st, -0.6f);
                }
                float cx = (_dab[i].P.x - lo.x) * sx - 1f, cy = (_dab[i].P.y - lo.y) * sy - 1f;
                Vector2 weight = new Vector2(wt, _dab[i].Gone);
                for (int k = 0; k < 4; k++)
                {
                    float u = (k & 1) == 0 ? -1f : 1f, q = k < 2 ? -1f : 1f;
                    float ox = a.x * u * la - a.y * q * lb, oy = a.y * u * la + a.x * q * lb;
                    _dots.V[4 * i + k] = new Vector3(cx + ox * sx, cy + oy * sy, 0.5f);
                    _dots.Uv[4 * i + k] = new Vector2(u, q);
                    _dots.Uv2[4 * i + k] = weight;
                }
            }
            _dots.Bound(Vector3.zero, 10f);
            _dots.End(shader, null);

            // the wall: a band along it, 0 on its inner side, 1 on its outer one
            _wall.Begin();
            float band = Band * _s;
            const int N = FillShape.N, Fine = 3;
            for (int i = 0; i < N * Fine; i++)
            {
                int i0 = i / Fine;
                // the opening: wall on both sides of the hole, where goo is to be seen on its way out
                bool mouth = i0 == N - 1;
                float hole = mouth ? Mathf.Clamp01(2f * _gap / Mathf.Max(1e-5f, (_p[0] - _p[N - 1]).magnitude)) : 0f;
                if (mouth && (i % Fine == 1 || hole > 0.98f)) continue;
                int q = _wall.Next();
                if (q < 0) break;
                for (int k = 0; k < 4; k++)
                {
                    int at = i + (k & 1), j = at / Fine % N;
                    float u = (at % Fine) / (float)Fine;
                    if (mouth) { j = N - 1; u = i % Fine == 0 ? (k & 1) * 0.5f * (1f - hole) : 1f - (1 - (k & 1)) * 0.5f * (1f - hole); }
                    bool outer = k >= 2;
                    // rounder than the pieces the goo runs along; straight at the opening
                    Vector2 a = _p[j], b = _p[(j + 1) % N], mid;
                    if (j == 0 || j >= N - 2) mid = Vector2.Lerp(a, b, u);
                    else
                    {
                        Vector2 z = _p[j - 1], c = _p[(j + 2) % N];
                        mid = a + 0.5f * u * (b - z + u * (2f * z - 5f * a + 4f * b - c + u * (3f * (a - b) + c - z)));
                    }
                    Vector2 nr = Vector2.Lerp(_n[j], _n[(j + 1) % N], u).normalized;
                    Vector2 p = mid - nr * (outer ? band : -band);
                    if (_deep && mouth)
                    {
                        // straight across, and past its ends
                        Vector2 end = (_p[0] - _p[N - 1]).normalized, y = new Vector2(-end.y, end.x);
                        if (y.y < 0f) y = -y;       // the shape's y runs inwards
                        p = mid - y * (outer ? band : -band) + end * (outer ? (u < 0.01f ? -band : u > 0.99f ? band : 0f) : 0f);
                    }
                    _wall.V[q + k] = new Vector3((p.x - lo.x) * sx - 1f, (p.y - lo.y) * sy - 1f, 0.5f);
                    _wall.Uv[q + k] = Vector2.zero;
                    _wall.Uv2[q + k] = new Vector2(outer ? 1f : 0f, 0f);
                }
            }
            // the corners of the opening: between the band along the side and the one straight across
            Vector2 over = (_p[0] - _p[N - 1]).normalized, inw = new Vector2(-over.y, over.x);
            if (inw.y < 0f) inw = -inw;
            for (int c = 0; c < 2; c++)
            {
                int q = _wall.Next(), j = c == 0 ? 0 : N - 1;
                if (q < 0) break;
                for (int k = 0; k < 4; k++)
                {
                    Vector2 p = k == 0 ? _p[j] : k == 1 ? _p[j] - _n[j] * band : _p[j] + (over * (c == 0 ? 1f : -1f) - inw) * band;
                    _wall.V[q + k] = new Vector3((p.x - lo.x) * sx - 1f, (p.y - lo.y) * sy - 1f, 0.5f);
                    _wall.Uv[q + k] = Vector2.zero;
                    _wall.Uv2[q + k] = new Vector2(k == 0 ? 0.5f : 1f, 0f);
                }
            }
            Outside(sx, sy, lo, new Vector2(lo.x + w / per, lo.y + h / per));
            _wall.Bound(Vector3.zero, 10f);
            _wall.End(shader, null);

            if (_deep && _arms > 0) Arms(sx, sy, lo);

            if (_cb == null) _cb = new CommandBuffer { name = GooPlugin.Name + " (fill)" };
            _cb.Clear();
            if (_deep)
            {
                _two[0] = _tex; _two[1] = _tone;
                _cb.SetRenderTarget(_two, _tex);
                _cb.ClearRenderTarget(false, true, Color.clear);
                if (n > 0) _cb.DrawMesh(_dots.Mesh, Matrix4x4.identity, _dots.Mat, 0, 3);
                if (_arms > 0)
                {
                    _whirls.Mat.SetTexture(ToneId, _tone);
                    _whirls.Mat.SetVector(TexelId, new Vector4(1f / w, 1f / h, w, h));
                    _cb.SetRenderTarget(_whirl);
                    _cb.ClearRenderTarget(false, true, Color.clear);
                    _cb.DrawMesh(_whirls.Mesh, Matrix4x4.identity, _whirls.Mat, 0, 7);
                }
                _cb.SetRenderTarget(_tex);
            }
            else
            {
                _cb.SetRenderTarget(_tex);
                _cb.ClearRenderTarget(false, true, Color.clear);
                if (n > 0) _cb.DrawMesh(_dots.Mesh, Matrix4x4.identity, _dots.Mat, 0, 0);
            }
            _cb.DrawMesh(_wall.Mesh, Matrix4x4.identity, _wall.Mat, 0, 1);
            var was = RenderTexture.active;
            Graphics.ExecuteCommandBuffer(_cb);
            _tex.GenerateMips();
            RenderTexture.active = was;
        }

        private readonly float[] _from = new float[FillShape.N], _to = new float[FillShape.N], _cross = new float[FillShape.N];
        private readonly int[] _turn = new int[FillShape.N];

        /// <summary>
        /// 1.0.4: streaks are drawn out further than the wall's band is wide, and their ends came out behind it. So all that
        /// is outside is wall: row by row, what is not near the outline (the band is there) and not inside it.
        /// </summary>
        private void Outside(float sx, float sy, Vector2 lo, Vector2 hi)
        {
            const int N = FillShape.N;
            float row = 0.5f * _s, m = 1.3f * _s;     // the band is at 3/4 there, and still reaches this far across a corner
            // open: goo is to be seen on its way out
            bool open = _gap > 1e-4f;
            Vector2 mouth = 0.5f * (_p[0] + _p[N - 1]);
            float half = 0.5f * (_p[0] - _p[N - 1]).magnitude + Band * _s;
            for (float y0 = lo.y; y0 < hi.y; y0 += row)
            {
                float y1 = Mathf.Min(hi.y, y0 + row), c = 0.5f * (y0 + y1);
                int n = 0, cr = 0;
                for (int i = 0; i < N; i++)
                {
                    Vector2 a = _p[i], b = _p[i + 1 < N ? i + 1 : 0];
                    float ya = a.y, yb = b.y;
                    if ((ya < yb ? yb : ya) < y0 - m || (ya < yb ? ya : yb) > y1 + m) continue;
                    if (ya <= c != yb <= c) { _cross[cr] = a.x + (b.x - a.x) * (c - ya) / (yb - ya); _turn[cr++] = yb > ya ? 1 : -1; }
                    float f = (a.x < b.x ? a.x : b.x) - m, t = (a.x < b.x ? b.x : a.x) + m;
                    // in order, those that touch as one
                    int at = n;
                    while (at > 0 && _from[at - 1] > f) at--;
                    for (int k = n; k > at; k--) { _from[k] = _from[k - 1]; _to[k] = _to[k - 1]; }
                    _from[at] = f; _to[at] = t; n++;
                    int o = 0;
                    for (int k = 1; k < n; k++)
                        if (_from[k] <= _to[o]) { if (_to[k] > _to[o]) _to[o] = _to[k]; }
                        else { o++; _from[o] = _from[k]; _to[o] = _to[k]; }
                    n = o + 1;
                }
                float x = lo.x;
                for (int k = 0; k <= n; k++)
                {
                    float x1 = k < n ? _from[k] : hi.x;
                    if (x1 > x)
                    {
                        float mid = 0.5f * (x + x1);
                        int turns = 0;
                        for (int q = 0; q < cr; q++) if (_cross[q] < mid) turns += _turn[q];
                        if (turns == 0)
                        {
                            if (open && y0 < mouth.y + m && x1 > mouth.x - half && x < mouth.x + half)
                            {
                                Blank(x, Mathf.Min(x1, mouth.x - half), y0, y1, sx, sy, lo);
                                Blank(Mathf.Max(x, mouth.x + half), x1, y0, y1, sx, sy, lo);
                            }
                            else Blank(x, x1, y0, y1, sx, sy, lo);
                        }
                    }
                    if (k < n && _to[k] > x) x = _to[k];
                }
            }
        }

        private void Blank(float x0, float x1, float y0, float y1, float sx, float sy, Vector2 lo)
        {
            if (x1 <= x0) return;
            int q = _wall.Next();
            if (q < 0) return;
            for (int k = 0; k < 4; k++)
            {
                _wall.V[q + k] = new Vector3((((k & 1) == 0 ? x0 : x1) - lo.x) * sx - 1f, ((k < 2 ? y0 : y1) - lo.y) * sy - 1f, 0.5f);
                _wall.Uv[q + k] = Vector2.zero;
                _wall.Uv2[q + k] = new Vector2(1f, 0f);
            }
        }

        /// <summary>1.0.4: each whirl as a square round it; the shader draws its arms, and the streaks of the goo bend them.</summary>
        private void Arms(float sx, float sy, Vector2 lo)
        {
            _whirls.Begin();
            for (int i = 0; i < _arms; i++)
            {
                Arm a = _arm[i];
                int q = _whirls.Next();
                float r = 1.5f * a.R, cx = (a.P.x - lo.x) * sx - 1f, cy = (a.P.y - lo.y) * sy - 1f;
                for (int k = 0; k < 4; k++)
                {
                    float u = (k & 1) == 0 ? -1f : 1f, v = k < 2 ? -1f : 1f;
                    _whirls.V[q + k] = new Vector3(cx + u * r * sx, cy + v * r * sy, 0.5f);
                    _whirls.Uv[q + k] = new Vector2(u, v);
                    _whirls.Uv2[q + k] = new Vector2(a.S, a.Way); _whirls.Uv3[q + k] = new Vector2(a.Turn, a.Wind); _whirls.Uv4[q + k] = Vector2.zero;
                }
            }
            _whirls.Bound(Vector3.zero, 10f);
            _whirls.End(shader0, null);
        }

        /// <summary>
        /// 0.24.0: goo on the back wall is drawn out the way it was stretched last, with a streak of its own tone; goo in the
        /// air along its flight.
        /// </summary>
        private void Deep(int n, float sx, float sy, Vector2 lo)
        {
            for (int i = 0; i < n; i++)
            {
                Dab d = _dab[i];
                Vector2 a = new Vector2(1f, 0f);
                float la, lb, wt = d.W, top;
                if (d.Air)
                {
                    float dl = d.Dir.magnitude;
                    if (dl > 1e-4f) a = d.Dir / dl;
                    la = d.La; lb = d.Lb; top = -1f;
                }
                else
                {
                    float dl = d.Dir.magnitude, st = 1f + 0.75f * Mathf.Clamp01(dl) * Mathf.Clamp01(dl);
                    if (dl > 1e-4f) a = d.Dir / dl;
                    la = 2.65f * 2f * d.S * st; lb = 2.65f * d.S * Mathf.Pow(st, -0.45f);
                    wt *= Mathf.Pow(st, -0.55f) / 8.1f;
                    // what is newer lies on top
                    top = Mathf.Exp(4f * Mathf.Clamp01(1f + d.Born));
                }
                float cx = (d.P.x - lo.x) * sx - 1f, cy = (d.P.y - lo.y) * sy - 1f;
                Vector2 weight = new Vector2(wt, d.Gone), t1 = new Vector2(d.Tone, d.Born), t2 = new Vector2(top, 0.05f * (d.Seed > 0.45f ? 1f : -0.8f));
                for (int k = 0; k < 4; k++)
                {
                    float u = (k & 1) == 0 ? -1f : 1f, q = k < 2 ? -1f : 1f;
                    float ox = a.x * u * la - a.y * q * lb, oy = a.y * u * la + a.x * q * lb;
                    int at = 4 * i + k;
                    _dots.V[at] = new Vector3(cx + ox * sx, cy + oy * sy, 0.5f);
                    _dots.Uv[at] = new Vector2(u, q);
                    _dots.Uv2[at] = weight; _dots.Uv3[at] = t1; _dots.Uv4[at] = t2;
                }
            }
        }

        /// <summary>
        /// In this camera's command buffer; `v`, `light`: the light the goo is drawn with. `cam`: a mirror's or an item's
        /// camera; what is flat and faces the studio camera would be seen from its edge there, so it turns to this one.
        /// </summary>
        public void Record(CommandBuffer cb, Vector3 v, Color light, Camera cam = null)
        {
            if (!_any || _tex == null) return;
            Matrix4x4 turn = cam != null ? _fill.TurnedTo(cam) : Matrix4x4.identity;
            Vector3 side = turn.MultiplyVector(_fill.X);
            cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            if (_hasSkin)
            {
                var m = _skin.Mat;
                m.SetVector(XId, side);
                m.SetVector(YId, _fill.Y);
                m.SetVector(LightDir, v);
                m.SetColor(SceneLight, light);
                // its far side, behind the goo
                cb.DrawMesh(_skin.Mesh, turn, m, 0, 5);
            }
            if (_goo)
            {
                _flat.Mat.SetVector(XId, side);
                _flat.Mat.SetVector(YId, _fill.Y);
                _flat.Mat.SetVector(LightDir, v);
                _flat.Mat.SetColor(SceneLight, light);
                cb.DrawMesh(_flat.Mesh, turn, _flat.Mat, 0, _deep ? 4 : 2);
            }
            if (_hasSkin) { cb.DrawMesh(_skin.Mesh, turn, _skin.Mat, 0, 5); cb.DrawMesh(_skin.Mesh, turn, _skin.Mat, 0, 6); }
        }

        public void Hide() { _any = false; }

        private void Free()
        {
            if (_tone != null) { _tone.Release(); Object.Destroy(_tone); _tone = null; }
            if (_whirl != null) { _whirl.Release(); Object.Destroy(_whirl); _whirl = null; }
            if (_tex == null) return;
            _tex.Release();
            Object.Destroy(_tex);
            _tex = null;
        }

        public void Dispose()
        {
            _any = false;
            Free();
            _dots.Begin(); _dots.Dispose();
            _wall.Begin(); _wall.Dispose();
            _whirls.Begin(); _whirls.Dispose();
            _flat.Begin(); _flat.Dispose();
            _skin.Begin(); _skin.Dispose();
            if (_cb != null) _cb.Release();
            _cb = null;
        }
    }
}
