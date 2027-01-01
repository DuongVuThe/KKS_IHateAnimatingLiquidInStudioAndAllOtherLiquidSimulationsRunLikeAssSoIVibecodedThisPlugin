// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>One camera-facing splat; must match GooCommon.cginc (16 floats).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Splat
    {
        public Vector3 pos;
        public float radius;
        public Vector3 nrm;
        public float flat;
        public float white, weight, hole, layer;
        public Vector4 col;
    }

    /// <summary>
    /// Draws the goo: splats into an off-screen field, then one pass that cuts the field into goo.
    ///
    /// Everything that depends on the camera is worked out in onPreRender of that very render, because a
    /// screenshot or a video export renders the same camera again, at another size, several times a frame.
    /// The splats themselves are filled once per frame (GooSystem), so all those renders show the same goo.
    /// </summary>
    internal class GooRenderer
    {
        private const CameraEvent At = CameraEvent.AfterForwardAlpha;
        /// <summary>0.7.0: goo drawn at a render queue is made here, before the opaque pass (the depth texture is ready).</summary>
        private const CameraEvent Early = CameraEvent.BeforeForwardOpaque;

        public Splat[] Splats = new Splat[4096];
        /// <summary>Of each splat: the goo source it is of (-1: none), whose look it is drawn with.</summary>
        public short[] Em = new short[4096];
        public int Count;

        /// <summary>
        /// Splats of sources that look alike, drawn together: they melt into each other in one field. Sources that look
        /// different are drawn one after the other, the furthest first. With one look (the usual case) there is one
        /// batch and it is drawn straight from Splats, as before 0.5.0.
        /// </summary>
        private sealed class Batch
        {
            public readonly GooLook Look = new GooLook();
            public Splat[] S = new Splat[1024];
            public int N;
            public ComputeBuffer Buf;
            public Material Field, Comp;
            public float Depth;
            /// <summary>0.7.0: its renderer when its look has a render queue.</summary>
            public GooPlacer Placer;
        }

        private readonly List<Batch> _batches = new List<Batch>();
        private int _nb;                         // batches in use this frame
        private int[] _batchOf = new int[130];   // emitter + 1 -> its batch
        private int[] _fill = new int[8];
        private bool _split;                     // more than one batch has splats: drawn from the batches
        private int _only;                       // not split: the batch that has the goo
        private readonly GooLook _one = new GooLook();
        private readonly List<Batch> _order = new List<Batch>();

        /// <summary>For the tests: batches drawn last frame (1 = all goo in one field).</summary>
        public int Batches => _split ? _order.Count : Count > 0 ? 1 : 0;

        private ComputeBuffer _buffer;
        private Material _field, _composite;
        private CommandBuffer _cb, _cbEarly;
        private Camera _cam, _earlyCam;
        private Shader _place;
        private bool _loaded, _ok;
        private Light _light;
        private float _nextLight;
        private int _lightSeen = -1;
        private float _auto = 1f, _nextAuto;

        private static readonly int NearStr = Shader.PropertyToID("_GooNearStr"), NearPool = Shader.PropertyToID("_GooNearPool");
        private static readonly int FieldStr = Shader.PropertyToID("_GooFieldStr"), FieldPool = Shader.PropertyToID("_GooFieldPool");
        private static readonly int NearId = Shader.PropertyToID("_GooNear"), FieldId = Shader.PropertyToID("_GooField");
        private static readonly int TexelId = Shader.PropertyToID("_GooFieldTexel");
        private static readonly int ColStr = Shader.PropertyToID("_GooColStr"), ColPool = Shader.PropertyToID("_GooColPool"), ColId = Shader.PropertyToID("_GooColour");
        // 0.21.0: the goo behind the nearest one, drawn first
        private static readonly int BackStr = Shader.PropertyToID("_GooBackStr"), BackPool = Shader.PropertyToID("_GooBackPool"), BackId = Shader.PropertyToID("_GooBack");
        private static readonly int BackColStr = Shader.PropertyToID("_GooBackColStr"), BackColPool = Shader.PropertyToID("_GooBackColPool"), BackColId = Shader.PropertyToID("_GooBackCol");
        private static readonly int BackGoneStr = Shader.PropertyToID("_GooBackGoneStr"), BackGonePool = Shader.PropertyToID("_GooBackGonePool"), BackGoneId = Shader.PropertyToID("_GooBackGone");
        private readonly RenderTargetIdentifier[] _four = new RenderTargetIdentifier[4], _six = new RenderTargetIdentifier[6];
        private static readonly int GoneStr = Shader.PropertyToID("_GooGoneStr"), GonePool = Shader.PropertyToID("_GooGonePool"), GoneId = Shader.PropertyToID("_GooGone");
        /// <summary>For the tests: batches of the last render that had goo turning see-through.</summary>
        public int GoneBatches;

        public bool Ok => _ok;
        /// <summary>0.7.0: a look's render queue can be used (the shader that places goo loaded).</summary>
        public bool CanPlace => _place != null;
        private bool Queued(GooLook k) => _place != null && k.Queue >= 0f;
        /// <summary>For the tests: renderers placing goo at a render queue now.</summary>
        public int Placers { get { int n = 0; foreach (var x in _batches) if (x.Placer != null) n++; return n; } }
        public IEnumerable<GooPlacer> AllPlacers() { foreach (var x in _batches) if (x.Placer != null) yield return x.Placer; }
        public string Problem = "";
        public int LastW, LastH;
        internal static float TestXray;            // 1 = nothing hides goo, for the tests

        /// <summary>0.10.0: the shader puddles are drawn with (null: not in the bundle).</summary>
        public Shader PuddleShader;
        /// <summary>0.20.0: the same for puddles with a Draw order of their own.</summary>
        public Shader PuddleLate;
        /// <summary>0.25.0: puddles with Sea waves, the picture of their foam, and its lace.</summary>
        public Shader SeaShader, SeaLate, SeaFoam;
        public Texture2D SeaLace;
        public Shader RainTrailShader;
        /// <summary>0.11.0: rain's splash pictures and wet patches, and the pictures they are cut from.</summary>
        public Shader RainSplashShader, WetPatchShader;
        public Texture2D RainAtlas;
        /// <summary>0.14.0: the bubbles of BUBBLES.</summary>
        public Shader BubbleShader;
        /// <summary>0.23.0: goo in flat shapes (FILL), and the sources that have some now (null: none).</summary>
        public Shader FillShader;
        public List<Emitter> Fills;

        /// <summary>`cam`: not the studio camera; the flat shapes turn to it.</summary>
        private void RecordFills(CommandBuffer cb, Vector3 v, Color light, Camera cam = null)
        {
            for (int i = 0; i < Fills.Count; i++) { var d = Fills[i].Fill.Drawn; if (d != null && d.Any) d.Record(cb, v, light, cam); }
        }

        public bool Load()
        {
            if (_loaded) return _ok;
            _loaded = true;
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("stringgoo.unity3d"))
                {
                    var bytes = new byte[s.Length];
                    int at = 0;
                    while (at < bytes.Length) at += s.Read(bytes, at, bytes.Length - at);
                    var bundle = AssetBundle.LoadFromMemory(bytes);
                    var f = bundle.LoadAsset<Shader>("GooField");
                    var c = bundle.LoadAsset<Shader>("GooComposite");
                    if (f == null || c == null || !f.isSupported || !c.isSupported)
                        Problem = "the shaders did not load or are not supported here";
                    else
                    {
                        _field = new Material(f) { hideFlags = HideFlags.HideAndDontSave };
                        _composite = new Material(c) { hideFlags = HideFlags.HideAndDontSave };
                        _ok = true;
                        // 0.7.0: without it, goo with a render queue is drawn last as before
                        var pl = bundle.LoadAsset<Shader>("GooPlace");
                        _place = pl != null && pl.isSupported && _composite.passCount > 3 ? pl : null;
                        if (_place == null) GooPlugin.Log.LogWarning("The shader for render queues did not load; goo is drawn last");
                        // 0.10.0: the water of a puddle source
                        var pu = bundle.LoadAsset<Shader>("GooPuddle");
                        PuddleShader = pu != null && pu.isSupported ? pu : null;
                        var pl2 = bundle.LoadAsset<Shader>("GooPuddleLate");
                        PuddleLate = pl2 != null && pl2.isSupported ? pl2 : null;
                        var s1 = bundle.LoadAsset<Shader>("GooSea"); var s2 = bundle.LoadAsset<Shader>("GooSeaLate"); var s3 = bundle.LoadAsset<Shader>("GooSeaFoam");
                        SeaLace = bundle.LoadAsset<Texture2D>("SeaFoam");
                        if (s1 != null && s1.isSupported && s3 != null && s3.isSupported && SeaLace != null)
                        {
                            SeaShader = s1; SeaLate = s2 != null && s2.isSupported ? s2 : null; SeaFoam = s3;
                            SeaLace.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        }
                        else GooPlugin.Log.LogWarning("The sea's shaders did not load; puddles with Sea waves are drawn as plain water");
                        if (PuddleShader == null) GooPlugin.Log.LogWarning("The puddle shader did not load; puddles are not drawn");
                        var rt = bundle.LoadAsset<Shader>("GooRainTrail");
                        RainTrailShader = rt != null && rt.isSupported ? rt : null;
                        if (RainTrailShader == null) GooPlugin.Log.LogWarning("The rain trail shader did not load; rain is drawn without trails");
                        // 0.11.0: splash pictures and wet patches
                        var sp = bundle.LoadAsset<Shader>("GooRainSplash");
                        RainSplashShader = sp != null && sp.isSupported ? sp : null;
                        var wp = bundle.LoadAsset<Shader>("GooWetPatch");
                        WetPatchShader = wp != null && wp.isSupported ? wp : null;
                        var bs = bundle.LoadAsset<Shader>("GooBubble");
                        BubbleShader = bs != null && bs.isSupported ? bs : null;
                        if (BubbleShader == null) GooPlugin.Log.LogWarning("The bubble shader did not load; bubbles are not drawn");
                        var fi = bundle.LoadAsset<Shader>("GooFill");
                        FillShader = fi != null && fi.isSupported ? fi : null;
                        if (FillShader == null) GooPlugin.Log.LogWarning("The shader for FILL did not load; goo in a shape is not drawn");
                        RainAtlas = bundle.LoadAsset<Texture2D>("RainAtlas");
                        if (RainAtlas != null) { RainAtlas.wrapMode = TextureWrapMode.Clamp; RainAtlas.hideFlags = HideFlags.DontUnloadUnusedAsset; }
                        if (RainSplashShader == null || WetPatchShader == null || RainAtlas == null) GooPlugin.Log.LogWarning("Rain splash pictures did not load; rain is drawn without splashes or wet patches");
                        else GooPlugin.Log.LogInfo("Splash pictures by Michael Dashow (mdashow.itch.io) and Applesplosion, CC BY 4.0");
                    }
                    bundle.Unload(false);
                }
            }
            catch (System.Exception e) { Problem = e.Message; }
            if (!_ok) GooPlugin.Log.LogError("Cannot draw: " + Problem);
            return _ok;
        }

        public void Clear() { Count = 0; }

        public void Add(ref Splat s, int em)
        {
            if (Count >= Splats.Length) { System.Array.Resize(ref Splats, Splats.Length * 2); System.Array.Resize(ref Em, Splats.Length); }
            Em[Count] = (short)em;
            Splats[Count++] = s;
        }

        public void Add(Splat[] a, short[] em, int n)
        {
            if (Count + n > Splats.Length)
            {
                int to = Splats.Length;
                while (Count + n > to) to *= 2;
                System.Array.Resize(ref Splats, to); System.Array.Resize(ref Em, to);
            }
            System.Array.Copy(a, 0, Splats, Count, n);
            System.Array.Copy(em, 0, Em, Count, n);
            Count += n;
        }

        /// <summary>
        /// Sends this frame's splats to the graphics card, once per frame. `emitters`, `lookOf`: the look each source's
        /// goo is drawn with (lookOf(-1): goo without a source).
        /// </summary>
        public void Upload(int emitters, System.Func<int, GooLook> lookOf)
        {
            Group(emitters, lookOf);
            Placers1();
            if (!_ok || Count == 0) return;
            if (_split) { UploadBatches(); return; }
#if KKS
            if (_buffer == null || _buffer.count < Count)
#else
            // Unity 5.6 can only send the whole array: the buffer is as long as it
            if (_buffer == null || _buffer.count != Splats.Length)
#endif
            {
                _buffer?.Release();
#if KKS
                _buffer = new ComputeBuffer(Mathf.NextPowerOfTwo(Mathf.Max(4096, Count)), 64);
#else
                _buffer = new ComputeBuffer(Splats.Length, 64);
#endif
            }
#if KKS
            _buffer.SetData(Splats, 0, 0, Count);
#else
            // Unity 5.6 sends the whole array
            _buffer.SetData(Splats);
#endif
        }

        /// <summary>The studio camera, kept ready: the command buffer on it, its depth texture on.</summary>
        public void Attach(Camera cam)
        {
            if (_sets.Count > 0) FreeSets(60);
            // cameras that were about to look and never drew
            for (int i = 0; i < _others.Count; i++) if (_others[i].Busy) End(_others[i]);
            if (cam != _cam)
            {
                if (_cam != null && _cb != null) _cam.RemoveCommandBuffer(At, _cb);
                _cam = cam;
                if (_cb == null) _cb = new CommandBuffer { name = GooPlugin.Name };
                if (_cam != null) _cam.AddCommandBuffer(At, _cb);
            }
            if (_cam != null && (_cam.depthTextureMode & DepthTextureMode.Depth) == 0)
                _cam.depthTextureMode |= DepthTextureMode.Depth;
        }

        /// <summary>
        /// Radius in field pixels below which a thread is cut to dashes. The cut is at (1 - d2)^2 = iso, so the
        /// higher that is, the narrower the part that is left; it must be nearly two pixels wide.
        /// </summary>
        public static float MinPixels(float iso) => 0.95f / Mathf.Sqrt(Mathf.Max(0.05f, 1f - Mathf.Sqrt(Mathf.Clamp(iso, 0.01f, 0.95f))));

        public bool Draws(Camera cam) => cam != null && cam == _cam;

        /// <summary>Which sources look alike; their splats sorted into batches when more than one look has goo.</summary>
        private void Group(int emitters, System.Func<int, GooLook> lookOf)
        {
            if (_batchOf.Length < emitters + 1) _batchOf = new int[emitters + 9];
            _nb = 0;
            for (int em = -1; em < emitters; em++)
            {
                var look = lookOf(em);
                int b = 0;
                while (b < _nb && !_batches[b].Look.Same(look)) b++;
                if (b == _nb)
                {
                    if (_nb == _batches.Count) _batches.Add(new Batch());
                    _batches[_nb].Look.CopyFrom(look);
                    _batches[_nb].N = 0;
                    _nb++;
                }
                _batchOf[em + 1] = b;
            }
            if (_fill.Length < _nb) _fill = new int[_nb * 2];
            for (int b = 0; b < _nb; b++) _fill[b] = 0;
            for (int i = 0; i < Count; i++) _fill[BatchOf(Em[i])]++;
            int used = 0, only = 0;
            for (int b = 0; b < _nb; b++) if (_fill[b] > 0) { used++; only = b; }
            _split = used > 1;
            _only = only;
            // one look with goo: drawn as before, from Splats, with that look
            _one.CopyFrom(_nb > 0 ? _batches[only].Look : lookOf(-1));
            if (!_split) return;
            for (int b = 0; b < _nb; b++)
            {
                var x = _batches[b];
                if (x.S.Length < _fill[b]) x.S = new Splat[Mathf.NextPowerOfTwo(_fill[b])];
                x.N = 0;
            }
            for (int i = 0; i < Count; i++)
            {
                var x = _batches[BatchOf(Em[i])];
                x.S[x.N++] = Splats[i];
            }
        }

        private int BatchOf(int em) => em + 1 >= 0 && em + 1 < _batchOf.Length ? _batchOf[em + 1] : 0;

        /// <summary>A renderer for each batch with goo whose look has a render queue, its bounds the goo's; the rest none.</summary>
        private void Placers1()
        {
            for (int b = 0; b < _batches.Count; b++)
            {
                var x = _batches[b];
                bool want = _ok && b < _nb && Queued(x.Look) && (_split ? _fill[b] > 0 : b == _only && Count > 0);
                if (!want)
                {
                    if (x.Placer != null) { x.Placer.Kill(); x.Placer = null; }
                    continue;
                }
                if (x.Placer == null) x.Placer = GooPlacer.Make(_place);
                x.Placer.SetBox(_split ? Box(x.S, x.N) : Box(Splats, Count));
            }
        }

        private static Bounds Box(Splat[] s, int n)
        {
            Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = s[i].pos;
                float r = s[i].radius;
                lo = Vector3.Min(lo, p - new Vector3(r, r, r));
                hi = Vector3.Max(hi, p + new Vector3(r, r, r));
            }
            if (n == 0) lo = hi = Vector3.zero;
            var b = new Bounds();
            b.SetMinMax(lo, hi);
            return b;
        }

        /// <summary>The early command buffer, on the goo's camera; made only when some goo has a render queue.</summary>
        private CommandBuffer EarlyCb()
        {
            if (_cbEarly == null) _cbEarly = new CommandBuffer { name = GooPlugin.Name + " (queued)" };
            if (_earlyCam != _cam)
            {
                if (_earlyCam != null) _earlyCam.RemoveCommandBuffer(Early, _cbEarly);
                _earlyCam = _cam;
                if (_cam != null) _cam.AddCommandBuffer(Early, _cbEarly);
            }
            return _cbEarly;
        }

        private void UploadBatches()
        {
            for (int b = 0; b < _nb; b++)
            {
                var x = _batches[b];
                if (x.N == 0) continue;
#if KKS
                if (x.Buf == null || x.Buf.count < x.N)
                {
                    x.Buf?.Release();
                    x.Buf = new ComputeBuffer(Mathf.NextPowerOfTwo(Mathf.Max(1024, x.N)), 64);
                }
                x.Buf.SetData(x.S, 0, 0, x.N);
#else
                if (x.Buf == null || x.Buf.count != x.S.Length)
                {
                    x.Buf?.Release();
                    x.Buf = new ComputeBuffer(x.S.Length, 64);
                }
                x.Buf.SetData(x.S);
#endif
                if (x.Field == null) x.Field = new Material(_field) { hideFlags = HideFlags.HideAndDontSave };
                if (x.Comp == null) x.Comp = new Material(_composite) { hideFlags = HideFlags.HideAndDontSave };
            }
        }

        private void FindLight()
        {
            if (Time.realtimeSinceStartup < _nextLight && _lightSeen == GooSystem.ObjectsVersion && (_light == null || _light.isActiveAndEnabled)) return;
            _nextLight = Time.realtimeSinceStartup + 5f;
            _lightSeen = GooSystem.ObjectsVersion;
            _light = null;
            float best = 0f;
            foreach (var l in Object.FindObjectsOfType<Light>())
            {
                if (l.type != LightType.Directional || !l.isActiveAndEnabled) continue;
                float v = l.intensity * l.color.maxColorComponent;
                if (v > best) { best = v; _light = l; }
            }
        }

        /// <summary>
        /// Records the drawing for this one render. Called from onPreRender. `scene`: how fine the field is worked out
        /// (FieldScale, AutoDetail); the rest of the look is each source's.
        /// </summary>
        public void Record(Camera cam, GooLook scene, BubbleDraw bubbles)
        {
            _cb.Clear();
            if (_cbEarly != null) _cbEarly.Clear();
            foreach (var x in _batches) if (x.Placer != null) x.Placer.Hide();
            GoneBatches = 0;
            if (!_ok || (Count == 0 && !bubbles.Any && Fills == null)) return;
            Vector3 v; Color light;
            LightFor(cam, out v, out light);
            if (Fills != null) RecordFills(_cb, v, light);
            if (Count > 0) RecordGoo(cam, _cb, scene, v, light);
            if (bubbles.Any) bubbles.Record(_cb, v, light);
        }

        // ------------------------------------------------------------------ 0.21.0: mirrors

        private static readonly int MirrorId = Shader.PropertyToID("_GooMirror");
        // 1.0.3: cameras of Studio items too. One of them may see a mirror, whose camera draws while it looks what it sees.
        private sealed class Other { public Camera Cam; public CommandBuffer Cb; public DepthTextureMode Had; public bool Busy, Mirror; }
        private readonly List<Other> _others = new List<Other>();

        /// <summary>For the tests: renders of mirrors goo was drawn in.</summary>
        public int MirrorsDone, ScreensDone;

        /// <summary>A mirror's or an item's camera is about to look what it sees: it gets a depth texture and the goo's commands.</summary>
        public void MirrorBegin(Camera cam, bool mirror)
        {
            MirrorEnd(cam);
            Other o = null;
            for (int i = 0; i < _others.Count && o == null; i++) if (!_others[i].Busy) o = _others[i];
            if (o == null) _others.Add(o = new Other { Cb = new CommandBuffer { name = GooPlugin.Name + " (mirror)" } });
            o.Cam = cam; o.Busy = true; o.Mirror = mirror;
            o.Had = cam.depthTextureMode;
            cam.depthTextureMode = o.Had | DepthTextureMode.Depth;
            o.Cb.Clear();
            cam.AddCommandBuffer(At, o.Cb);
        }

        /// <summary>There is goo where this camera looks.</summary>
        public bool InView(Camera cam, BubbleDraw bubbles)
        {
            Vector4 r;
            if (Count > 0 && ScreenRect(cam, Splats, Count, out r)) return true;
            if (Fills == null && !bubbles.Any) return false;
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            if (Fills != null) for (int i = 0; i < Fills.Count; i++) { var d = Fills[i].Fill.Drawn; if (d != null && d.Any && GeometryUtility.TestPlanesAABB(planes, d.Box)) return true; }
            return bubbles.InView(planes);
        }

        /// <summary>It is about to draw. Goo with a render queue is drawn last here: its image is the studio camera's.</summary>
        public void MirrorRecord(Camera cam, GooLook scene, BubbleDraw bubbles)
        {
            Other o = Of(cam);
            if (o == null) return;
            Shader.SetGlobalFloat(MirrorId, o.Mirror ? 1f : 0f);
            var cb = o.Cb;
            cb.Clear();
            if (!_ok) return;
            Vector3 v; Color light;
            LightFor(cam, out v, out light);
            if (Fills != null) RecordFills(cb, v, light, cam);
            if (Count > 0) RecordGoo(cam, cb, scene, v, light);
            if (bubbles.Any) bubbles.Record(cb, v, light);
            if (o.Mirror) MirrorsDone++; else ScreensDone++;
        }

        /// <summary>It has drawn: all as it was.</summary>
        public void MirrorEnd(Camera cam)
        {
            var o = Of(cam);
            if (o != null) End(o);
        }

        private Other Of(Camera cam)
        {
            if (cam == null) return null;
            for (int i = 0; i < _others.Count; i++) if (_others[i].Busy && _others[i].Cam == cam) return _others[i];
            return null;
        }

        private static void End(Other o)
        {
            if (o.Mirror) Shader.SetGlobalFloat(MirrorId, 0f);
            if (o.Cam != null)
            {
                o.Cam.RemoveCommandBuffer(At, o.Cb);
                o.Cam.depthTextureMode = o.Had;
            }
            o.Cam = null; o.Busy = false;
        }

        // 1.0.1: KK (Unity 5.6) never gives back what a command buffer borrows with GetTemporaryRT while a camera draws inside
        // another's culling, as mirrors do: 70 MB more with each picture, until the graphics card was gone and Studio with it.
        // Mirrors get images of their own, kept by size.
        private sealed class MirrorSet { public int W, H, Used; public readonly RenderTexture[] T = new RenderTexture[7]; }
        private readonly List<MirrorSet> _sets = new List<MirrorSet>();

        private const int MostOther = 2048;

        private MirrorSet SetFor(int w, int h, bool gone)
        {
            MirrorSet s = null;
            for (int i = 0; i < _sets.Count; i++) if (_sets[i].W == w && _sets[i].H == h) s = _sets[i];
            if (s == null) _sets.Add(s = new MirrorSet { W = w, H = h });
            s.Used = Time.frameCount;
            // 0: the nearest goo; 1-4: field, colour and the same of what is behind; 5, 6: what is gone, only when some is
            for (int i = 0; i < (gone ? 7 : 5); i++)
            {
                if (s.T[i] != null && s.T[i].IsCreated()) continue;
                if (s.T[i] == null)
                    s.T[i] = new RenderTexture(w, h, 0, i == 0 ? RenderTextureFormat.RFloat : RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                    { name = "StringGooMirror" + i, filterMode = i == 0 ? FilterMode.Point : FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                s.T[i].Create();
            }
            return s;
        }

        /// <summary>Images of mirrors that are not in view any more go.</summary>
        private void FreeSets(int olderThan)
        {
            for (int i = _sets.Count - 1; i >= 0; i--)
            {
                if (Time.frameCount - _sets[i].Used <= olderThan) continue;
                foreach (var t in _sets[i].T) if (t != null) { t.Release(); Object.Destroy(t); }
                _sets.RemoveAt(i);
            }
        }

        /// <summary>The light goo and bubbles are drawn with: its direction as the camera sees it, and its colour.</summary>
        private void LightFor(Camera cam, out Vector3 v, out Color light)
        {
            FindLight();
            Vector3 toLight = _light != null ? -_light.transform.forward : (cam.transform.up - cam.transform.forward);
            // light from behind the camera keeps anime goo readable
            v = cam.worldToCameraMatrix.MultiplyVector(toLight.normalized);
            v.z = Mathf.Max(v.z, 0.35f);
            v = (v + new Vector3(-0.25f, 0.45f, 0.3f)).normalized;
            light = _light != null ? _light.color * Mathf.Min(_light.intensity, 1.2f) : Color.white;
            Color amb = RenderSettings.ambientLight;
            light = new Color(Mathf.Clamp(light.r * 0.8f + amb.r * 0.4f, 0f, 1.15f), Mathf.Clamp(light.g * 0.8f + amb.g * 0.4f, 0f, 1.15f), Mathf.Clamp(light.b * 0.8f + amb.b * 0.4f, 0f, 1.15f), 1f);
        }

        private void RecordGoo(Camera cam, CommandBuffer to, GooLook scene, Vector3 v, Color light)
        {
            if (!_split && _one.Opacity <= 0.001f) return;

            Vector4 rect;
            if (!ScreenRect(cam, Splats, Count, out rect)) return;

            float res = Mathf.Clamp(scene.FieldScale, 0.25f, 1f);
            // much of the screen is goo: a coarser field, on screen only. Pictures and exports are always full
            if (scene.AutoDetail > 0.5f && cam.targetTexture == null && Time.captureFramerate == 0)
            {
                float area = Mathf.Max(0.01f, (rect.z - rect.x) * (rect.w - rect.y));
                float want = res * Mathf.Clamp(Mathf.Sqrt(0.12f / area), 0.45f, 1f);
                // every change of size moves all edges a little: only now and then, and only for a clear gain
                if (Mathf.Abs(want - _auto) > 0.12f && Time.realtimeSinceStartup > _nextAuto) { _auto = want; _nextAuto = Time.realtimeSinceStartup + 1f; }
                res = Mathf.Min(res, _auto);
            }
            int w = Mathf.Max(16, Mathf.RoundToInt(cam.pixelWidth * res));
            int h = Mathf.Max(16, Mathf.RoundToInt(cam.pixelHeight * res));
            if (to == _cb) { LastW = w; LastH = h; }
            else if (Mathf.Max(w, h) > MostOther)
            {
                // item cameras draw up to 7680 x 4320: the goo's images for that would take over a gigabyte
                float less = MostOther / (float)Mathf.Max(w, h);
                w = Mathf.Max(16, Mathf.RoundToInt(w * less)); h = Mathf.Max(16, Mathf.RoundToInt(h * less));
            }

            if (!_split)
            {
                Batch1(cam, to, Splats, Count, _buffer, _field, _composite, _one, rect, w, h, v, light, to == _cb && _only < _nb ? _batches[_only].Placer : null);
                return;
            }
            // looks apart: each its own field, the furthest first, so the nearer goo is drawn over it
            _order.Clear();
            Matrix4x4 vm = cam.worldToCameraMatrix;
            for (int b = 0; b < _nb; b++)
            {
                var x = _batches[b];
                if (x.N == 0 || x.Buf == null || x.Look.Opacity <= 0.001f) continue;
                float d = 0f;
                int k = 0;
                for (int i = 0; i < x.N; i += 8, k++) d -= vm.MultiplyPoint3x4(x.S[i].pos).z;
                x.Depth = d / Mathf.Max(1, k);
                _order.Add(x);
            }
            _order.Sort((a, b) => b.Depth.CompareTo(a.Depth));
            foreach (var x in _order)
            {
                Vector4 r;
                if (!ScreenRect(cam, x.S, x.N, out r)) continue;
                Batch1(cam, to, x.S, x.N, x.Buf, x.Field, x.Comp, x.Look, r, w, h, v, light, to == _cb ? x.Placer : null);
            }
        }

        /// <summary>
        /// One field and its cut into goo, with one look. With a placer (the look has a render queue) the goo is cut into
        /// an image and a depth image before the opaque pass, and the placer lays them over the screen at its queue.
        /// </summary>
        private void Batch1(Camera cam, CommandBuffer to, Splat[] splats, int count, ComputeBuffer buffer, Material field, Material composite, GooLook k, Vector4 rect, int w, int h, Vector3 v, Color light, GooPlacer placer)
        {
            bool placed = placer != null && Queued(k);
            var cb = placed ? EarlyCb() : to;
            RenderTexture img = null, dep = null;
            bool depth = k.WriteDepth > 0.5f;
            if (placed)
            {
                placer.Pick(cam.pixelWidth, cam.pixelHeight, out img, out dep);
                cb.SetRenderTarget(img);
                cb.ClearRenderTarget(false, true, Color.clear);
                cb.SetRenderTarget(dep);
                cb.ClearRenderTarget(false, true, new Color(1e6f, 0f, 0f, 0f));
            }
            field.SetBuffer("_Splats", buffer);
            field.SetFloat("_GooBias", k.Bias);
            field.SetFloat("_GooRange", k.MergeRange);
            field.SetFloat("_GooXray", TestXray);
            field.SetFloat("_GooMin", MinPixels(k.Iso) * 2f / (Mathf.Abs(cam.projectionMatrix.m11) * h));
            // depths are stored relative to the goo: half floats are too coarse for whole distances
            float depthRef = 0f;
            Matrix4x4 vm = cam.worldToCameraMatrix;
            for (int i = 0; i < count; i += 16) depthRef -= vm.MultiplyPoint3x4(splats[i].pos).z;
            depthRef /= (count + 15) / 16;
            field.SetFloat("_GooDepthRef", depthRef);
            composite.SetFloat("_GooDepthRef", depthRef);
            composite.SetFloat("_GooRange", Mathf.Max(0.002f, k.MergeRange));
            k.Apply(composite);
            composite.SetVector("_LightDirView", v);
            composite.SetColor("_SceneLight", light);
            composite.SetVector("_GooRect", rect);
            composite.SetFloat("_GooFade", k.Opacity);
            // slopes are per texel: the same relief at any resolution
            composite.SetFloat("_Relief", k.Relief * h / 960f);
            composite.SetFloat("_LineWidth", k.LineWidth * h / 960f);
            composite.SetVector(TexelId, new Vector4(1f / w, 1f / h, w, h));
            composite.SetFloat("_RimWidth", k.RimWidth * h / 960f);
            composite.SetFloat("_GlowWidth", k.GlowWidth * h / 960f);
            composite.SetFloat("_Contour", k.Contour);
            // the halo reaches past the goo itself
            if (k.Glow > 0.001f)
            {
                float gy = k.GlowWidth / 960f + 2f / h, gx = gy * h / w;
                composite.SetVector("_GooRect", new Vector4(Mathf.Max(0f, rect.x - gx), Mathf.Max(0f, rect.y - gy), Mathf.Min(1f, rect.z + gx), Mathf.Min(1f, rect.w + gy)));
            }
            // 0.13.0: goo that turns see-through: how much of it is gone goes into a third image, only when there is any
            bool gone = false;
            for (int i = 0; i < count && !gone; i++) gone = splats[i].hole < 0f;
            composite.SetFloat("_GooHasGone", gone ? 1f : 0f);
            if (gone) GoneBatches++;

            int verts = count * 6;
            if (to != _cb && !placed) { InMirror(cb, field, composite, w, h, verts, gone); return; }
            for (int layer = 1; layer >= 0; layer--)
            {
                int near = layer == 1 ? NearPool : NearStr, fid = layer == 1 ? FieldPool : FieldStr;
                cb.GetTemporaryRT(near, w, h, 0, FilterMode.Point, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
                cb.GetTemporaryRT(fid, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                int col = layer == 1 ? ColPool : ColStr;
                cb.GetTemporaryRT(col, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                cb.SetRenderTarget(near);
                cb.ClearRenderTarget(false, true, new Color(1e6f, 0f, 0f, 0f));
                cb.DrawProcedural(Matrix4x4.identity, field, layer * 2, MeshTopology.Triangles, verts, 1);
                cb.SetGlobalTexture(NearId, near);
                int gid = layer == 1 ? GonePool : GoneStr, bid = layer == 1 ? BackPool : BackStr, bcol = layer == 1 ? BackColPool : BackColStr, bgid = layer == 1 ? BackGonePool : BackGoneStr;
                cb.GetTemporaryRT(bid, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                cb.GetTemporaryRT(bcol, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                var t = gone ? _six : _four;
                t[0] = fid; t[1] = col; t[2] = bid; t[3] = bcol;
                if (gone)
                {
                    cb.GetTemporaryRT(gid, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    cb.GetTemporaryRT(bgid, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    t[4] = gid; t[5] = bgid;
                }
                cb.SetRenderTarget(t, fid);
                cb.ClearRenderTarget(false, true, Color.clear);
                cb.DrawProcedural(Matrix4x4.identity, field, layer * 2 + 1, MeshTopology.Triangles, verts, 1);
                cb.SetGlobalTexture(FieldId, fid);
                cb.SetGlobalTexture(ColId, col);
                cb.SetGlobalTexture(BackId, bid);
                cb.SetGlobalTexture(BackColId, bcol);
                if (gone) { cb.SetGlobalTexture(GoneId, gid); cb.SetGlobalTexture(BackGoneId, bgid); }
                if (!placed)
                {
                    cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                    cb.DrawProcedural(Matrix4x4.identity, composite, 2, MeshTopology.Triangles, 6, 1);
                    cb.DrawProcedural(Matrix4x4.identity, composite, 0, MeshTopology.Triangles, 6, 1);
                }
                else
                {
                    // the same cut, into the image; premultiplied, so laid over the scene later it is the same
                    cb.SetRenderTarget(img);
                    cb.DrawProcedural(Matrix4x4.identity, composite, 2, MeshTopology.Triangles, 6, 1);
                    cb.DrawProcedural(Matrix4x4.identity, composite, 0, MeshTopology.Triangles, 6, 1);
                    if (depth)
                    {
                        cb.SetRenderTarget(dep);
                        cb.DrawProcedural(Matrix4x4.identity, composite, 3, MeshTopology.Triangles, 6, 1);
                        cb.DrawProcedural(Matrix4x4.identity, composite, 1, MeshTopology.Triangles, 6, 1);
                    }
                }
                cb.ReleaseTemporaryRT(near);
                cb.ReleaseTemporaryRT(fid);
                cb.ReleaseTemporaryRT(col);
                cb.ReleaseTemporaryRT(bid);
                cb.ReleaseTemporaryRT(bcol);
                if (gone) { cb.ReleaseTemporaryRT(gid); cb.ReleaseTemporaryRT(bgid); }
            }
            if (placed) placer.Show(cam, rect, img, dep, Mathf.RoundToInt(k.Queue), depth);
        }

        /// <summary>Batch1's drawing for a mirror or an item's camera: the same, into images of its own.</summary>
        private void InMirror(CommandBuffer cb, Material field, Material composite, int w, int h, int verts, bool gone)
        {
            var s = SetFor(w, h, gone).T;
            for (int layer = 1; layer >= 0; layer--)
            {
                cb.SetRenderTarget(s[0]);
                cb.ClearRenderTarget(false, true, new Color(1e6f, 0f, 0f, 0f));
                cb.DrawProcedural(Matrix4x4.identity, field, layer * 2, MeshTopology.Triangles, verts, 1);
                cb.SetGlobalTexture(NearId, s[0]);
                var t = gone ? _six : _four;
                for (int i = 0; i < t.Length; i++) t[i] = s[i + 1];
                cb.SetRenderTarget(t, s[1]);
                cb.ClearRenderTarget(false, true, Color.clear);
                cb.DrawProcedural(Matrix4x4.identity, field, layer * 2 + 1, MeshTopology.Triangles, verts, 1);
                cb.SetGlobalTexture(FieldId, s[1]);
                cb.SetGlobalTexture(ColId, s[2]);
                cb.SetGlobalTexture(BackId, s[3]);
                cb.SetGlobalTexture(BackColId, s[4]);
                if (gone) { cb.SetGlobalTexture(GoneId, s[5]); cb.SetGlobalTexture(BackGoneId, s[6]); }
                cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                cb.DrawProcedural(Matrix4x4.identity, composite, 2, MeshTopology.Triangles, 6, 1);
                cb.DrawProcedural(Matrix4x4.identity, composite, 0, MeshTopology.Triangles, 6, 1);
            }
        }

        private Splat[] _rs;
        private Matrix4x4 _rvp;
        private float _rfx, _rfy;
        private int _rn;
        private readonly float[] _rx0 = new float[64], _ry0 = new float[64], _rx1 = new float[64], _ry1 = new float[64];
        private System.Action<int, int> _rectPart;

        /// <summary>The outermost places on the screen of some of the splats.</summary>
        private unsafe void RectPart(int from, int to)
        {
            int at = System.Threading.Interlocked.Increment(ref _rn) - 1;
            Matrix4x4 vp = _rvp;
            float fx = _rfx, fy = _rfy;
            float x0 = 1f, y0 = 1f, x1 = -1f, y1 = -1f;
            fixed (Splat* s = _rs)
                for (int i = from; i < to; i++)
                {
                    float px = s[i].pos.x, py = s[i].pos.y, pz = s[i].pos.z;
                    float cw = vp.m30 * px + vp.m31 * py + vp.m32 * pz + vp.m33;
                    if (cw < 0.01f) continue;
                    float cx = (vp.m00 * px + vp.m01 * py + vp.m02 * pz + vp.m03) / cw;
                    float cy = (vp.m10 * px + vp.m11 * py + vp.m12 * pz + vp.m13) / cw;
                    float r = s[i].radius / cw;
                    if (cx - r * fx < x0) x0 = cx - r * fx;
                    if (cx + r * fx > x1) x1 = cx + r * fx;
                    if (cy - r * fy < y0) y0 = cy - r * fy;
                    if (cy + r * fy > y1) y1 = cy + r * fy;
                }
            _rx0[at] = x0; _ry0[at] = y0; _rx1[at] = x1; _ry1[at] = y1;
        }

        /// <summary>The part of the screen the goo is in, 0..1; false when none of it is in view.</summary>
        private bool ScreenRect(Camera cam, Splat[] splats, int count, out Vector4 rect)
        {
            Matrix4x4 vp = cam.projectionMatrix * cam.worldToCameraMatrix;
            float fy = Mathf.Abs(cam.projectionMatrix.m11), fx = Mathf.Abs(cam.projectionMatrix.m00);
            // 0.20.1: by several threads (4 ms of a big burst's frame in KK); the outermost of the outermost is the same
            _rs = splats; _rvp = vp; _rfx = fx; _rfy = fy;
            _rn = 0;
            ParallelFor.Run(count, _rectPart ?? (_rectPart = RectPart), 512);
            float x0 = 1f, y0 = 1f, x1 = -1f, y1 = -1f;
            for (int k = 0; k < _rn; k++)
            {
                if (_rx0[k] < x0) x0 = _rx0[k];
                if (_rx1[k] > x1) x1 = _rx1[k];
                if (_ry0[k] < y0) y0 = _ry0[k];
                if (_ry1[k] > y1) y1 = _ry1[k];
            }
            _rs = null;
            x0 = Mathf.Clamp(x0, -1f, 1f); x1 = Mathf.Clamp(x1, -1f, 1f);
            y0 = Mathf.Clamp(y0, -1f, 1f); y1 = Mathf.Clamp(y1, -1f, 1f);
            rect = new Vector4(x0 * 0.5f + 0.5f, y0 * 0.5f + 0.5f, x1 * 0.5f + 0.5f, y1 * 0.5f + 0.5f);
            return x1 > x0 && y1 > y0;
        }

        public void Dispose()
        {
            if (_cam != null && _cb != null) _cam.RemoveCommandBuffer(At, _cb);
            if (_earlyCam != null && _cbEarly != null) _earlyCam.RemoveCommandBuffer(Early, _cbEarly);
            foreach (var o in _others) { if (o.Busy) End(o); o.Cb.Release(); }
            _others.Clear();
            FreeSets(-1);
            _cam = null; _earlyCam = null;
            _buffer?.Release();
            _buffer = null;
            foreach (var x in _batches)
            {
                x.Buf?.Release(); x.Buf = null;
                if (x.Field != null) Object.Destroy(x.Field);
                if (x.Comp != null) Object.Destroy(x.Comp);
                x.Field = x.Comp = null;
                if (x.Placer != null) { x.Placer.Kill(); x.Placer = null; }
            }
        }
    }

    /// <summary>How the goo looks: one per goo source (0.5.0; before, one per scene).</summary>
    internal class GooLook
    {
        public float Opacity = 1f, FieldScale = 1f, AutoDetail = 1f, Bias = 0.004f, MergeRange = 0.02f;
        public float Iso = 0.32f, EdgeSoft = 0.06f, Relief = 9f, LineWidth = 1.6f, LineAlpha;
        public float AlphaHead = 0.97f, AlphaTail = 0.45f, Fresnel = 0.35f, FresnelPow = 2f;
        public float DepthRelief = 0.55f;
        public float Shade = 0.7f, Spec = 1f, SpecSize = 0.035f, Light = 0.35f;
        public Color Head = Color.white, Tail = new Color(1.06f, 1.04f, 1.0f);
        public Color ShadeCol = new Color(0.80f, 0.77f, 0.80f), Line = new Color(0.2f, 0.12f, 0.12f), SpecCol = Color.white;
        /// <summary>0.13.0, clear liquid (juice): an inside with hardly any fill, a bright line inside the edge, big hard
        /// highlights on what is thick, and a faint halo. All 0: as before.</summary>
        public float Clarity, Rim, RimWidth = 2f, Glint, GlintSize = 0.12f, Glow, GlowWidth = 6f, Contour;
        /// <summary>0.17.0: a hard light along the middle of a FADE BURST's strands, also where they are too thin for glints.</summary>
        public float Shine;
        /// <summary>0.7.0: render queue the goo is sorted at; below 0: last, after everything see-through (as before).</summary>
        public float Queue = -1f;
        /// <summary>0.7.0, with a queue: solid goo hides what is drawn after it behind it.</summary>
        public float WriteDepth = 1f;

        public GooLook Clone() => (GooLook)MemberwiseClone();

        public void CopyFrom(GooLook o)
        {
            Opacity = o.Opacity; FieldScale = o.FieldScale; AutoDetail = o.AutoDetail; Bias = o.Bias; MergeRange = o.MergeRange;
            Iso = o.Iso; EdgeSoft = o.EdgeSoft; Relief = o.Relief; LineWidth = o.LineWidth; LineAlpha = o.LineAlpha;
            AlphaHead = o.AlphaHead; AlphaTail = o.AlphaTail; Fresnel = o.Fresnel; FresnelPow = o.FresnelPow;
            DepthRelief = o.DepthRelief; Shade = o.Shade; Spec = o.Spec; SpecSize = o.SpecSize; Light = o.Light;
            Head = o.Head; Tail = o.Tail; ShadeCol = o.ShadeCol; Line = o.Line; SpecCol = o.SpecCol;
            Queue = o.Queue; WriteDepth = o.WriteDepth;
            Clarity = o.Clarity; Rim = o.Rim; RimWidth = o.RimWidth; Glint = o.Glint; GlintSize = o.GlintSize; Glow = o.Glow; GlowWidth = o.GlowWidth; Contour = o.Contour; Shine = o.Shine;
        }

        /// <summary>
        /// Drawn alike: goo of sources that look the same melts together in one field. How fine the field is
        /// (FieldScale, AutoDetail) is the scene's, and not compared.
        /// </summary>
        public bool Same(GooLook o)
        {
            return o == this || (Opacity == o.Opacity && Bias == o.Bias && MergeRange == o.MergeRange && Iso == o.Iso && EdgeSoft == o.EdgeSoft
                && Relief == o.Relief && LineWidth == o.LineWidth && LineAlpha == o.LineAlpha && AlphaHead == o.AlphaHead && AlphaTail == o.AlphaTail
                && Fresnel == o.Fresnel && FresnelPow == o.FresnelPow && DepthRelief == o.DepthRelief && Shade == o.Shade && Spec == o.Spec
                && SpecSize == o.SpecSize && Light == o.Light && Head == o.Head && Tail == o.Tail && ShadeCol == o.ShadeCol && Line == o.Line && SpecCol == o.SpecCol
                && Clarity == o.Clarity && Rim == o.Rim && RimWidth == o.RimWidth && Glint == o.Glint && GlintSize == o.GlintSize && Glow == o.Glow && GlowWidth == o.GlowWidth && Contour == o.Contour && Shine == o.Shine
                && Queue == o.Queue && WriteDepth == o.WriteDepth);
        }

        public void Apply(Material m)
        {
            m.SetFloat("_Iso", Iso); m.SetFloat("_EdgeSoft", EdgeSoft);
            m.SetVector("_ColHead", Head); m.SetVector("_ColTail", Tail); m.SetColor("_ColShade", ShadeCol);
            m.SetColor("_ColLine", Line); m.SetColor("_ColSpec", SpecCol);
            m.SetFloat("_AlphaHead", AlphaHead); m.SetFloat("_AlphaTail", AlphaTail);
            m.SetFloat("_Fresnel", Fresnel); m.SetFloat("_FresnelPow", FresnelPow);
            m.SetFloat("_Shade", Shade); m.SetFloat("_SpecAmount", Spec); m.SetFloat("_SpecSize", SpecSize);
            m.SetFloat("_LineAlpha", LineAlpha); m.SetFloat("_DepthRelief", DepthRelief); m.SetFloat("_Light", Light);
            m.SetFloat("_Clarity", Clarity); m.SetFloat("_Rim", Rim); m.SetFloat("_Glint", Glint); m.SetFloat("_GlintSize", GlintSize); m.SetFloat("_Glow", Glow); m.SetFloat("_Shine", Shine);
        }

        // what a shader preset holds: all of the look but how fine it is worked out and how far it lies off surfaces
        private static readonly System.Reflection.FieldInfo[] PresetFields = System.Array.FindAll(typeof(GooLook).GetFields(BindingFlags.Instance | BindingFlags.Public),
            f => f.Name != "FieldScale" && f.Name != "AutoDetail" && f.Name != "Bias" && f.Name != "Queue" && f.Name != "WriteDepth" && (f.FieldType == typeof(float) || f.FieldType == typeof(Color)));

        /// <summary>The look as numbers, named as in scenes (look.Name, look.Name.r ...).</summary>
        public void ToNumbers(Dictionary<string, float> d)
        {
            foreach (var f in PresetFields)
            {
                if (f.FieldType == typeof(float)) { d["look." + f.Name] = (float)f.GetValue(this); continue; }
                var c = (Color)f.GetValue(this);
                d["look." + f.Name + ".r"] = c.r; d["look." + f.Name + ".g"] = c.g; d["look." + f.Name + ".b"] = c.b;
            }
        }

        /// <summary>Takes the numbers that are there; the rest stays.</summary>
        public void FromNumbers(Dictionary<string, float> d)
        {
            foreach (var f in PresetFields)
            {
                float v, g, b;
                if (f.FieldType == typeof(float)) { if (d.TryGetValue("look." + f.Name, out v)) f.SetValue(this, v); }
                else if (d.TryGetValue("look." + f.Name + ".r", out v) && d.TryGetValue("look." + f.Name + ".g", out g) && d.TryGetValue("look." + f.Name + ".b", out b))
                    f.SetValue(this, new Color(v, g, b, 1f));
            }
        }

        /// <summary>0 anime CG, 1 manga ink, 2 soft glossy.</summary>
        public void Preset(int kind)
        {
            var d = new GooLook();
            EdgeSoft = kind == 2 ? 0.35f : d.EdgeSoft;
            AlphaHead = kind == 2 ? 0.85f : d.AlphaHead;
            AlphaTail = kind == 1 ? 0.8f : kind == 2 ? 0.3f : d.AlphaTail;
            Shade = kind == 1 ? 0f : d.Shade;
            Spec = kind == 1 ? 0f : d.Spec;
            SpecSize = kind == 2 ? 0.06f : d.SpecSize;
            LineAlpha = kind == 1 ? 0.9f : 0f;
            Light = kind == 1 ? 0f : d.Light;
        }
    }
}
