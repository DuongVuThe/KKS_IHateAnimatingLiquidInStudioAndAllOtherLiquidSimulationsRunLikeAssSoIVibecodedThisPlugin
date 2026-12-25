// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.7.0: the goo of one batch put into the scene at a render queue. The goo itself is made earlier in the same
    /// render (GooRenderer, before the opaque pass) into an image and a depth image; this renderer only lays them over
    /// the screen when Unity reaches its queue, so it is sorted with everything else (by queue, then by distance).
    ///
    /// Its bounds are the goo's, set once a frame: culling and sorting go by them. Any camera but the one the goo was
    /// made for draws nothing (mirrors, probes, other plugins' cameras).
    /// </summary>
    internal sealed class GooPlacer : MonoBehaviour
    {
        /// <summary>The camera the goo is made for.</summary>
        public static Camera Cam;
        /// <summary>For the tests: images made since start (the screen and a capture of another size must not make new ones every frame).</summary>
        public static int Allocations;

        private static readonly int OnId = Shader.PropertyToID("_GooOn"), RectId = Shader.PropertyToID("_GooRect");
        private static readonly int ImgId = Shader.PropertyToID("_GooImage"), DepId = Shader.PropertyToID("_GooDepthImage"), DepthOnId = Shader.PropertyToID("_GooDepthOn");
        private static readonly Vector2[] Corners = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1) };

        private Mesh _mesh;
        private MeshRenderer _r;
        private Material _m;
        private MaterialPropertyBlock _pb;
        // two sizes kept: the screen and a capture of another size, rendered in turn
        private readonly RenderTexture[] _img = new RenderTexture[2], _dep = new RenderTexture[2];
        private readonly int[] _used = new int[2];
        private int _tick;

        public bool Shown { get; private set; }
        public int Queue => _m != null ? _m.renderQueue : -1;
        public Bounds Box => _mesh != null ? _mesh.bounds : default(Bounds);

        public static GooPlacer Make(Shader shader)
        {
            var go = new GameObject("stringgoo_place") { layer = 10 };
            DontDestroyOnLoad(go);
            var p = go.AddComponent<GooPlacer>();
            p._mesh = new Mesh { name = "StringGooPlace" };
            p._mesh.vertices = new Vector3[6];
            p._mesh.uv = Corners;
            p._mesh.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            go.AddComponent<MeshFilter>().sharedMesh = p._mesh;
            p._r = go.AddComponent<MeshRenderer>();
            p._r.shadowCastingMode = ShadowCastingMode.Off;
            p._r.receiveShadows = false;
            p._r.lightProbeUsage = LightProbeUsage.Off;
            p._r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            p._r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            p._m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "StringGooPlace" };
            p._r.sharedMaterial = p._m;
            p._pb = new MaterialPropertyBlock();
            p.Hide();
            return p;
        }

        /// <summary>Where the goo is this frame (world): what the camera culls and sorts it by.</summary>
        public void SetBox(Bounds b) { if (_mesh != null) _mesh.bounds = b; }

        /// <summary>The image and depth image of this size, made once and kept.</summary>
        public void Pick(int w, int h, out RenderTexture img, out RenderTexture dep)
        {
            int s = -1;
            for (int i = 0; i < 2; i++)
                if (_img[i] != null && _img[i].width == w && _img[i].height == h && _img[i].IsCreated()) s = i;
            if (s < 0)
            {
                s = _img[0] == null ? 0 : _img[1] == null ? 1 : _used[0] <= _used[1] ? 0 : 1;
                Free(s);
                _img[s] = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "StringGooImage", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                _dep[s] = new RenderTexture(w, h, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { name = "StringGooDepth", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                _img[s].Create(); _dep[s].Create();
                Allocations++;
            }
            _used[s] = ++_tick;
            img = _img[s]; dep = _dep[s];
        }

        /// <summary>Drawn in this render, at this queue, from these images.</summary>
        public void Show(Camera cam, Vector4 rect, RenderTexture img, RenderTexture dep, int queue, bool depth)
        {
            Cam = cam;
            _m.renderQueue = Mathf.Clamp(queue, 1000, 5000);
            _m.SetTexture(ImgId, img);
            _m.SetTexture(DepId, dep);
            _m.SetVector(RectId, rect);
            _m.SetFloat(DepthOnId, depth ? 1f : 0f);
            _pb.SetFloat(OnId, 1f);
            _r.SetPropertyBlock(_pb);
            Shown = true;
        }

        public void Hide()
        {
            if (_r == null) return;
            _pb.SetFloat(OnId, 0f);
            _r.SetPropertyBlock(_pb);
            Shown = false;
        }

        // called for every camera about to draw it; the goo's own camera is turned on again in its onPreRender
        private void OnWillRenderObject()
        {
            if (Camera.current != Cam) Hide();
        }

        private void Free(int s)
        {
            if (_img[s] != null) { _img[s].Release(); Destroy(_img[s]); }
            if (_dep[s] != null) { _dep[s].Release(); Destroy(_dep[s]); }
            _img[s] = _dep[s] = null;
        }

        public void Kill()
        {
            Free(0); Free(1);
            if (_mesh != null) Destroy(_mesh);
            if (_m != null) Destroy(_m);
            _mesh = null; _m = null;
            Destroy(gameObject);
        }
    }
}
