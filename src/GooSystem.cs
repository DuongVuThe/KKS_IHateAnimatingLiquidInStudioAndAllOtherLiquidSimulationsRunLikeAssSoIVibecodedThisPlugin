// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Runs everything, once per frame, at the end of LateUpdate: by then items, Timeline and the camera have moved.
    ///
    /// The built-in drawing is recorded in onPreRender of each render, because a screenshot or video export renders
    /// the same camera again in the same frame, at another size; all those renders draw the same goo.
    /// </summary>
    [DefaultExecutionOrder(30000)]
    internal class GooSystem : MonoBehaviour
    {
        internal static GooSystem Instance;

        public readonly List<Emitter> Emitters = new List<Emitter>();
        public readonly StrandSolver Strands = new StrandSolver();
        public readonly PairSet Pairs = new PairSet();
        public PoolSolver Pools;
        public readonly GooRenderer Draw = new GooRenderer();
        public GooLook Look = new GooLook();
        public readonly GooRecording Rec = new GooRecording();

        // scene settings
        public bool Loading;
        public bool Frozen, FloorOn = true, UsePlanes = true;
        public float FloorY;
        public bool ClearAtLoop, ProtectPaint = true;
        public float ClearFade;
        public readonly Trigger ClearAll = new Trigger();
        public readonly List<int> ExtraObjects = new List<int>();       // Studio items goo lands on
        /// <summary>Of an item, only these meshes (paths); an item that is not here collides with all of it.</summary>
        public readonly Dictionary<int, HashSet<string>> Picked = new Dictionary<int, HashSet<string>>();
        public readonly HashSet<int> Outside = new HashSet<int>();      // 0.22.0: see Emitter.Outside
        public float SimSpeed = 1f;
        public bool FollowScale = true;            // Timescale also speeds up goo
        public bool Lod = true;                     // less detail while working; never in pictures, exports or recordings

        /// <summary>Is less detail allowed now: on screen, not in a picture, an export or a recording being made.</summary>
        public bool ScreenOnly => Lod && !Capturing && !Rec.Recording && _cam != null && _cam.targetTexture == null;

        // the camera's view, a little wider: goo outside it gets no splats on screen
        private readonly Vector4[] _view = new Vector4[6];
#if KKS
        private readonly Plane[] _planes = new Plane[6];
#endif
        private bool _cull;

        private bool Seen(Vector3 p, float r)
        {
            var v = _view;
            for (int k = 0; k < 6; k++) if (v[k].x * p.x + v[k].y * p.y + v[k].z * p.z + v[k].w < -r) return false;
            return true;
        }

        // numbers for the window and the tests
        public float MsStep, MsBake, MsDraw;
        public int SplatCount;
        public int StepsLast;
        /// <summary>How fast goo runs on screen, 1 = as it should and as an export shows it.</summary>
        public float Speed = 1f;
        private float _stepMs = 1f;
        private const int MaxSteps = 14;           // in one frame on screen: enough down to about 4 pictures a second
        public string Note = "";
        public int ClearsFired;
        public float MsMesh, MsLate;
        public int MeshTris;
        public bool MeshFull;           // KK: a goo mesh had more than 65,000 corners

        private Camera _cam;
        private int _frame = -1;
        private float _acc, _lastTl = -1f;
        private float _nextSkins;
        private int _outfits;
        private int _objects = -1;
        /// <summary>Goes up when a Studio object was added or removed.</summary>
        public static int ObjectsVersion;
        private HeldPt[] _held = new HeldPt[64];
        private readonly Stopwatch _sw = new Stopwatch();
        private float[] _fallback = Params.Defaults();

        internal static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("StringGoo");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GooSystem>();
        }

        private void Awake()
        {
            Pools = new PoolSolver(Strands);
            Strands.Pool = Pools;
            Strands.ParamsOf = em => em >= 0 && em < Emitters.Count ? Emitters[em].P : _fallback;
            Strands.CapOf = em => em < Emitters.Count ? Emitters[em].MaxBlobs : Strands.MaxNodes;
            Strands.HeldPoint = HeldPoint;
            Strands.OnLand = Pools.Land;
            Draw.Load();
        }

        private void OnEnable() { Camera.onPreRender += OnPre; Camera.onPreCull += OnCull; Camera.onPostRender += OnPost; BubbleBridge.Solved += OnBubble; }

        private void OnDisable()
        {
            Camera.onPreRender -= OnPre;
            Camera.onPreCull -= OnCull;
            Camera.onPostRender -= OnPost;
            BubbleBridge.Solved -= OnBubble;
            Draw.Dispose();
            BubbleDraw.Dispose();
            Puddles.Dispose();
            Trails.Dispose();
            foreach (var m in _meshes) m.Dispose();
            _meshes.Clear();
        }

        internal static Camera SceneCamera()
        {
            var s = Singleton<Studio.Studio>.Instance;
            if (s != null && s.cameraCtrl != null)
            {
                var c = s.cameraCtrl.GetComponent<Camera>();
                if (c != null) return c;
            }
            return Camera.main;
        }

        private void LateUpdate()
        {
            if (_cam == null) _cam = SceneCamera();
            if (_cam == null || !Draw.Ok) return;
            Strands.Lod = Pools.Lod = ScreenOnly;
            Draw.Attach(_cam);
            if (Time.frameCount == _frame) return;
            _frame = Time.frameCount;
            try { Frame(); Note = ""; }
            catch (System.Exception e)
            {
                if (Note != e.Message) GooPlugin.Log.LogError(e);
                Note = e.Message;
            }
        }

        // ------------------------------------------------------------------ emitters

        public Emitter AddEmitter(int id = -1)
        {
            if (Emitters.Count >= 100) return null;
            // not 1, 2, 3: Timeline's tracks go by it, and those of an imported scene must not land on another goo
            if (id <= 0) do id = UnityEngine.Random.Range(100, 10000); while (ById(id) != null);
            var e = new Emitter { Sys = this, Id = id };
            e.Index = Emitters.Count;
            TakeSetup(e, null);
            int no = 1;
            while (Emitters.Exists(x => x.Name == "Goo " + no)) no++;
            e.Name = "Goo " + no;
            Emitters.Add(e);
            return e;
        }

        public void RemoveEmitter(Emitter e)
        {
            Live(() => Remove(e));
        }

        private void Remove(Emitter e)
        {
            Pairs.EmitterGone(this, e);
            Strands.ClearEmitter(e.Index);
            Pools.ClearEmitter(e.Index);
            for (int i = 0; i < _held.Length; i++) if (_held[i].Em == e) _held[i].Used = false;
            int at = Emitters.IndexOf(e);
            if (at < 0) return;
            Emitters.RemoveAt(at);
            Rain.EmitterGone(at); Foam.EmitterGone(at); e.Fill.Dispose();
            // painted goo stays, in the colour it has now
            for (int i = 0; i < Strands.NCount; i++)
                if (Strands.N[i].Em == at) { Strands.N[i].Em = -1; Strands.N[i].OwnCol = true; Strands.N[i].Col = e.Colour; }
            for (int i = 0; i < Pools.Count; i++)
                if (Pools.A[i].Em == at) { Pools.A[i].Em = -1; Pools.A[i].OwnCol = true; Pools.A[i].Col = e.Colour; }
            // nodes carry the index
            for (int i = 0; i < Strands.NCount; i++) if (Strands.N[i].Em > at) Strands.N[i].Em--;
            for (int i = 0; i < Pools.Count; i++) if (Pools.A[i].Em > at) Pools.A[i].Em--;
            Strands.Films.Follow(at, -1);
            for (int i = 0; i < Emitters.Count; i++) Emitters[i].Index = i;
            Pools.Recount();
            Strands.Recount();
            _nextSkins = 0f;
        }

        public Emitter ById(int id)
        {
            for (int i = 0; i < Emitters.Count; i++) if (Emitters[i].Id == id) return Emitters[i];
            return null;
        }

        public void RemoveAll()
        {
            foreach (var e in Emitters) e.Fill.Dispose();
            Emitters.Clear();
            foreach (var m in _meshes) m.Hide();
            Rain.Clear(); Foam.Clear();
            Strands.Clear(false);
            Pools.Clear(false);
            Pairs.Clear();
            Strokes.Clear();
            System.Array.Clear(_held, 0, _held.Length);
            Rec.Drop();
            Rec.SaveInScene = false;
            Rec.Prewarm = 1;
            Rec.Blend = 0.5f;
            ExtraObjects.Clear();
            Picked.Clear();
            Outside.Clear();
            Rec.PileBlend = 1.5f;
            Frozen = false;
            _nextSkins = 0f;
            // nothing of the last scene is left over
            _undo = null;
            _live = null;
            Look = new GooLook();
            FloorOn = UsePlanes = ProtectPaint = true;
            FloorY = ClearFade = 0f;
            ClearAtLoop = false;
            SimSpeed = 1f;
            FollowScale = true;
            Strands.MaxNodes = 1200;
            Strands.Skin.Detail = 1;
            ClearAll.Forget();
        }

        /// <summary>
        /// A Studio object was deleted: nothing may go on using its number, because Studio gives it to the next object
        /// that is added.
        /// </summary>
        public void Deleted(int key)
        {
            if (key < 0) return;
            foreach (var e in Emitters)
            {
                if (e.Src.Key == key) e.Src.Set(null);
                if (e.Second.Key == key) e.Second.Set(null);
                if (e.Shader.Key == key) e.Shader.Set(null);
            }
            ExtraObjects.Remove(key);
            Picked.Remove(key); Outside.Remove(key);
            foreach (var e in Emitters) { e.Surfaces.Remove(key); e.Picked.Remove(key); e.Outside.Remove(key); }
            _nextSkins = 0f;
        }

        // ------------------------------------------------------------------ held points

        public int NewHeld(Emitter e, int which, Vector3 off)
        {
            for (int i = 0; i < _held.Length; i++)
                if (!_held[i].Used)
                {
                    _held[i] = new HeldPt { Em = e, Which = which, Off = off, Used = true, Fly = -1f };
                    return i;
                }
            if (_held.Length >= 2048) return -1;
            int n = _held.Length;
            System.Array.Resize(ref _held, n * 2);
            _held[n] = new HeldPt { Em = e, Which = which, Off = off, Used = true, Fly = -1f };
            return n;
        }

        public void FreeHeld(int i) { if (i >= 0 && i < _held.Length) _held[i].Used = false; }

        /// <summary>The point becomes a string's end that flies from where it is on the source to `to` on the other end.</summary>
        public void Launch(int i, Vector3 to, Vector3 bend)
        {
            if (i < 0 || i >= _held.Length || !_held[i].Used) return;
            _held[i].Fly = 0f; _held[i].Off2 = to; _held[i].Bend = bend;
        }

        /// <summary>How far it has flown, 0..1; at 1 it holds on to the other end.</summary>
        public void SetFly(int i, float t)
        {
            if (i < 0 || i >= _held.Length || !_held[i].Used || _held[i].Fly < 0f) return;
            if (t < 1f) { _held[i].Fly = t; return; }
            _held[i].Fly = -1f; _held[i].Which = 1; _held[i].Off = _held[i].Off2;
        }

        public Vector3 HeldPoint(int i)
        {
            var none = new Vector3(float.NaN, 0f, 0f);
            if (i < 0 || i >= _held.Length || !_held[i].Used || _held[i].Em == null) return none;
            var h = _held[i];
            if (h.Fly >= 0f) return FlyPoint(h);
            var p = h.Which == 0 ? h.Em.Src : h.Em.Second;
            if (!p.Ok) return none;
            return On(p, h.Off);
        }

        private static Vector3 On(Place p, Vector3 off)
        {
            Vector3 r, f;
            p.Frame(out r, out f);
            return p.Pos + r * off.x + f * off.y + p.Dir * off.z;
        }

        /// <summary>
        /// On the way from the source to the other end: it leaves the way the source points and bends towards the
        /// other end; straight when the source points away. Both ends are taken where they are now, so it follows them.
        /// </summary>
        private static Vector3 FlyPoint(HeldPt h)
        {
            Place s = h.Em.Src, o = h.Em.Second;
            if (!s.Ok || !o.Ok) return new Vector3(float.NaN, 0f, 0f);
            Vector3 a = On(s, h.Off), b = On(o, h.Off2), ab = b - a;
            float d = ab.magnitude;
            Vector3 r, f;
            s.Frame(out r, out f);
            float aim = d > 1e-5f ? Mathf.Clamp01(3f * Vector3.Dot(s.Dir, ab / d)) : 0f;
            Vector3 c = Vector3.Lerp(0.5f * (a + b), a + s.Dir * (0.35f * d), aim) + (r * h.Bend.x + f * h.Bend.y) * d;
            // quick out, slowing as it gets there
            float u = Mathf.Clamp01(h.Fly), t = Mathf.Lerp(u, u * (2f - u), 0.5f), m = 1f - t;
            return m * m * a + 2f * m * t * c + t * t * b;
        }

        /// <summary>How long the way of a flying end is, about.</summary>
        public float FlyLength(int i)
        {
            if (i < 0 || i >= _held.Length || !_held[i].Used || _held[i].Fly < 0f) return 0f;
            var h = _held[i];
            float f0 = h.Fly, len = 0f;
            Vector3 was = Vector3.zero;
            for (int k = 0; k <= 6; k++)
            {
                h.Fly = k / 6f;
                Vector3 p = FlyPoint(h);
                if (float.IsNaN(p.x)) return 0f;
                if (k > 0) len += (p - was).magnitude;
                was = p;
            }
            h.Fly = f0;
            return len;
        }

        public bool HeldInfo(int i, out HeldPt h)
        {
            h = default(HeldPt);
            if (i < 0 || i >= _held.Length || !_held[i].Used) return false;
            h = _held[i];
            return h.Em != null;
        }

        private void SweepHeld()
        {
            for (int i = 0; i < Strands.NCount; i++)
            {
                if (Strands.N[i].St != Ns.Held) continue;
                // nothing on it any more: it becomes a drop on the spot, unless it is still swelling
                if (Strands.N[i].Deg == 0 && Strands.N[i].Age > 0.6f && !Swelling(i))
                {
                    FreeHeld(Strands.N[i].Holder);
                    Strands.N[i].St = Ns.Free;
                    Strands.N[i].Holder = -1;
                    Strands.N[i].V = Vector3.zero;
                    Strands.N[i].Ignore = 0f;
                }
            }
            // points whose blob died
            if ((Time.frameCount & 63) != 0) return;
            var live = new HashSet<int>();
            for (int i = 0; i < Strands.NCount; i++) if (Strands.N[i].St == Ns.Held) live.Add(Strands.N[i].Holder);
            for (int i = 0; i < _held.Length; i++) if (_held[i].Used && !live.Contains(i)) _held[i].Used = false;
        }

        private bool Swelling(int i)
        {
            int em = Strands.N[i].Em;
            return em >= 0 && em < Emitters.Count && Emitters[em].Owns(i);
        }

        // ------------------------------------------------------------------ surfaces

        private void Surfaces()
        {
            var skin = Strands.Skin;
            var planes = skin.Planes;
            planes.Clear();
            // the floor and Plane Collider planes are there for the sources that want them; goo without a source
            // lands on what is there (with no source at all: as the scene says)
            int ne = Emitters.Count;
            bool floor = ne == 0 && FloorOn, others = ne == 0 && UsePlanes;
            if (skin.FloorFor.Length != ne) { skin.FloorFor = new bool[ne]; skin.PlanesFor = new bool[ne]; }
            for (int i = 0; i < ne; i++)
            {
                skin.FloorFor[i] = Emitters[i].FloorOn; skin.PlanesFor[i] = Emitters[i].UsePlanes;
                floor |= Emitters[i].FloorOn; others |= Emitters[i].UsePlanes;
            }
            if (floor) planes.Add(new GooPlane { Point = new Vector3(0f, FloorY, 0f), Normal = Vector3.up, Strength = 1f, Infinite = true, Floor = true });
            if (others) PlaneBridge.Collect(planes);

            var dic = Singleton<Studio.Studio>.Instance?.dicObjectCtrl;
            if (dic == null) return;
            if (dic.Count != _objects) { _objects = dic.Count; ObjectsVersion++; _nextSkins = 0f; }
            int outfits = 17 + ne * 7919;
            foreach (int key in SurfaceKeys())
            {
                var c = MeshFinder.Chara(Place.Lookup(key));
                if (c != null) unchecked { outfits = outfits * 31 + MeshFinder.Outfit(c); }
            }
            if (outfits != _outfits) { _outfits = outfits; _nextSkins = 0f; }
            if (Time.realtimeSinceStartup < _nextSkins) return;
            _nextSkins = Time.realtimeSinceStartup + 5f;
            MeshFinder.ReadRoots();
            // each source's own list; a mesh in several is made once, and knows whose goo lands on it
            var want = new Dictionary<Renderer, bool[]>();
            var found = new Dictionary<int, List<FoundMesh>>();
            foreach (var m in Strands.Skin.Meshes) { m.OutFor = null; m.OutAll = m.AnyOut = false; }
            for (int ei = -1; ei < ne; ei++)
            {
                // without sources the scene's own list (goo without a source lands on all)
                if (ei < 0 && ne > 0) continue;
                List<int> keys = ei < 0 ? ExtraObjects : Emitters[ei].Surfaces;
                var picked = ei < 0 ? Picked : Emitters[ei].Picked;
                foreach (int key in keys)
                {
                    var oci = Place.Lookup(key);
                    HashSet<string> only;
                    if (!picked.TryGetValue(key, out only) && oci is OCIChar) only = MeshFinder.Usual;
                    List<FoundMesh> all;
                    if (!found.TryGetValue(key, out all)) found[key] = all = new List<FoundMesh>(MeshFinder.Of(oci));
                    var cha = MeshFinder.Chara(oci);
                    bool outside = (ei < 0 ? Outside : Emitters[ei].Outside).Contains(key) && (ei < 0 || !Emitters[ei].IsPuddle);
                    foreach (var f in all)
                    {
                        if (f.Rend == null || !(only == null || only.Contains(f.Path) || (f.Group != "" && only.Contains(f.Group)))) continue;
                        bool[] by;
                        if (!want.TryGetValue(f.Rend, out by))
                        {
                            want[f.Rend] = by = ne > 0 ? new bool[ne] : null;
                            int at = Register(f.Rend, key, f.Path, cha);
                            Strands.Skin.Meshes[at].For = by;
                            Strands.Skin.Meshes[at].Bare = cha != null && (f.Group == "@body" || f.Group == "@face");
                        }
                        if (ei >= 0) by[ei] = true;
                        if (!outside) continue;
                        var sm = Strands.Skin.Meshes[Register(f.Rend, key, f.Path, cha)];
                        sm.OutAll = sm.AnyOut = true;
                        if (ei >= 0) (sm.OutFor ?? (sm.OutFor = new bool[ne]))[ei] = true;
                    }
                }
            }
            // gone ones: the indices nodes carry must not shift, so a dead entry stays as an empty one. One that goo
            // still lies on stays, but no new goo lands on it
            foreach (var m in Strands.Skin.Meshes)
            {
                if (m.Rend == null || want.ContainsKey(m.Rend)) continue;
                if (m.Users == 0) { m.Rend = null; m.Dispose(); }
                else m.For = new bool[ne];
            }
        }

        /// <summary>Every item and character some goo lands on.</summary>
        private IEnumerable<int> SurfaceKeys()
        {
            if (Emitters.Count == 0) { foreach (int k in ExtraObjects) yield return k; yield break; }
            _keys.Clear();
            foreach (var e in Emitters) foreach (int k in e.Surfaces) if (_keys.Add(k)) yield return k;
        }

        private readonly HashSet<int> _keys = new HashSet<int>();

        private readonly Dictionary<int, int> _index = new Dictionary<int, int>();      // renderer -> place in the list

        public int Register(Renderer r, int key, string path, ChaControl cha)
        {
            var list = Strands.Skin.Meshes;
            int free = -1, known, id = r.GetInstanceID();
            if (_index.TryGetValue(id, out known) && known < list.Count && list[known].Rend == r)
            {
                list[known].OwnerKey = key;
                list[known].Path = path;
                return known;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Rend == r) { _index[id] = i; return i; }
                // a recording knows meshes by their place in this list
                if (list[i].Rend == null && list[i].Users == 0 && free < 0 && Rec.Frames.Count == 0) free = i;
            }
            var m = new SkinMesh(r) { OwnerKey = key, Path = path, Cha = cha };
            if (free < 0) { free = list.Count; list.Add(m); }
            else { list[free].Dispose(); list[free] = m; }
            _index[id] = free;
            return free;
        }

        /// <summary>Moves the surfaces to where they are this frame.</summary>
        /// <summary>`shown`: the goo is a recorded frame, whose anchors GooRecording puts onto the meshes of now.</summary>
        public void PlaceSurfaces(float ahead, bool shown = false)
        {
            Vector3 min = Vector3.one * 1e9f, max = -min;
            bool any = false;
            Strands.Extent(ahead, ref min, ref max, ref any);
            Pools.Extent(Strands.Skin, ref min, ref max, ref any);
            Rain.Extent(Strands.Skin, ahead, ref min, ref max, ref any);
            Foam.Extent(Strands.Skin, ahead, ref min, ref max, ref any);
            for (int i = 0; i < Emitters.Count; i++)
                if (Emitters[i].Src.Ok)
                {
                    any = true;
                    min = Vector3.Min(min, Emitters[i].Src.Pos - Vector3.one * 0.05f);
                    max = Vector3.Max(max, Emitters[i].Src.Pos + Vector3.one * 0.05f);
                }
            // 1.0.4: a balloon that is dented by what it touches
            bool felt = false;
            foreach (var e in Emitters) if (e.Src.Ok && e.Fill.Feels) { e.Fill.Extent(ref min, ref max); any = felt = true; }
            // no goo, and none leaving a source this frame: the meshes near a source keep their shapes ready but are not
            // posed (that is most of what a character costs); the first goo finds them posed in the next frame's pass
            bool goo = Strands.Alive > 0 || Pools.Alive > 0 || Rain.Any || Foam.Any || felt;
            for (int i = 0; i < Emitters.Count && !goo; i++) goo = Emitters[i].Busy;
            // a puddle stirred by bodies needs their shapes where it is, goo or not; without goo only their points
            SkinMesh.Loose = !goo;
            if (Puddles.Extent(ref min, ref max, ref any)) goo = true;
            // an export, or goo being put back, waits until every shape is made
            Strands.Skin.Frame(min, max, any, Capturing || Loading, goo);
            // a mesh swapped for another under the goo (BubbleBody set a body up or let it go): onto the new one
            foreach (int surf in Strands.Skin.SwappedNow)
            {
                int fell = shown ? 0 : Strands.Reanchor(surf, 0.015f) + Pools.Reanchor(Strands.Skin, surf, 0.015f);
                Pairs.Refit(Strands, surf);
                Strokes.Refit(Strands, surf);
                Foam.Reanchor(Strands.Skin, surf, 0.015f);
                SwapNote = Strands.Skin.Meshes[surf].Rend.name + " swapped at frame " + Time.frameCount + ": " + fell + " fell";
            }
        }

        /// <summary>For the tests: what the last mesh swap under goo did.</summary>
        public string SwapNote = "";

        public int FindMesh(int key, string path)
        {
            var list = Strands.Skin.Meshes;
            for (int i = 0; i < list.Count; i++) if (list[i].Rend != null && list[i].OwnerKey == key && list[i].Path == path) return i;
            return -1;
        }

        /// <summary>
        /// Goo lands on this item or character. `only`: paths and groups of it; null = all of an item, body and clothes
        /// of a character. `to`: of this source only; null = of every source, and of the sources made after.
        /// </summary>
        public void AddSurface(int key, HashSet<string> only) => AddSurface(key, only, null);

        public void AddSurface(int key, HashSet<string> only, Emitter to)
        {
            if (key < 0) return;
            if (to != null) Put(to.Surfaces, to.Picked, key, only);
            else
            {
                Put(ExtraObjects, Picked, key, only);
                foreach (var e in Emitters) Put(e.Surfaces, e.Picked, key, only);
            }
            RefreshSurfaces();
        }

        private static void Put(List<int> keys, Dictionary<int, HashSet<string>> picked, int key, HashSet<string> only)
        {
            if (!keys.Contains(key)) keys.Add(key);
            if (only == null) picked.Remove(key); else picked[key] = new HashSet<string>(only);
        }

        /// <summary>Goo of this source (null: of every source) no longer lands on it.</summary>
        public void RemoveSurface(int key, Emitter from = null)
        {
            if (from != null) { from.Surfaces.Remove(key); from.Picked.Remove(key); from.Outside.Remove(key); }
            else
            {
                ExtraObjects.Remove(key); Picked.Remove(key); Outside.Remove(key);
                foreach (var e in Emitters) { e.Surfaces.Remove(key); e.Picked.Remove(key); e.Outside.Remove(key); }
            }
            RefreshSurfaces();
        }

        /// <summary>What a source's goo lands on; the scene's own list for null.</summary>
        public List<int> SurfacesOf(Emitter e) => e != null ? e.Surfaces : ExtraObjects;
        public Dictionary<int, HashSet<string>> PickedOf(Emitter e) => e != null ? e.Picked : Picked;
        public HashSet<int> OutsideOf(Emitter e) => e != null ? e.Outside : Outside;

        /// <summary>0.22.0: goo of this source (null: of every source) lands only on the outside of it, or on both sides again.</summary>
        public void SetOutside(int key, bool on, Emitter of = null)
        {
            foreach (var set in of != null ? new[] { of.Outside } : new[] { Outside }.Concat(Emitters.Select(e => e.Outside)).ToArray())
                if (on) set.Add(key); else set.Remove(key);
            RefreshSurfaces();
        }

        /// <summary>
        /// A new source starts as `from` is (the one open in the window): its look, clearing, limit and what it lands on.
        /// Without one, as the scene is: an old scene's settings, or the defaults.
        /// </summary>
        public void TakeSetup(Emitter e, Emitter from)
        {
            if (from == e) return;
            e.Look = (from != null ? from.Look : Look).Clone();
            e.ClearAtLoop = from != null ? from.ClearAtLoop : ClearAtLoop;
            e.ClearFade = from != null ? from.ClearFade : ClearFade;
            e.MaxBlobs = from != null ? from.MaxBlobs : Strands.MaxNodes;
            e.FloorOn = from != null ? from.FloorOn : FloorOn;
            e.UsePlanes = from != null ? from.UsePlanes : UsePlanes;
            e.TakeSurfaces(SurfacesOf(from), PickedOf(from), OutsideOf(from));
            _nextSkins = 0f;
        }

        public void RefreshSurfaces() { _nextSkins = 0f; Surfaces(); }

        /// <summary>
        /// 0.10.0: a source becomes goo, rain or a puddle. What was flowing stops; rain or a puddle that still has the
        /// goo colour gets the Water look.
        /// </summary>
        public void SetKind(Emitter e, int kind)
        {
            if (e == null) return;
            e.P[(int)Pm.Kind] = Mathf.Clamp(kind, 0, 2);
            e.P[(int)Pm.Emitting] = 0f;
            e.Reset();
            Rain.ClearEmitter(e.Index); Foam.ClearEmitter(e.Index); e.Fill.Clear(0f);
            var d = Params.All;
            bool gooColour = e[Pm.ColR] == d[(int)Pm.ColR].Default && e[Pm.ColG] == d[(int)Pm.ColG].Default && e[Pm.ColB] == d[(int)Pm.ColB].Default;
            if (kind != 0 && gooColour) GooPresets.PutLook("Water", e, Look);
            RefreshSurfaces();
        }

        // ------------------------------------------------------------------ clearing

        public void DoClearAll(bool fromButton)
        {
            Live(() =>
            {
                if (fromButton) _undo = GooState.Write(this);
                ClearsFired++;
                // rain's drops, splashes and wet patches go at once (they are not kept by Undo)
                Rain.Clear(); Foam.Clear();
                // each source's goo fades as that source says; goo without a source as the scene says
                foreach (var e in Emitters) e.Fill.Clear(e.ClearFade, true);
                bool same = true;
                foreach (var e in Emitters) same &= Mathf.Abs(e.ClearFade - ClearFade) < 1e-4f;
                if (same && ClearFade > 0.01f)
                {
                    Strands.StartFade(-1, 1f / ClearFade, ProtectPaint);
                    Pools.StartFade(-1, 1f / ClearFade, ProtectPaint);
                }
                else if (same)
                {
                    Strands.Clear(ProtectPaint);
                    Pools.Clear(ProtectPaint);
                }
                else
                {
                    foreach (var e in Emitters) ClearOf(e.Index, e.ClearFade, ProtectPaint);
                    ClearOf(-1, ClearFade, ProtectPaint);
                }
                // the button, with painted goo: the two-point strings go too (Undo clear brings them back). Not a keyed
                // clear: that would take them for good on the first loop
                if (fromButton && !ProtectPaint) { Pairs.RemoveAll(this); Strokes.Clear(); }
                foreach (var e in Emitters) e.Reset();
            });
        }

        /// <summary>The goo of one emitter (-1: goo without one) goes, at once or fading over `fade` seconds.</summary>
        private void ClearOf(int em, float fade, bool keepPaint)
        {
            if (em >= 0) { Rain.ClearEmitter(em); Foam.ClearEmitter(em); Emitters[em].Fill.Clear(fade, true); }
            if (fade > 0.01f)
            {
                Strands.StartFade(em < 0 ? -2 : em, 1f / fade, keepPaint);
                Pools.StartFade(em < 0 ? -2 : em, 1f / fade, keepPaint);
            }
            else
            {
                Strands.ClearEmitter(em, keepPaint);
                Pools.ClearEmitter(em, keepPaint);
            }
        }

        public void DoClear(Emitter e)
        {
            Live(() =>
            {
                ClearOf(e.Index, e.ClearFade, true);
                e.Reset();
            });
        }

        /// <summary>Every source clears at loop start, and goo without one does too: all of it goes, as before 0.5.0.</summary>
        private bool ClearsAllAtLoop()
        {
            if (Emitters.Count == 0) return ClearAtLoop;
            foreach (var e in Emitters) if (!e.ClearAtLoop || e.Keep > 0f) return false;
            return true;
        }

        /// <summary>Most blobs of all sources together.</summary>
        public int TotalCap()
        {
            int n = 0;
            foreach (var e in Emitters) n += e.MaxBlobs;
            return Mathf.Min(StrandSolver.HardMax, Mathf.Max(n, Strands.MaxNodes));
        }

        /// <summary>Painted goo too, at once.</summary>
        public void ClearEverything()
        {
            Live(() => { _undo = GooState.Write(this); Rain.Clear(); Foam.Clear(); foreach (var e in Emitters) e.Fill.Clear(0f); Strands.Clear(false); Pools.Clear(false); Pairs.RemoveAll(this); Strokes.Clear(); });
        }

        /// <summary>0.19.0: the brush's last strokes.</summary>
        public readonly StrokeLog Strokes = new StrokeLog();

        private byte[] _undo;
        public bool CanUndo => _undo != null;

        public void Undo()
        {
            if (_undo == null) return;
            if (_live != null) _live = _undo;
            else GooState.Read(this, _undo, null);
            _undo = null;
        }

        // ------------------------------------------------------------------ while a recording is shown

        private byte[] _live;         // the goo itself, put away meanwhile

        /// <summary>The goo as it is without the recording.</summary>
        public byte[] SaveState() => _live ?? GooState.Write(this);

        /// <summary>Does something to the goo itself, also while a recording is shown in its place.</summary>
        private void Live(System.Action a)
        {
            if (_live == null) { a(); return; }
            GooState.Read(this, _live, null);
            a();
            _live = GooState.Write(this);
        }

        /// <summary>The goo that was put away is not wanted any more.</summary>
        public void ForgetLive() { _live = null; }

        /// <summary>The goo itself again, as it was before the recording was shown.</summary>
        public void BackToLive() { if (_live != null) { var b = _live; _live = null; GooState.Read(this, b, null); } }

        // ------------------------------------------------------------------ time

        public bool Capturing => Time.captureFramerate > 0;

        private float _idle;          // where Timeline's cursor was before it began to play

        /// <summary>Time that passed this frame, and whether a loop began. -1 = scrubbed back. `started`: Timeline was started from the top.</summary>
        private float Delta(out bool wrapped, out bool started)
        {
            wrapped = started = false;
            if (TimelineClock.IsPlaying)
            {
                float now = TimelineClock.PlaybackTime, was = _lastTl;
                _lastTl = now;
                _from = was; _to = now;
                if (was < 0f) { started = _idle < 1e-3f; return Time.deltaTime; }
                if (now < was)
                {
                    float d = TimelineClock.Elapsed(was, now);
                    wrapped = true;
                    // an export stops Timeline and starts over after its prewarm: a loop, not a scrub
                    if (d < 0f) return Capturing ? Time.deltaTime : -1f;
                    return d;
                }
                return now - was;
            }
            _idle = TimelineClock.PlaybackTime;
            if (Capturing)
            {
                // Timeline stopped in an export: goo holds still
                return TimelineClock.Installed && _lastTl >= 0f ? 0f : Time.deltaTime;
            }
            _lastTl = -1f;
            return Time.deltaTime;
        }

        private float _from = -1f, _to;

        private void Skipped(float delta, bool wrapped, string only = null)
        {
            // pulses are a tenth of a second long
            if (delta < 0.04f || delta > 1f || _from < 0f) return;
            try { TimelineKeys.Skipped(this, _from, _to, wrapped, only); }
            catch (System.Exception e) { GooPlugin.Log.LogWarning("Keys: " + e.Message); }
        }

        /// <summary>The same random numbers in each loop: seeded from where the loop is.</summary>
        private void Seed(float t)
        {
            unchecked { Strands.Rand = (uint)(Mathf.RoundToInt(t * 60f) * 2654435761u) ^ 0x5bd1e995u; }
            if (Strands.Rand == 0) Strands.Rand = 1;
            Rain.Seed(t);
            Foam.Seed(t);
            for (int i = 0; i < Emitters.Count; i++) if (Emitters[i].Fill.Sim != null) Emitters[i].Fill.Sim.Rand = (Strands.Rand ^ ((uint)(i + 1) * 0x9E3779B9u)) | 1u;
        }

        // ------------------------------------------------------------------ the frame

        private bool _late;           // goo lies on something with bones: it is drawn where that is at the very end

        /// <summary>
        /// Some plugins move a character's bones in onPreCull, after everything here was placed. The goo on it goes
        /// along, and only then the list of what is drawn is made. Once per frame, before the first render of it.
        /// </summary>
        private void OnCull(Camera cam)
        {
            if (Mirrored(cam)) { if (GoesInMirror(cam)) Draw.MirrorBegin(cam, true); return; }
            if (OnItem(cam))
            {
                if (!GoesInScreen(cam)) return;
                // it draws before the studio camera, for which bones may still be moved: that one gets its own late pass
                if (_late && !BubbleBridge.WillSolve) { LatePass(); _late = true; }
                if (Draw.InView(cam, BubbleDraw)) Draw.MirrorBegin(cam, false);
                return;
            }
            if (!_late || !Draw.Draws(cam)) return;
            // BubbleBody still reshapes the skin in this culling: what lies on it goes after that (OnBubble)
            if (BubbleBridge.WillSolve) { LateWaits++; return; }
            LatePass();
        }

        /// <summary>For the tests: late passes that waited for BubbleBody, and those run again for a picture.</summary>
        public int LateWaits, LateAgain;

        /// <summary>BubbleBody has written the skin it reshapes.</summary>
        private void OnBubble(Camera cam)
        {
            if (_late) { LatePass(); return; }
            // a picture or export re-rendered later in the frame, for which BubbleBody solved the skin again: the goo
            // on it goes with it (a recording shown in its place is put where it is drawn too)
            if (_lateDone == Time.frameCount && cam != null && (Capturing || cam.targetTexture != null) && Draw.Draws(cam) && AnyLive())
            {
                LateAgain++;
                LatePass();
            }
        }

        private bool AnyLive()
        {
            var ms = Strands.Skin.Meshes;
            for (int i = 0; i < ms.Count; i++) if (ms[i].Live && ms[i].Users > 0 && ms[i].Alive) return true;
            return false;
        }

        private int _lateDone = -1;
        private bool _still;          // goo stands still this frame

        /// <summary>
        /// What lies on characters is put where they are now, and only then the list of what is drawn is made. Once per
        /// frame, before the first render of it.
        /// </summary>
        private void LatePass()
        {
            _late = false;
            _lateDone = Time.frameCount;
            try
            {
                var w = Stopwatch.StartNew();
                long t = Prof.Now;
                Strands.Skin.Refresh(); t = Prof.Lap(Prof.Refresh, t);
                if (!Rec.Playing(this)) { for (int i = 0; i < Emitters.Count; i++) { Emitters[i].Src.Late(); Emitters[i].Second.Late(); } Strands.FollowHeld(); }
                t = Prof.Lap(Prof.Places, t);
                Strands.FollowSkin(Rec.Playing(this));
                if (!Rec.Playing(this)) Pairs.Pose(Strands, 0f, _still);
                t = Prof.Lap(Prof.FollowStrands, t);
                Pools.FollowSkin(Strands.Skin, Rec.Playing(this));
                if (Foam.Any) Foam.Follow(this);
                t = Prof.Lap(Prof.FollowPools, t);
                for (int i = 0; i < _meshes.Count; i++) _meshes[i].Splats.Clear();
                MakeSplats(); t = Prof.Lap(Prof.Splats, t);
                Draw.Upload(Emitters.Count, _lookOf ?? (_lookOf = LookOf)); Prof.Lap(Prof.Upload, t);
                SplatCount = Draw.Count;
                MsLate = (float)w.Elapsed.TotalMilliseconds;
            }
            catch (System.Exception e)
            {
                if (Note != e.Message) GooPlugin.Log.LogError(e);
                Note = e.Message;
            }
        }

        /// <summary>
        /// 0.21.0: a mirror's camera: what it sees is mirrored, left and right swapped. That is so for the game's mirrors, for
        /// water that mirrors and for a puddle's own (PuddleMirror), whatever made them, and for no other camera.
        /// </summary>
        public static bool Mirrored(Camera cam)
        {
            Matrix4x4 m = cam.worldToCameraMatrix;
            return m.m00 * (m.m11 * m.m22 - m.m12 * m.m21) - m.m01 * (m.m10 * m.m22 - m.m12 * m.m20) + m.m02 * (m.m10 * m.m21 - m.m11 * m.m20) > 0f;
        }

        /// <summary>There is goo, bubbles or water to be drawn in it, and it shows what is on the goo's layer.</summary>
        private bool GoesInMirror(Camera cam)
        {
            if (!GooPlugin.InMirrors.Value || !Draw.Ok || (cam.cullingMask & (1 << 10)) == 0) return false;
            _othersSeen = Time.frameCount;
            return Draw.Count > 0 || AnyFill || BubbleDraw.Any || Puddles.List.Count > 0;
        }

        // Goo out of the studio camera's view is left out on screen: not while a mirror or an item's camera looks as well
        private int _othersSeen = -100, _screensSeen = -100;

        private bool GoesInScreen(Camera cam)
        {
            if (!GooPlugin.InScreens.Value || !Draw.Ok || (cam.cullingMask & (1 << 10)) == 0) return false;
            _othersSeen = _screensSeen = Time.frameCount;
            return Draw.Count > 0 || AnyFill || BubbleDraw.Any;
        }

        private readonly Dictionary<int, bool> _onItem = new Dictionary<int, bool>();
        private int _onItemAt = -1;

        /// <summary>1.0.3: a camera that belongs to an object in the scene and draws a picture (camera and monitor items).</summary>
        private bool OnItem(Camera cam)
        {
            if (cam.targetTexture == null || cam == _cam) return false;
            if (_onItemAt != ObjectsVersion) { _onItemAt = ObjectsVersion; _onItem.Clear(); }
            bool yes; int id = cam.GetInstanceID();
            if (!_onItem.TryGetValue(id, out yes)) _onItem[id] = yes = cam.transform.root.name == "CommonSpace";
            return yes;
        }

        private void OnPost(Camera cam) { Draw.MirrorEnd(cam); }

        private void OnPre(Camera cam)
        {
            Puddles.Before(cam);
            // goo that still waits for its late place is drawn here where it was in the last picture
            Draw.MirrorRecord(cam, Look, BubbleDraw);
            if (!Draw.Ok || !Draw.Draws(cam)) return;
            // BubbleBody did not solve in a culling before this render: the goo is put on now, never left out
            if (_late) LatePass();
            long pt = Prof.Now;
            Draw.Record(cam, Look, BubbleDraw);
            Prof.Lap(Prof.Record, pt);
        }

        private System.Func<int, GooLook> _lookOf;

        /// <summary>The look a source's goo is drawn with; goo without a source has the scene's.</summary>
        public GooLook LookOf(int em) => em >= 0 && em < Emitters.Count ? Emitters[em].Look : Look;

        /// <summary>Sets one look field of every source and of goo without one (old scenes' Timeline tracks, tests).</summary>
        public void SetLookAll(System.Reflection.FieldInfo f, object v)
        {
            f.SetValue(Look, v);
            foreach (var e in Emitters) f.SetValue(e.Look, v);
        }

        private void Frame()
        {
            bool wrapped, started;
            float delta = Delta(out wrapped, out started);
            bool playing = TimelineClock.IsPlaying;

            if (!FollowScale && delta > 0f && Time.timeScale > 0.01f) delta /= Time.timeScale;

            bool keeps = false;
            System.Array.Clear(Pools.Keep, 0, Pools.Keep.Length);
            foreach (var e in Emitters) if (e.Keep > 0f) { Pools.Keep[e.Index] = e.Keep; keeps = true; }
            KeepsPile = keeps;

            if (Rec.Playing(this))
            {
                if (_live == null) _live = GooState.Write(this);
                // a recording holds no puddles or rain: they go on live (rain before the frame is drawn)
                Puddles.Sync(Emitters);
                Surfaces();
                if (wrapped || started) foreach (var e in Emitters) e.Foam.NewLoop();
                if (playing && TimelineClock.Installed) Skipped(FollowScale ? delta : delta * Time.timeScale, wrapped, "g_foam");
                foreach (var e in Emitters) e.FoamTrigger(playing);
                RainLive(delta, playing);
                PlayRecording();
                Puddles.Frame(this, Mathf.Max(0f, delta), Draw, wrapped || started || delta < 0f);
                return;
            }
            if (_live != null) { var b = _live; _live = null; GooState.Read(this, b, null); }

            if (wrapped || started)
            {
                // Stop puts Timeline's cursor on the keys at 0: without this they would not count as new when it plays
                foreach (var e in Emitters)
                {
                    e.Squirt.NewLoop(); e.Burst.NewLoop(); e.FadeBurst.NewLoop(); e.JuiceLoop(); e.Filling.NewLoop(); e.Between.NewLoop(); e.Clear.NewLoop(); e.Foam.NewLoop();
                }
                ClearAll.NewLoop();
            }
            if (wrapped)
            {
                _acc = 0f;
                Pairs.Rest();
                // recording the blend's tail: the goo goes on as if the loop had not ended
                if ((Rec.KeepsGoo && delta >= 0f) || (Rec.Recording && KeepsPile)) { }
                else if (delta < 0f || ClearsAllAtLoop()) { Rain.Clear(); Foam.Clear(); foreach (var e in Emitters) e.Fill.Clear(0f); Strands.Clear(ProtectPaint); Pools.Clear(ProtectPaint); foreach (var e in Emitters) e.Reset(); }
                else
                {
                    // each source as it is set; goo without a source when the scene says so
                    foreach (var e in Emitters)
                        if (e.ClearAtLoop && e.Keep <= 0f) { Rain.ClearEmitter(e.Index); Foam.ClearEmitter(e.Index); e.Fill.Clear(0f); Strands.ClearEmitter(e.Index, ProtectPaint); Pools.ClearEmitter(e.Index, ProtectPaint); e.Reset(); }
                    if (ClearAtLoop) { Strands.ClearEmitter(-1, ProtectPaint); Pools.ClearEmitter(-1, ProtectPaint); }
                }
                foreach (var e in Emitters) e.LoopStart();
            }
            if (delta < 0f) delta = 0f;

            for (int i = 0; i < Emitters.Count; i++) Emitters[i].Evaluate(Mathf.Max(delta, 1e-4f));
            if (playing) Seed(TimelineClock.PlaybackTime);

            if (playing && TimelineClock.Installed) Skipped(FollowScale ? delta : delta * Time.timeScale, wrapped);

            // keys and buttons: Clear goes before Squirt
            if (ClearAll.Fires(playing)) DoClearAll(false);
            foreach (var e in Emitters) if (e.Clear.Fires(playing)) DoClear(e);
            foreach (var e in Emitters) e.Triggers(playing);

            bool still = _still = Frozen || Loading || delta <= 0f;
            Puddles.Sync(Emitters);
            if (Emitters.Count == 0 && Strands.Alive == 0 && Pools.Alive == 0) { Draw.Clear(); SplatCount = 0; Rain.Clear(); Foam.Clear(); Trails.Hide(); BubbleDraw.Hide(); foreach (var m in _meshes) m.Hide(); Rec.Take(this); return; }

            long pt = Prof.Now;
            Surfaces();
            pt = Prof.Lap(Prof.Surfaces, pt);

            _sw.Reset(); _sw.Start();
            int steps = 0, wanted = 0;
            if (!still)
            {
                _acc += delta * SimSpeed;
                steps = Mathf.FloorToInt(_acc / StrandSolver.Step + 1e-3f);
                wanted = steps;
                // an export always goes the whole way; on screen a very heavy scene may stay behind
                // half of what the rest of the frame takes, at least 15 ms: a slow scene gets hardly slower by it
                float budget = Mathf.Clamp(0.5f * (Time.unscaledDeltaTime * 1000f - MsStep), 15f, 70f);
                int most = Mathf.Clamp(Mathf.FloorToInt(budget / Mathf.Max(0.05f, _stepMs)), 4, MaxSteps);
                if (!Capturing && steps > most) { steps = most; _acc = most * StrandSolver.Step; }
                _acc = Mathf.Max(0f, _acc - steps * StrandSolver.Step);
            }
            StepsLast = steps;
            PlaceSurfaces(Mathf.Max(steps, 1) * StrandSolver.Step);
            MsBake = (float)_sw.Elapsed.TotalMilliseconds;
            pt = Prof.Lap(Prof.Bake, pt);

            Strands.FollowSkin();
            Strands.FollowHeld();
            Pools.FollowSkin(Strands.Skin);
            pt = Prof.Lap(Prof.FollowFirst, pt);
            if (steps > 0) foreach (var e in Emitters) if (e.Fill.Sim != null || e.Fill.Skin) e.Fill.Frame(steps * StrandSolver.Step, _cam);
            int done = 0;
            for (int s = 0; s < steps; s++)
            {
                done++;
                Strands.StepsHere = s == 0 ? steps : 0;
                StrandSolver.Phase = 16; Pairs.Step(this);
                Strands.StepOnce();
                // 0.10.0: what fell into a puddle, then where rain landed
                Puddles.Catch(this, Strands, Emitters, StrandSolver.Step);
                RainLanded();
                pt = Prof.Now;
                Strands.Skin.Fresh = s == 0 ? steps : 0;
                // 0.11.0: rain's own drops
                Rain.Step(this, StrandSolver.Step, true);
                // 0.14.0: bubbles
                Foam.Step(this, StrandSolver.Step, (s + 1f) / steps); pt = Prof.Lap(Prof.Rain, pt);
                StrandSolver.Phase = 14; Pools.Step(StrandSolver.Step); pt = Prof.Lap(Prof.Pools, pt);
                StrandSolver.Phase = 15; foreach (var e in Emitters) e.Step(StrandSolver.Step, (float)s / steps, (s + 1f) / steps); pt = Prof.Lap(Prof.Emitters, pt);
                StrandSolver.Phase = 0;
            }
            if (done > 0) Strands.Skin.Remember();
            if (done > 0) foreach (var e in Emitters) e.Fill.FrameDone();
            Prof.Steps += done; Prof.Frames++;
            pt = Prof.Now;
            if (done > 0) _stepMs += (Mathf.Min(20f, ((float)_sw.Elapsed.TotalMilliseconds - MsBake) / done) - _stepMs) * 0.2f;
            StepsLast = done;
            if (wanted > 0) Speed += (Mathf.Min(1f, (float)done / wanted) - Speed) * 0.1f;
            Strands.Lengths();
            Pairs.Pose(Strands, 0f, still);
            SweepHeld();
            MsStep = (float)_sw.Elapsed.TotalMilliseconds - MsBake;
            pt = Prof.Lap(Prof.After, pt);

            Puddles.Frame(this, done * StrandSolver.Step, Draw, wrapped || started);
            pt = Prof.Lap(Prof.Puddles, pt);
            Present();
            Prof.Lap(Prof.Present, pt);
            MsDraw = (float)_sw.Elapsed.TotalMilliseconds - MsBake - MsStep + MsLate;
            Rec.Take(this);
        }

        private float _rainAcc;

        /// <summary>
        /// 0.11.0: while a recording is shown, rain goes on live over it, as puddles do: the surfaces are posed for it,
        /// and its drops start and fall in steps of the frame's time (seeded from where the loop is, as live goo).
        /// </summary>
        private void RainLive(float delta, bool playing)
        {
            bool any = Rain.Any || Foam.Any;
            foreach (var e in Emitters) any |= (e.IsRain && e.Src.Ok && e[Pm.Emitting] > 0.5f) || e.Foaming;
            if (!any) { _rainAcc = 0f; return; }
            if (playing) { Rain.Seed(TimelineClock.PlaybackTime); Foam.Seed(TimelineClock.PlaybackTime); }
            int steps = 0;
            if (!Frozen && delta > 0f)
            {
                _rainAcc += delta * SimSpeed;
                steps = Mathf.FloorToInt(_rainAcc / StrandSolver.Step + 1e-3f);
                if (steps > MaxSteps) { steps = MaxSteps; _rainAcc = 0f; }
                _rainAcc = Mathf.Max(0f, _rainAcc - steps * StrandSolver.Step);
            }
            PlaceSurfaces(Mathf.Max(steps, 1) * StrandSolver.Step);
            for (int s = 0; s < steps; s++)
            {
                Strands.Skin.Fresh = s == 0 ? steps : 0;
                Rain.Step(this, StrandSolver.Step, false);
                Foam.Step(this, StrandSolver.Step, (s + 1f) / steps);
                foreach (var e in Emitters) { e.RainStep(StrandSolver.Step, (float)s / steps, (s + 1f) / steps); e.FoamStep(StrandSolver.Step, (float)s / steps, (s + 1f) / steps); }
            }
            if (steps > 0) Strands.Skin.Remember();
        }

        private void PlayRecording()
        {
            // goo stuck on items is stored on their meshes, so those are needed
            Surfaces();
            for (int i = 0; i < Emitters.Count; i++) Emitters[i].Evaluate(1f / 60f);
            _tailShown = false;
            Rec.Show(this);
        }

        // ------------------------------------------------------------------ what is drawn

        private int[] _l0 = new int[512], _l1 = new int[512];
        private readonly List<GooMesh> _meshes = new List<GooMesh>();

        public GooMesh MeshOf(int em) => em >= 0 && em < _meshes.Count ? _meshes[em] : null;

        /// <summary>Makes the splats and hands them to what draws them: the built-in renderer, or a mesh with an item's material.</summary>
        /// <summary>0.10.0: puddles and bath water of the puddle sources.</summary>
        public readonly PuddleSet Puddles = new PuddleSet();

        /// <summary>0.10.1: the trails of falling rain drops, drawn as flat strips.</summary>
        public readonly RainTrails Trails = new RainTrails();

        /// <summary>0.14.0: draws the bubbles.</summary>
        public readonly BubbleDraw BubbleDraw = new BubbleDraw();

        /// <summary>0.11.0: rain and shower drops, their splashes and the wet patches they leave.</summary>
        public readonly RainSet Rain = new RainSet();

        /// <summary>0.14.0: the bubbles of BUBBLES.</summary>
        public readonly BubbleSet Foam = new BubbleSet();

        /// <summary>Rain drops and splash droplets that landed in the last step: each source splashes its own.</summary>
        private void RainLanded()
        {
            var l = Strands.Landed;
            for (int k = 0; k < l.Count; k++)
            {
                int i = l[k];
                if (i >= Strands.NCount || Strands.N[i].St != Ns.Stuck || Strands.N[i].Rain == 0) continue;
                int em = Strands.N[i].Em;
                if (em >= 0 && em < Emitters.Count) Emitters[em].Landed(i);
            }
            l.Clear();
        }

        public void Present()
        {
            while (_meshes.Count < Emitters.Count) _meshes.Add(new GooMesh());
            for (int i = 0; i < _meshes.Count; i++) _meshes[i].Splats.Clear();
            for (int i = 0; i < Emitters.Count; i++)
            {
                _mat[i] = Emitters[i][Pm.Material] > 0.5f ? Emitters[i].Shader.Current() : null;
            }
            bool own = false;
            for (int i = 0; i < Emitters.Count; i++) if (_mat[i] != null) own = true;
            _anyMat = own;
            _late = false;
            for (int i = 0; i < Emitters.Count && !_late; i++) _late = Emitters[i].Src.Tied || Emitters[i].Second.Tied;
            if (!_late) _late = Strands.Skin.AnyOnBones();
            if (_late)
            {
                // last in line, so after whatever else moves bones there
                Camera.onPreCull -= OnCull;
                Camera.onPreCull += OnCull;
            }
            else MsLate = 0f;
            if (own || !_late)
            {
                MakeSplats();
                Draw.Upload(Emitters.Count, _lookOf ?? (_lookOf = LookOf));
                SplatCount = Draw.Count;
            }
            var w = Stopwatch.StartNew();
            MeshTris = 0;
            MeshFull = false;
            for (int i = 0; i < _meshes.Count; i++)
            {
                if (i >= Emitters.Count || _mat[i] == null) { _meshes[i].Hide(); continue; }
                var e = Emitters[i];
                SplatCount += _meshes[i].Splats.Count;
                _meshes[i].Build(_cam, _mat[i], e[Pm.MeshDetail], e[Pm.UvScale], e.Look.Iso, e.Look.MergeRange, e.Look.Bias);
                MeshTris += _meshes[i].Triangles;
                MeshFull |= _meshes[i].Full;
            }
            MsMesh = (float)w.Elapsed.TotalMilliseconds;
        }

        private readonly Material[] _mat = new Material[128];

        /// <summary>The item's material a source's goo is drawn with, null = the built-in look.</summary>
        internal Material MatOf(int em) => em >= 0 && em < Emitters.Count && em < _mat.Length ? _mat[em] : null;

        private Vector4 _own;         // colour of goo whose emitter is gone
        private bool _hasOwn;

        private void Out(int em, ref Splat s)
        {
            if (_hasOwn) s.col = _own;
            else if (em >= 0 && em < Emitters.Count)
            {
                s.col = Emitters[em].Colour;
                if (_mat[em] != null) { _meshes[em].Splats.Add(s); return; }
            }
            else s.col = new Vector4(1f, 1f, 1f, 0.4f);
            if (_cull && !Seen(s.pos, s.radius + 0.01f)) return;
            Draw.Add(ref s, _hasOwn ? -1 : em);
        }

        private class Part
        {
            public Splat[] A = new Splat[1024];
            public short[] Em = new short[1024];
            public int N;

            public void Add(int em, ref Splat s)
            {
                if (N >= A.Length) { System.Array.Resize(ref A, N * 2); System.Array.Resize(ref Em, N * 2); }
                A[N] = s;
                Em[N++] = (short)em;
            }
        }

        private readonly Part[] _part = new Part[16];
        private int _parts;
        private System.Action<int, int> _strings;
        private Vector3 _eye, _look;
        private float _px;
        private bool _anyMat;
        private bool _tooMany;         // far more goo than usual: long threads are drawn coarser until it is less

        private static readonly Vector4 NoColour = new Vector4(1f, 1f, 1f, 0.4f);

        internal Vector4 ColourOf(int em) => em >= 0 && em < Emitters.Count ? Emitters[em].Colour : NoColour;

        /// <summary>The splats of some of the strings.</summary>
        private void LinkSplats(int from, int to)
        {
            int at = System.Threading.Interlocked.Increment(ref _parts) - 1;
            var o = _part[at] ?? (_part[at] = new Part());
            o.N = 0;
            var N = Strands.N;
            var L = Strands.L;
            Vector3 eye = _eye, look = _look;
            float pxWorld = _px;
            var s = new Splat();
            for (int i = from; i < to; i++)
            {
                if (!L[i].Alive) continue;
                int ia = L[i].A, ib = L[i].B;
                if (N[ia].St == Ns.Dead || N[ib].St == Ns.Dead || Hidden(N[ia].Surf) || Hidden(N[ib].Surf)) continue;
                Vector3 p1 = Seat(ref N[ia]), p2 = Seat(ref N[ib]);
                Vector3 d = p2 - p1;
                float len = d.magnitude;
                if (len < 1e-5f || len > 2f) continue;
                // juice: as wide as it was made, however far apart its blobs are; it vanishes by turning see-through
                bool keep = N[ia].Keep && N[ib].Keep;
                // told to the shader by a white no other goo has
                bool flying = keep && N[ia].Flies && Shines(N[ia].Em);
                float there = 1f;
                if (N[ia].Dissolves || N[ib].Dissolves)
                {
                    there = Mathf.Min(Opacity(ref N[ia]), Opacity(ref N[ib]));
                    if (there <= 0.004f) continue;
                }
                float gone = there - 1f;
                // out of view on screen (goo with an item's material casts shadows, so it stays)
                if (_cull && (N[ia].Em < 0 || N[ia].Em >= Emitters.Count || _mat[N[ia].Em] == null) && !Seen(0.5f * (p1 + p2), 0.5f * len + 0.03f)) continue;
                int ip = _l0[ia] == ib ? _l1[ia] : _l0[ia], iq = _l0[ib] == ia ? _l1[ib] : _l0[ib];
                if (keep) { ip = Onward(ia, ib, ip); iq = Onward(ib, ia, iq); }
                Vector3 p0 = ip >= 0 ? Seat(ref N[ip]) : p1 - d, p3 = iq >= 0 ? Seat(ref N[iq]) : p2 + d;
                s.col = N[ia].OwnCol ? N[ia].Col : ColourOf(N[ia].Em);
                bool own = N[ia].OwnCol;
                var pa = Strands.ParamsOf(N[ia].Em);
                float r0 = pa[(int)Pm.Thickness];
                float ra = Mathf.Max(0.0006f, Drawn(ref N[ia])), rb = Mathf.Max(0.0006f, Drawn(ref N[ib]));
                // a string is a thread between its blobs, not a tube as fat as they are
                float neck = Mathf.Min(1f, Mathf.Sqrt(Mathf.Min(N[ia].Vol, N[ib].Vol) / Mathf.Max(1e-12f, 3.14159f * len)) / Mathf.Max(0.0006f, Mathf.Min(ra, rb)));
                float thin = Mathf.Min(ra, rb) * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((len - 2f * Mathf.Min(ra, rb)) / 0.03f)) * Mathf.Lerp(0.75f, 1f, neck);
                float r_ = ra, r3 = rb;
                if (keep)
                {
                    thin = Mathf.Min(ra, rb);
                    if (ip >= 0) r_ = Mathf.Max(0.0006f, Drawn(ref N[ip]));
                    if (iq >= 0) r3 = Mathf.Max(0.0006f, Drawn(ref N[iq]));
                }
                float wa = White(ref N[ia], r0), wb = White(ref N[ib], r0);
                if (L[i].Web) { wa *= 0.65f; wb *= 0.65f; }
                float lay = Mathf.Min(N[ia].Lay, N[ib].Lay);
                bool skin = lay > 0.02f;
                if (skin && !keep)
                {
                    float lie = lay * pa[(int)Pm.LieWidth] * r0 * Mathf.Min(Thin(ref N[ia]), Thin(ref N[ib])) * (L[i].Web ? 0.6f : 1f);
                    ra = Mathf.Max(ra, lie); rb = Mathf.Max(rb, lie);
                    thin = Mathf.Max(thin, 0.92f * lie);
                }
                // the sheet itself is drawn: its edge is not a string yet
                if (L[i].Sheet && L[i].Hold > 50f) continue;
                if (L[i].Sheet)
                {
                    // the film between two fingers of a burst: a band while they are close, gone as they part
                    float open = Mathf.Clamp01((len - 0.016f) / 0.034f);
                    if (L[i].Hold <= 0f) open = Mathf.Max(open, 0.45f);
                    int bands = Mathf.Clamp(Mathf.CeilToInt(len / 0.007f), 1, 6);
                    s.radius = Mathf.Clamp(0.5f * (ra + rb) + 0.25f * len, 0.004f, 0.0105f) * 1.3f;
                    s.weight = 0.8f * (1f - open) * Mathf.Min(1f, 0.55f + 0.45f / bands);
                    s.white = Mathf.Min(wa, wb); s.hole = gone; s.layer = 0f; s.nrm = Vector3.zero; s.flat = 0f;
                    if (s.weight > 0.05f)
                        for (int k = 0; k < bands; k++)
                        {
                            s.pos = Vector3.Lerp(p1, p2, (k + 0.5f) / bands);
                            o.Add(own ? -1 : N[ia].Em, ref s);
                        }
                    if (open > 0.98f) continue;
                }
                Vector3 nrm = skin ? (Facing(ref N[ia]) + Facing(ref N[ib])).normalized : Vector3.zero;
                Vector3 dir = d / len;
                // thin threads: longer splats, fewer of them
                float rm = 0.5f * (thin + Mathf.Min(ra, rb));
                float st = skin ? 1f : Mathf.Clamp(0.0075f / Mathf.Max(0.0006f, rm), 1f, flying ? 3.5f : keep ? 2f : 3f);
                float close = 0.65f;
                if (skin)
                {
                    // seen at a steep angle a lying splat is narrow the way the surface leans; where the string runs that way they are laid closer
                    Vector3 away = (p1 - eye).normalized;
                    Vector3 lean = nrm - away * Vector3.Dot(nrm, away);
                    float face = Mathf.Abs(Vector3.Dot(nrm, away)), along = lean.sqrMagnitude > 1e-6f ? Vector3.Dot(lean.normalized, (dir - away * Vector3.Dot(dir, away)).normalized) : 0f;
                    close = 1.15f * Mathf.Lerp(1f, Mathf.Lerp(1f, Mathf.Max(0.28f, face), 0.6f * lay), along * along);
                }
                // as many as it takes: with too few a long thread is a row of dots
                int n = Mathf.Clamp(Mathf.CeilToInt(len / (close * rm * st)), 1, _tooMany ? 50 : 400);
                if (pxWorld > 0f)
                {
                    // far away a splat is less than a pixel: no more of them than pixels
                    float dist = Vector3.Dot(p1 - eye, look);
                    if (dist > 0.05f) n = Mathf.Min(n, Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(0.4f * rm, pxWorld * dist))));
                }
                // the curve through the four blobs, its parts worked out once
                Vector3 c0 = 2f * p1, c1 = p2 - p0, c2 = 2f * p0 - 5f * p1 + 4f * p2 - p3, c3 = 3f * p1 - p0 - 3f * p2 + p3;
                float whiteLow = Mathf.Min(wa, wb) * 0.8f, heavy = 0.9375f * (skin ? 1.15f / close : 1f);
                int src = own ? -1 : N[ia].Em;
                s.hole = gone;
                s.layer = 0f;
                if (skin) { s.nrm = nrm; s.flat = 0.6f * lay; }
                else if (st > 1.05f) { s.nrm = dir; s.flat = -st; }
                else { s.nrm = Vector3.zero; s.flat = 0f; }
                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) / n, t2 = t * t, t3 = t2 * t;
                    s.pos.x = 0.5f * (c0.x + c1.x * t + c2.x * t2 + c3.x * t3);
                    s.pos.y = 0.5f * (c0.y + c1.y * t + c2.y * t2 + c3.y * t3);
                    s.pos.z = 0.5f * (c0.z + c1.z * t + c2.z * t2 + c3.z * t3);
                    // thick near the blobs, thin between
                    float m = 4f * t * (1f - t);
                    float r = ra + (rb - ra) * t; r += (thin - r) * m;
                    if (keep)
                    {
                        // 0.14.0: necks and bellies flow into each other, and a long splat lies along the bend
                        r = 0.5f * (2f * ra + (rb - r_) * t + (2f * r_ - 5f * ra + 4f * rb - r3) * t2 + (3f * ra - r_ - 3f * rb + r3) * t3);
                        r = Mathf.Clamp(r, 0.85f * Mathf.Min(ra, rb), 1.15f * Mathf.Max(ra, rb));
                        if (!skin && st > 1.05f)
                        {
                            Vector3 way = c1 + c2 * (2f * t) + c3 * (3f * t2);
                            float tm = way.magnitude;
                            if (tm > 1e-7f) dir = way / tm;
                            s.nrm = dir;
                        }
                    }
                    s.radius = r * 1.55f;
                    float wh = wa + (wb - wa) * t;
                    s.white = flying ? 4f : keep ? 0.87f * wh : wh + (whiteLow - wh) * m;
                    s.weight = len / n / (s.radius * st) * heavy;
                    o.Add(src, ref s);
                }
            }
        }

        /// <summary>
        /// 0.14.0: the blob a strand of juice comes from before `at` on its way to `to`: where it forks, the one most
        /// nearly opposite, so that the arm leaves along the strand. `known`: the first one found.
        /// </summary>
        private int Onward(int at, int to, int known)
        {
            var N = Strands.N;
            if (N[at].Deg <= 2 || at >= Strands.AdjHead.Length) return known;
            Vector3 d = (N[to].P - N[at].P).normalized;
            float best = 2f;
            for (int e = Strands.AdjHead[at]; e >= 0; e = Strands.AdjNext[e])
            {
                if (!Strands.L[e >> 1].Alive) continue;
                int o = Strands.OtherEnd(e);
                if (o == to || o == at || N[o].St == Ns.Dead || !N[o].Keep) continue;
                float c = Vector3.Dot((N[o].P - N[at].P).normalized, d);
                if (c < best) { best = c; known = o; }
            }
            return known;
        }

        private System.Action<int, int> _blobs;

        /// <summary>The splats of some of the blobs (the same as Out would give, into a list of this thread's own).</summary>
        private void NodeSplats(int from, int to)
        {
            int at = System.Threading.Interlocked.Increment(ref _parts) - 1;
            var o = _part[at] ?? (_part[at] = new Part());
            o.N = 0;
            var N = Strands.N;
            var s = new Splat();
            for (int i = from; i < to; i++)
            {
                if (N[i].St == Ns.Dead || Hidden(N[i].Surf)) continue;
                // 0.11.0: a 0.10 recording's falling drops and splash droplets: rain is drawn live now
                if (N[i].Rain == 1 || N[i].Rain == 2) continue;
                bool own = N[i].OwnCol; Vector4 col = own ? N[i].Col : ColourOf(N[i].Em); int oe = own ? -1 : N[i].Em;
                if (N[i].Streak)
                {
                    // a streak: a flat film along where a drop ran, each one overlapping the next
                    float f = Mathf.Clamp01(N[i].Fade);
                    s.nrm = Facing(ref N[i]); s.flat = 0.9f; s.hole = 0f; s.layer = 0f;
                    s.pos = N[i].P + N[i].Off;
                    // just over the surface of the field: flat, a film rather than a tube
                    // streaks lie 1.6 widths apart: drawn 2 widths wide they overlap
                    s.radius = Mathf.Max(0.0007f, N[i].Width) * 2f * Mathf.Sqrt(f);
                    s.white = 0.4f * f;
                    s.weight = 0.38f * f;
                    Put(o, oe, col, ref s);
                    continue;
                }
                var p = Strands.ParamsOf(N[i].Em);
                float r0 = p[(int)Pm.Thickness];
                bool skin = N[i].Lay > 0.02f;
                float there = Opacity(ref N[i]);
                if (there <= 0.004f) continue;
                s.nrm = skin ? Facing(ref N[i]) : Vector3.zero;
                s.flat = skin ? 0.6f * N[i].Lay : 0f;
                s.hole = there - 1f; s.layer = 0f;
                Vector3 seat = Seat(ref N[i]);
                s.pos = seat;
                float r = Mathf.Max(0.0007f, Drawn(ref N[i]));
                s.white = White(ref N[i], r0);
                // a falling rain drop is a round drop: its trail is drawn on its own (RainTrails, 0.10.1)
                if (N[i].Deg == 0)
                {
                    s.radius = r * 1.6f; s.weight = 1.05f;
                    Put(o, oe, col, ref s);
                }
                else if (N[i].Deg != 2 || (r > 1.15f * r0 && !N[i].Keep))
                {
                    s.radius = r * 1.5f; s.weight = N[i].Deg == 1 ? 0.75f : 0.45f;
                    Put(o, oe, col, ref s);
                }
                if (N[i].Bub > 0.0006f)
                {
                    // a bubble: a round gap, off the middle, that moves with the blob
                    float a = N[i].Seed * 40f;
                    s.pos = seat + new Vector3(Mathf.Cos(a), Mathf.Sin(a * 1.7f), Mathf.Sin(a)) * (0.25f * r);
                    s.radius = N[i].Bub * 1.25f;
                    s.hole = N[i].BubT > 0.85f ? 1.5f : 0.55f + 0.6f * N[i].BubT;
                    s.white = 1f; s.weight = 1f;
                    Put(o, oe, col, ref s);
                    s.hole = 0f;
                }
            }
        }

        /// <summary>One splat of a blob: its colour, and off the screen it is left out (not goo with an item's material).</summary>
        private void Put(Part o, int em, Vector4 col, ref Splat s)
        {
            s.col = col;
            bool mat = em >= 0 && em < Emitters.Count && _mat[em] != null;
            if (!mat && _cull && !Seen(s.pos, s.radius + 0.01f)) return;
            o.Add(em, ref s);
        }

        /// <summary>What the threads made, into the batches (or an item's material).</summary>
        private void TakeParts()
        {
            for (int k = 0; k < _parts; k++)
            {
                var part = _part[k];
                if (!_anyMat) { Draw.Add(part.A, part.Em, part.N); continue; }
                for (int j = 0; j < part.N; j++)
                {
                    int em = part.Em[j];
                    if (em >= 0 && em < Emitters.Count && _mat[em] != null) _meshes[em].Splats.Add(part.A[j]); else Draw.Add(ref part.A[j], em);
                }
            }
            _parts = 0;
        }

        private bool _tailShown;

        /// <summary>
        /// The splats of the goo as it is now; in the seam of a recording that blends it, of two states: the pass's own
        /// frame and the continuation of its last one, each with its share of the field.
        /// </summary>
        private void MakeSplats()
        {
            float w, wp; byte[] pass, tail;
            if (!Rec.Playing(this) || !Rec.Blending(TimelineClock.PlaybackTime, out w, out wp, out pass, out tail))
            {
                BuildSplats();
                Fills(1f, false, true);
                Trails.Build(this, Draw);
                BubbleDraw.Build(this, _cam);
                return;
            }
            // the state may still be the tail's from an earlier pass of this frame
            if (_tailShown) Rec.Put(this, pass);
            BuildSplats();
            int n0 = Draw.Count;
            var m0 = MeshCounts();
            Weigh(0, n0, m0, null, w, wp);
            Fills(w, false, false);
            Rec.Put(this, tail);
            _tailShown = true;
            BuildSplats(true);
            Weigh(n0, Draw.Count, MeshCounts(), m0, 1f - w, 1f - wp);
            Blends++;
            Fills(1f - w, true, true);
            Trails.Build(this, Draw);
            BubbleDraw.Build(this, _cam);
        }

        /// <summary>0.23.0: the goo in each source's flat shape, where the source is now.</summary>
        private void Fills(float weight, bool more, bool last)
        {
            if (last) AnyFill = false;
            foreach (var e in Emitters)
            {
                var f = e.Fill;
                if (f.Skin && !more && Rec.Playing(this) && !f.InFrame) f.Alone(_cam);
                if (!f.Shown && f.Drawn == null) continue;
                if (f.Drawn == null) f.Drawn = new FillDraw();
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                f.Drawn.Take(f, weight, more);
                if (!last) continue;
                if (e.Src.Ok) f.Face(_cam);
                f.Drawn.Finish(f, Draw.FillShader);
                f.DrawTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; f.Built++;
                AnyFill |= f.Drawn.Any;
            }
            if (last) Draw.Fills = AnyFill ? Emitters : null;
        }

        /// <summary>There is goo in a flat shape to be drawn.</summary>
        public bool AnyFill;

        /// <summary>Frames drawn blended from two states, for the tests.</summary>
        public int Blends;

        private int[] MeshCounts()
        {
            var c = new int[_meshes.Count];
            for (int i = 0; i < c.Length; i++) c[i] = _meshes[i].Splats.Count;
            return c;
        }

        private static void Weigh(ref Splat s, float w, float wp)
        {
            float k = s.layer > 0.9f ? wp : w;
            s.weight *= k;
            if (s.hole > 0f) s.hole *= k;
            if (k < 0.002f) s.radius = 0f;       // nothing of it: it hides nothing either
        }

        /// <summary>A source keeps the size of its pile.</summary>
        public bool KeepsPile;

        private void Weigh(int from, int to, int[] meshTo, int[] meshFrom, float w, float wp)
        {
            var a = Draw.Splats;
            for (int i = from; i < to; i++) Weigh(ref a[i], w, wp);
            for (int m = 0; m < _meshes.Count && m < meshTo.Length; m++)
            {
                var l = _meshes[m].Splats;
                for (int i = meshFrom != null && m < meshFrom.Length ? meshFrom[m] : 0; i < meshTo[m]; i++) { var s = l[i]; Weigh(ref s, w, wp); l[i] = s; }
            }
        }

        public void BuildSplats(bool append = false)
        {
            if (!append) Draw.Clear();
            var N = Strands.N;
            var L = Strands.L;
            int nc = Strands.NCount, lc = Strands.LCount;
            if (_l0.Length < N.Length) { _l0 = new int[N.Length]; _l1 = new int[N.Length]; }
            for (int i = 0; i < nc; i++) { _l0[i] = -1; _l1[i] = -1; }
            for (int i = 0; i < lc; i++)
            {
                if (!L[i].Alive) continue;
                int a = L[i].A, b = L[i].B;
                if (_l0[a] < 0) _l0[a] = b; else if (_l1[a] < 0) _l1[a] = b;
                if (_l0[b] < 0) _l0[b] = a; else if (_l1[b] < 0) _l1[b] = a;
            }

            // the world size of a pixel at distance 1; pictures are rendered up to twice the size of the screen
            Vector3 eye = Vector3.zero, look = Vector3.forward;
            float pxWorld = 0f;
            if (_cam != null)
            {
                eye = _cam.transform.position; look = _cam.transform.forward;
                if (!Capturing && Time.frameCount - _screensSeen > 5) pxWorld = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(200f, Screen.height);
            }
            var s = new Splat();
            // the strings: worked out by several threads, each into a list of its own
            _eye = eye; _look = look; _px = pxWorld;
            // more blobs allowed, more splats before long threads are drawn coarser; as before up to two full sources
            float many = Mathf.Max(1f, TotalCap() / 2400f);
            _tooMany = SplatCount > (_tooMany ? 15000f : 25000f) * many;
            _cull = _cam != null && ScreenOnly && Time.frameCount - _othersSeen > 5;
            if (_cull)
            {
#if KKS
                GeometryUtility.CalculateFrustumPlanes(_cam, _planes);
                var pl = _planes;
#else
                var pl = GeometryUtility.CalculateFrustumPlanes(_cam);
#endif
                // a margin, so that what comes into view is there already
                for (int k = 0; k < 6; k++) { Vector3 vn = pl[k].normal; _view[k] = new Vector4(vn.x, vn.y, vn.z, pl[k].distance + 0.05f); }
            }
            Quivers();
            _parts = 0;
            ParallelFor.Run(lc, _strings ?? (_strings = LinkSplats), 48);
            TakeParts();
            _hasOwn = false;
            DrawFilms(eye, look, pxWorld);
            s = new Splat();
            // the bit between a source and the last blob that left it
            for (int k = 0; k < Emitters.Count; k++)
            {
                int end = Emitters[k].RopeEnd;
                if (end < 0 || !Emitters[k].Src.Ok) continue;
                Vector3 p1 = Emitters[k].Src.Pos, d = N[end].P + N[end].Off - p1;
                float len = d.magnitude;
                if (len < 1e-4f || len > 0.15f) continue;
                float rr = Mathf.Max(0.0006f, N[end].R);
                int n = Mathf.Clamp(Mathf.CeilToInt(len / (0.65f * rr)), 1, 24);
                s.radius = 1.55f * rr; s.weight = len / n / s.radius * 0.9375f;
                s.white = White(ref N[end], Emitters[k][Pm.Thickness]);
                s.hole = 0f; s.layer = 0f; s.nrm = Vector3.zero; s.flat = 0f;
                for (int j = 0; j < n; j++)
                {
                    s.pos = p1 + d * ((j + 0.5f) / n);
                    Out(k, ref s);
                }
            }
            // the blobs themselves: loose drops, heads and ends, worked out by several threads
            _parts = 0;
            ParallelFor.Run(nc, _blobs ?? (_blobs = NodeSplats), 128);
            TakeParts();
            // heaps
            for (int i = 0; i < Pools.Count; i++)
            {
                if (!Pools.A[i].Alive) continue;
                ref Piece a = ref Pools.A[i];
                if (Hidden(a.Surf)) continue;
                _hasOwn = a.OwnCol; _own = a.Col;
                var p = Strands.ParamsOf(a.Em);
                float sink = Mathf.Max(0.1f, p[(int)Pm.SinkTime]);
                float u = Mathf.Clamp01(a.Age / sink);
                Vector3 up = PoolSolver.Up(ref a), seen = a.P + up * a.Put + a.Off;
                s.nrm = up;
                s.flat = Mathf.Lerp(0.15f, 0.5f, u);
                s.hole = 0f; s.layer = 1f;
                s.pos = seen;
                s.radius = a.Rd * Mathf.Lerp(0.95f, 1.12f, u) * a.Fade;
                s.white = Mathf.Clamp01(0.55f + a.Height / 0.012f);
                s.weight = Mathf.Lerp(0.85f, 0.62f, u);
                Out(a.Em, ref s);
                if (u < 1f && a.Age > 0.02f)
                {
                    // a fresh piece still shows as a fold on top
                    s.layer = 0f; s.flat = 0.3f;
                    s.radius = a.Rd * 0.8f * a.Fade;
                    s.weight = 0.75f * (1f - u);
                    s.white = 1f;
                    if (s.weight > 0.3f) Out(a.Em, ref s);
                    s.layer = 1f;
                }
                if (a.Mate >= 0 && a.Mate < Pools.Count && Pools.A[a.Mate].Alive && Pools.A[a.Mate].Order == a.MateOrder && a.Age < 4f * sink)
                {
                    // joined to the piece next to it in the string it came from
                    ref Piece b = ref Pools.A[a.Mate];
                    Vector3 pa1 = seen, pb1 = PoolSolver.Drawn(ref b);
                    float gap = (pb1 - pa1).magnitude;
                    if (gap < 0.05f)
                    {
                        int k2 = Mathf.Clamp(Mathf.CeilToInt(gap / (0.5f * a.R)), 1, 6);
                        float keep = 1f - Mathf.Clamp01((a.Age - 2f * sink) / (2f * sink));
                        for (int k = 0; k < k2; k++)
                        {
                            s.pos = Vector3.Lerp(pa1, pb1, (k + 0.5f) / k2);
                            s.radius = 0.8f * Mathf.Min(a.Rd, b.Rd) * a.Fade;
                            s.weight = 0.6f * keep;
                            Out(a.Em, ref s);
                        }
                    }
                }
                float bm = Mathf.Abs(a.BubMax);
                if (bm > 0f)
                {
                    Vector3 at = seen + up * (0.55f * a.Rd * 0.5f) + a.BubAt - up * Vector3.Dot(a.BubAt, up);
                    if (a.BubMax > 0f)
                    {
                        float g = Mathf.SmoothStep(0f, 1f, a.BubT * 1.4f);
                        s.pos = at + up * (0.5f * bm * g);
                        s.flat = 0f; s.nrm = Vector3.zero;
                        s.radius = bm * g * 1.5f; s.weight = 0.8f; s.white = 0.8f;
                        Out(a.Em, ref s);
                        s.radius = bm * g * 0.95f; s.hole = 0.42f + 0.25f * a.BubT;
                        Out(a.Em, ref s);
                        s.hole = 0f;
                    }
                    else if (a.Pop > 0f)
                    {
                        s.pos = at; s.nrm = up; s.flat = 0.5f;
                        s.radius = bm * (1.0f + 0.4f * (1f - a.Pop)); s.hole = 1.5f * a.Pop;
                        Out(a.Em, ref s);
                        s.hole = 0f;
                    }
                }
            }
        }

        private const int FilmSplats = 7000;         // of all films together

        /// <summary>The sheet of a burst: a net of splats over each cell, with the hole left out and its rim fatter.</summary>
        private void DrawFilms(Vector3 eye, Vector3 look, float pxWorld)
        {
            var fs = Strands.Films;
            if (fs.Alive == 0) return;
            var N = Strands.N;
            int each = Mathf.Clamp(FilmSplats / fs.Alive, 4, 100);
            var s = new Splat { hole = 0f, layer = 0.3f };
            for (int i = 0; i < fs.Count; i++)
            {
                if (!fs.F[i].Alive || !fs.Whole(i)) continue;
                ref Film f = ref fs.F[i];
                Vector3 a0 = N[f.A0].P + N[f.A0].Off, a1 = N[f.A1].P + N[f.A1].Off, b0 = N[f.B0].P + N[f.B0].Off, b1 = N[f.B1].P + N[f.B1].Off;
                float w0 = (b0 - a0).magnitude, w1 = (b1 - a1).magnitude, l = 0.5f * ((a1 - a0).magnitude + (b1 - b0).magnitude);
                float area = Mathf.Max(1e-8f, 0.5f * (w0 + w1) * l);
                float fade = Mathf.Min(Thin(ref N[f.A0]), Thin(ref N[f.B0])), there = Mathf.Min(Opacity(ref N[f.A0]), Opacity(ref N[f.B0]));
                if (fade <= 0.02f || there <= 0.004f || area > 0.5f) continue;
                s.hole = there - 1f;
                float gap = Mathf.Max(0.004f, Mathf.Sqrt(area / each));
                if (pxWorld > 0f) { float dist = Vector3.Dot(a0 - eye, look); if (dist > 0.05f) gap = Mathf.Max(gap, 2f * pxWorld * dist); }
                int nl = Mathf.Clamp(Mathf.RoundToInt(l / gap), 1, 12);
                // thick goo is white, a stretched sheet lets light through
                float thick = f.Vol / Mathf.Max(0.05f, 1f - f.Hole) / area;
                s.white = Mathf.Clamp01(0.35f + thick / 0.0012f) * fade;
                Vector3 nrm = Vector3.Cross(a1 - a0, b0 - a0);
                float nm = nrm.magnitude;
                s.nrm = nm > 1e-10f ? nrm / nm : Vector3.zero;
                s.flat = nm > 1e-10f ? 0.35f : 0f;
                float hole = f.Hole > 0f ? 0.12f + 0.9f * f.Hole : 0f;
                for (int y = 0; y < nl; y++)
                {
                    float v = (y + 0.5f) / nl, w = Mathf.Lerp(w0, w1, v);
                    int nw = Mathf.Clamp(Mathf.RoundToInt(w / gap), 1, 14);
                    Vector3 a = Vector3.Lerp(a0, a1, v), b = Vector3.Lerp(b0, b1, v);
                    float cell = Mathf.Max(0.002f, Mathf.Max(w / nw, l / nl));
                    // too few splats to close it: it would show as rows of dots
                    if (cell > 0.0125f) continue;
                    for (int x = 0; x < nw; x++)
                    {
                        float u = (x + 0.5f) / nw, rim = 0f;
                        if (f.Front)
                        {
                            // between two strings the edge of the sheet hangs back in a bow
                            float edge = 1f - 0.85f * 4f * u * (1f - u);
                            if (v > edge) continue;
                            rim = Mathf.Clamp01(1f - (edge - v) / 0.3f);
                        }
                        if (hole > 0f)
                        {
                            float du = (u - f.Cu) * 2f, dv = (v - f.Cv) * 2f, d = Mathf.Sqrt(du * du + dv * dv) * 0.75f;
                            if (d < hole) continue;
                            rim = Mathf.Max(rim, Mathf.Clamp01(1f - (d - hole) / 0.35f) * Mathf.Min(1f, f.Hole * 4f));
                        }
                        s.pos = Vector3.Lerp(a, b, u);
                        s.radius = Mathf.Min(0.014f, 1.35f * cell) * (1f - 0.35f * rim);
                        s.weight = (0.34f + 0.3f * rim) * fade;
                        Out(f.Em, ref s);
                    }
                }
            }
        }

        /// <summary>On a character that is hidden: its goo is hidden with it.</summary>
        internal bool Hidden(int surf) => surf >= 0 && surf < Strands.Skin.Meshes.Count && Strands.Skin.Meshes[surf].OwnerHidden;

        /// <summary>The normal a blob is drawn with.</summary>
        private static Vector3 Facing(ref Node n) => n.Nd.sqrMagnitude > 0.1f ? n.Nd : n.N;

        /// <summary>The radius a blob is drawn with.</summary>
        internal static float Drawn(ref Node n) => n.Rd > 0f ? n.Rd : n.R;

        private bool Shines(int em) => em >= 0 && em < Emitters.Count && Emitters[em].Look.Shine > 0f && _mat[em] == null;

        private static float White(ref Node n, float r0)
        {
            float w = (Drawn(ref n) / Mathf.Max(0.0005f, r0) - 0.25f) / 0.85f;
            // fresh goo is white all along, it turns milky as it thins
            w = Mathf.Max(w, 0.75f - 0.5f * n.Age);
            return Mathf.Clamp01(w) * Thin(ref n);
        }

        // ---- juice (0.13.0): goo that vanishes by turning see-through, and the waver of drawn strands

        /// <summary>How much of a blob's width is left while it vanishes: all of it, when it turns see-through instead.</summary>
        private static float Thin(ref Node n) => n.Dissolves ? 1f : n.Fade;

        /// <summary>How solid it is drawn, 0..1. Splats carry it as hole = this - 1 (0 = all there; above 0 is a bubble).</summary>
        internal static float Opacity(ref Node n)
        {
            if (!n.Dissolves) return 1f;
            float f = Mathf.Clamp01(n.Fade);
            return f * f * (3f - 2f * f);
        }

        // each source's waver this frame: how far, m, and the two phases; worked out before the threads start
        private float[] _quiver = new float[8], _q1 = new float[8], _q2 = new float[8];

        private void Quivers()
        {
            if (_quiver.Length < Emitters.Count) { int n = Emitters.Count + 8; _quiver = new float[n]; _q1 = new float[n]; _q2 = new float[n]; }
            bool tl = TimelineClock.IsPlaying;
            float loop = TimelineClock.Duration, at = TimelineClock.PlaybackTime;
            for (int i = 0; i < Emitters.Count; i++)
            {
                var e = Emitters[i];
                _quiver[i] = 0.001f * e[Pm.Quiver];
                if (_quiver[i] <= 0f) continue;
                float f = Mathf.Max(0.01f, e[Pm.QuiverRate]), g = 1.63f * f, t = tl || Rec.Playing(this) ? at : e.Clock;
                // a whole number of wavers in a loop: no jump at its end
                if (loop > 0.5f) { f = Mathf.Max(1f, Mathf.Round(f * loop)) / loop; g = Mathf.Max(1f, Mathf.Round(g * loop)) / loop; }
                _q1[i] = Mathf.Repeat(f * t, 1f) * 6.2831853f;
                _q2[i] = Mathf.Repeat(g * t, 1f) * 6.2831853f;
            }
        }

        /// <summary>Where a blob is drawn; nothing but the picture knows of the waver.</summary>
        internal Vector3 Seat(ref Node n)
        {
            Vector3 p = n.P + n.Off;
            if (!n.Keep || n.St == Ns.Held || n.Em < 0 || n.Em >= _quiver.Length || _quiver[n.Em] <= 0f) return p;
            float a = n.Seed * 6.2831853f, far = _quiver[n.Em];
            Vector3 up = n.St == Ns.Stuck ? Facing(ref n) : Vector3.up;
            Vector3 x = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized, y = Vector3.Cross(up, x);
            return p + x * (far * Mathf.Sin(_q1[n.Em] + a)) + y * (far * Mathf.Sin(_q2[n.Em] + 2f * a + 1.1f));
        }
    }
}
