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
        private readonly QuadMesh _dots = new QuadMesh("stringgoo_fill", true, true, true), _wall = new QuadMesh("stringgoo_fill_wall", false, false, true), _flat = new QuadMesh("stringgoo_fill_flat", false, false, true);
        private RenderTexture _tex, _tone;
        private CommandBuffer _cb;
        private bool _any;

        private const float PerBlob = 7f;            // texels from blob to blob
        private const int Snap = 64, MostTex = 1024;

        private static readonly int TexId = Shader.PropertyToID("_FillTex"), TexelId = Shader.PropertyToID("_FillTexel"), XId = Shader.PropertyToID("_FillX"), YId = Shader.PropertyToID("_FillY"),
            OwnId = Shader.PropertyToID("_FillOwn"), WallId = Shader.PropertyToID("_FillWall"), OverId = Shader.PropertyToID("_FillOver"), BiasId = Shader.PropertyToID("_FillBias"),
            LightDir = Shader.PropertyToID("_LightDirView"), SceneLight = Shader.PropertyToID("_SceneLight"), FadeId = Shader.PropertyToID("_GooFade");

        /// <summary>For the tests.</summary>
        public int W, H, Dots;
        public bool Any => _any;

        private struct Dab { public Vector2 P, V; public float S, W, Crowd, Gone, Tone, Born, Seed; public Vector2 Dir; public bool Air; public float La, Lb; }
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
                if (weight >= 1f && _made >= 0 && _of == sim && _made == sim.Seen) { _seen = _made; return; }
                _seen = weight >= 1f ? sim.Seen : -1; _made = -1; _of = sim;
            }
            else { _seen = _made = -1; }
            if (sim == null || !fill.Any || weight < 0.002f) return;
            var sh = sim.Shape;
            if (Dots == 0)
            {
                System.Array.Copy(sh.P, _p, FillShape.N); System.Array.Copy(sh.Nrm, _n, FillShape.N);
                _min = sh.Min; _max = sh.Max; _s = sim.S; _gap = sh.Gap; _big = Mathf.Sqrt(Mathf.Max(1e-8f, sh.Area));
                _deep = sim.Depth > 0f;
            }
            float fit = 1f;
            if (Dots > 0)
            {
                // both in one shape between theirs, or one's wall would be seen in the other's goo
                float big = Mathf.Sqrt(Mathf.Max(1e-8f, sh.Area)), mid = Mathf.Lerp(big, _big, _w), was = mid / _big;
                fit = mid / big;
                for (int i = 0; i < Dots; i++) { _dab[i].P *= was; _dab[i].S *= was; _dab[i].La *= was; _dab[i].Lb *= was; }
                for (int i = 0; i < FillShape.N; i++)
                {
                    _p[i] = Vector2.Lerp(sh.P[i], _p[i], _w); _n[i] = Vector2.Lerp(sh.Nrm[i], _n[i], _w).normalized;
                    if (i == 0) _min = _max = _p[0]; else { _min = Vector2.Min(_min, _p[i]); _max = Vector2.Max(_max, _p[i]); }
                }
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
            if (shader == null || (Dots == 0 && !same) || !e.Src.Ok || e.Look.Opacity <= 0.001f) { if (!same) _made = -1; return; }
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
            float size = fill.Size;
            Vector3 o0 = fill.World(_lo), ox = fill.X * (W / _per * size), oy = fill.Y * (H / _per * size);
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
                m.SetVector(DeepId, new Vector4((_max.x - _min.x) * _per / 300f, Mathf.Clamp(e[Pm.FlFolds], 0f, 3f), Mathf.Clamp01(e[Pm.FlTones]), 0.45f * Mathf.Clamp(e[Pm.FlLayer] / 0.6f, 0.5f, 1.5f)));
            }
            m.SetVector(XId, fill.X);
            m.SetVector(YId, fill.Y);
            _any = true;
        }

        private const float Band = 2.4f;
        private const int Squares = 15;
        private readonly Vector2[] _lean = new Vector2[(Squares + 1) * (Squares + 1)];
        /// <summary>Pictures made so far, for the tests.</summary>
        public int Pictures;

        private void Picture(Shader shader)
        {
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
            _wall.Bound(Vector3.zero, 10f);
            _wall.End(shader, null);

            if (_cb == null) _cb = new CommandBuffer { name = GooPlugin.Name + " (fill)" };
            _cb.Clear();
            if (_deep)
            {
                _two[0] = _tex; _two[1] = _tone;
                _cb.SetRenderTarget(_two, _tex);
                _cb.ClearRenderTarget(false, true, Color.clear);
                _cb.DrawMesh(_dots.Mesh, Matrix4x4.identity, _dots.Mat, 0, 3);
                _cb.SetRenderTarget(_tex);
            }
            else
            {
                _cb.SetRenderTarget(_tex);
                _cb.ClearRenderTarget(false, true, Color.clear);
                _cb.DrawMesh(_dots.Mesh, Matrix4x4.identity, _dots.Mat, 0, 0);
            }
            _cb.DrawMesh(_wall.Mesh, Matrix4x4.identity, _wall.Mat, 0, 1);
            var was = RenderTexture.active;
            Graphics.ExecuteCommandBuffer(_cb);
            _tex.GenerateMips();
            RenderTexture.active = was;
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

        /// <summary>In this camera's command buffer; `v`, `light`: the light the goo is drawn with.</summary>
        public void Record(CommandBuffer cb, Vector3 v, Color light)
        {
            if (!_any || _tex == null) return;
            _flat.Mat.SetVector(LightDir, v);
            _flat.Mat.SetColor(SceneLight, light);
            cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            cb.DrawMesh(_flat.Mesh, Matrix4x4.identity, _flat.Mat, 0, _deep ? 4 : 2);
        }

        public void Hide() { _any = false; }

        private void Free()
        {
            if (_tone != null) { _tone.Release(); Object.Destroy(_tone); _tone = null; }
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
            _flat.Begin(); _flat.Dispose();
            if (_cb != null) _cb.Release();
            _cb = null;
        }
    }
}
