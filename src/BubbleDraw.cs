// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.14.0: draws the bubbles of BubbleSet: one quad each, the furthest first. They go over the goo (right after it, in
    /// the same command buffer); those of a source whose look has a render queue are drawn by a renderer at that queue.
    /// 0.15.0: with Use the goo's shader they are shaded as the goo is, or are balls with its item's material (BubbleBalls).
    /// </summary>
    internal sealed class BubbleDraw
    {
        private static readonly int LightDir = Shader.PropertyToID("_LightDirView"), SceneLight = Shader.PropertyToID("_SceneLight"), Xray = Shader.PropertyToID("_GooXray"), GooLight = Shader.PropertyToID("_GooLight");

        private sealed class Queued { public int Queue; public QuadMesh M; public bool Used; }

        private readonly QuadMesh _over = new QuadMesh("stringgoo_bubbles", true, true, true);
        private readonly List<Queued> _queued = new List<Queued>();
        private readonly List<BubbleBalls> _balls = new List<BubbleBalls>();
        private int[] _order = new int[64];
        private float[] _far = new float[64];

        /// <summary>Bubbles drawn in the last frame, and those of them drawn as goo and as balls (for the tests).</summary>
        public int Count, AsGoo, AsBalls;

        public bool Any => Count > 0;
        public bool InView(Plane[] planes) => _over.Count > 0 && _over.Mesh != null && GeometryUtility.TestPlanesAABB(planes, _over.Mesh.bounds);

        public void Build(GooSystem sys, Camera cam)
        {
            var foam = sys.Foam;
            var shader = sys.Draw.BubbleShader;
            if (foam.Count == 0 || shader == null) { if (Count > 0) Hide(); return; }
            Count = AsGoo = AsBalls = 0;
            foam.Follow(sys);
            foam.FollowSources(sys);

            int n = 0;
            var es = sys.Emitters;
            if (_order.Length < foam.Count) { _order = new int[foam.B.Length]; _far = new float[foam.B.Length]; }
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero, look = cam != null ? cam.transform.forward : Vector3.forward;
            for (int i = 0; i < foam.Count; i++)
            {
                int em = foam.B[i].Em;
                if (em < 0 || em >= es.Count || foam.B[i].Now <= 0f) continue;
                if (foam.B[i].St == 2 && sys.Hidden(foam.B[i].Surf)) continue;
                _order[n] = i;
                _far[n++] = -Vector3.Dot(foam.B[i].P - eye, look);
            }
            SortKeys.Sort(_far, _order, n);

            _over.Begin();
            for (int q = 0; q < _queued.Count; q++) _queued[q].Used = false;
            while (_balls.Count < es.Count) _balls.Add(new BubbleBalls());
            for (int q = 0; q < _balls.Count; q++) _balls[q].Begin();
            for (int o = 0; o < n; o++)
            {
                ref Bubble b = ref foam.B[_order[o]];
                var e = es[b.Em];
                var k = e.Look;
                // 0.15.0: as the goo is drawn
                bool goo = e[Pm.BbGoo] > 0.5f;
                if (goo && sys.MatOf(b.Em) != null)
                {
                    _balls[b.Em].Add(ref b, cam, e[Pm.MeshDetail], e[Pm.UvScale], Wobble(ref b));
                    Count++; AsBalls++;
                    continue;
                }
                if (k.Opacity <= 0.001f) continue;
                var m = k.Queue >= 0f && sys.Draw.CanPlace ? At(Mathf.RoundToInt(k.Queue)) : _over;
                int v = m.Next();
                if (v < 0) break;
                Vector4 c = e.Colour;
                var col = new Color(c.x, c.y, c.z, k.Opacity);
                var shape = new Vector3(b.Now, b.Pop, b.Seed);
                var u2 = new Vector2(Wobble(ref b), e[Pm.BbFill]);
                var u3 = new Vector2(e[Pm.BbRim], e[Pm.BbGlint]);
                var u4 = new Vector2(e[Pm.BbContour], Pack(k.Line));
                if (goo)
                {
                    // how see-through the goo is where it is thin, and (below 0) whose look it has
                    u3 = new Vector2(c.w, 0f);
                    u4.x = -1f - b.Em;
                    if (AsGoo++ == 0) System.Array.Clear(_put, 0, _put.Length);
                    if (b.Em < Looks && !_put[b.Em]) { _put[b.Em] = true; PutLook(b.Em, k); }
                }
                float l = 1f + Mathf.Clamp01(k.Light);
                for (int j = 0; j < 4; j++) { m.V[v + j] = b.P; m.N[v + j] = shape; m.Uv2[v + j] = u2; m.Uv3[v + j] = u3; m.Uv4[v + j] = u4; m.C[v + j] = col; }
                m.Uv[v] = new Vector2(-l, -l); m.Uv[v + 1] = new Vector2(l, -l); m.Uv[v + 2] = new Vector2(-l, l); m.Uv[v + 3] = new Vector2(l, l);
                m.Bound(b.P, 2f * b.Now + (goo ? 0.01f : 0f));
                Count++;
            }
            if (AsGoo > 0) SendLooks();
            for (int q = 0; q < _balls.Count; q++) _balls[q].End(sys.MatOf(q));
            _over.End(shader, null);
            for (int q = _queued.Count - 1; q >= 0; q--)
            {
                var x = _queued[q];
                if (!x.Used) { x.M.Dispose(); _queued.RemoveAt(q); continue; }
                x.M.End(shader, null);
                if (x.M.Mat != null) x.M.Mat.renderQueue = x.Queue;
            }
        }

        /// <summary>It trembles as it comes, then hardly.</summary>
        private static float Wobble(ref Bubble b) => (0.012f + 0.05f * Mathf.Exp(-4f * b.Age)) * Mathf.Sin(b.Age * (17f + 9f * b.Seed) + b.Seed * 6.2831853f);

        // ------------------------------------------------------------------ 0.15.0: the goo's look, for the bubble shader

        /// <summary>As many sources as there can be; the shader's arrays are this long.</summary>
        private const int Looks = 100;
        private const int Parts = 10;
        private readonly Vector4[][] _look = new Vector4[Parts][];
        private readonly bool[] _put = new bool[Looks];
        private static readonly int[] LookId = new int[Parts];

        /// <summary>One source's look, in the order GooBubble.shader reads it. Colours as Material.SetColor and SetVector give them to the goo's shader.</summary>
        private void PutLook(int em, GooLook k)
        {
            if (_look[0] == null) for (int i = 0; i < Parts; i++) { _look[i] = new Vector4[Looks]; LookId[i] = Shader.PropertyToID("_BbLook" + i); }
            _look[0][em] = new Vector4(k.Iso, k.EdgeSoft, k.Relief, k.Fresnel);
            _look[1][em] = new Vector4(k.AlphaHead, k.AlphaTail, k.FresnelPow, k.Shade);
            _look[2][em] = new Vector4(k.Spec, k.SpecSize, k.Light, k.LineWidth);
            _look[3][em] = new Vector4(k.LineAlpha, k.Clarity, k.Rim, k.RimWidth);
            _look[4][em] = new Vector4(k.Glint, k.GlintSize, k.Glow, k.GlowWidth);
            _look[5][em] = new Vector4(k.Head.r, k.Head.g, k.Head.b, k.Contour);
            _look[6][em] = new Vector4(k.Tail.r, k.Tail.g, k.Tail.b, 0f);
            _look[7][em] = Sent(k.ShadeCol);
            _look[8][em] = Sent(k.Line);
            _look[9][em] = Sent(k.SpecCol);
        }

        private static Vector4 Sent(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        private void SendLooks()
        {
            for (int i = 0; i < Parts; i++) Shader.SetGlobalVectorArray(LookId[i], _look[i]);
        }

        private QuadMesh At(int queue)
        {
            foreach (var x in _queued)
                if (x.Queue == queue)
                {
                    if (!x.Used) { x.Used = true; x.M.Begin(); }
                    return x.M;
                }
            var q = new Queued { Queue = queue, M = new QuadMesh("stringgoo_bubbles_" + queue, true, true), Used = true };
            q.M.Begin();
            _queued.Add(q);
            return q.M;
        }

        private static float Pack(Color c) => Mathf.Round(Mathf.Clamp01(c.r) * 255f) * 65536f + Mathf.Round(Mathf.Clamp01(c.g) * 255f) * 256f + Mathf.Round(Mathf.Clamp01(c.b) * 255f);

        /// <summary>Over the goo, in this camera's command buffer; `v`, `light`: the light the goo is drawn with.</summary>
        public void Record(CommandBuffer cb, Vector3 v, Color light)
        {
            foreach (var x in _queued) Light(x.M.Mat, v, light);
            if (_over.Count == 0 || _over.Mesh == null) return;
            Light(_over.Mat, v, light);
            cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            cb.DrawMesh(_over.Mesh, Matrix4x4.identity, _over.Mat, 0, 0);
        }

        private static void Light(Material m, Vector3 v, Color light)
        {
            if (m == null) return;
            m.SetVector(LightDir, v);
            m.SetVector(SceneLight, light);
            m.SetVector(GooLight, Sent(light));
            m.SetFloat(Xray, GooRenderer.TestXray);
        }

        public void Hide()
        {
            Count = AsGoo = AsBalls = 0;
            _over.Begin(); _over.Hide();
            foreach (var x in _queued) x.M.Hide();
            foreach (var x in _balls) x.Hide();
        }

        public void Dispose()
        {
            Count = 0;
            _over.Begin(); _over.Dispose();
            foreach (var x in _queued) x.M.Dispose();
            _queued.Clear();
            foreach (var x in _balls) x.Dispose();
            _balls.Clear();
        }
    }
}
