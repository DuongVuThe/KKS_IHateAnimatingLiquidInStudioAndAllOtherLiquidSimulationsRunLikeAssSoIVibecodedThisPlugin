// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>What the mouse does this frame, as far as the brush minds.</summary>
    internal struct PaintInput
    {
        public Vector3 At;
        public bool Down, Held;                     // the left button
        public bool Right, RightDown, Middle, Ctrl;
        public bool OverUi;                         // over Studio's own panels and handles
        public float Wheel;                         // notches
        public float Moved;                         // how far the mouse itself went (also while the pointer is held)

        public static PaintInput Now()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return new PaintInput
            {
                At = Input.mousePosition,
                Down = Input.GetMouseButtonDown(0), Held = Input.GetMouseButton(0),
                Right = Input.GetMouseButton(1), RightDown = Input.GetMouseButtonDown(1), Middle = Input.GetMouseButton(2),
                Ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl),
                OverUi = es != null && es.IsPointerOverGameObject(),
                Wheel = Input.mouseScrollDelta.y,
                Moved = Mathf.Abs(Input.GetAxis("Mouse X")) + Mathf.Abs(Input.GetAxis("Mouse Y"))
            };
        }
    }

    /// <summary>Puts goo on items by hand: click or drag on them.</summary>
    internal class PaintTool
    {
        public bool On;
        public int Kind;                 // 0 splat web, 1 drip line, 2 strand, 3 smear, 4 erase, 5 two points, 6 juice strand, 7 juice around, 8 puddle, 9 rub a painted puddle out
        public bool HasFirst;            // Two points: the first is clicked, waiting for the second
        public GooHit First;
        public GooPair Made;             // the pair the last second click made: the window selects it
        // what the next two-point string starts with: as last set (kept in the config)
        public bool PairStill;
        public float PairBend = 0.1f, PairSwing;
        public bool EraseOwn;            // Erase: only the selected source's goo
        public bool Another;             // Puddle: the next stroke starts a new puddle, also while one is selected
        public Emitter NewPuddle;        // the puddle a stroke just made: the window selects it
        public string Refused;           // why no puddle can be painted there: the window says it
        public float Radius;             // of the brush now, m: for its ring
        public int Erased;               // blobs and pool pieces the eraser took, for the tests
        public float Size = 1f;
        public bool HasHit;
        public Vector3 At, Normal;

        public float Crook = 0.5f;       // juice: how bent its strands are
        public int Around = 9;           // Juice around: strands
        public float Reach = 0.045f;     // Juice around: how long they are, m
        public float Uneven = 0.7f;      // juice: how much its strands swell and thin
        public const float JuiceR = 0.003f;        // radius of a juice strand at Size 1, m (0.0016 before 0.14.0)

        private int _last = -1;
        private Vector3 _lastAt;

        /// <summary>A stroke is being drawn: until the button is let go the camera waits.</summary>
        public bool Drawing { get; private set; }
        /// <summary>The camera takes no mouse this frame: a stroke is drawn, or the wheel changed the brush.</summary>
        public bool TakesMouse => Drawing || _wheel;
        /// <summary>For the tests: what the mouse does, instead of the real one.</summary>
        public System.Func<PaintInput> Feed;

        private bool _theirs;            // the left button went down on nothing, or with Ctrl: this press is the camera's
        private bool _wheel;
        private int _kind;               // what the open stroke is drawn with, and for which source
        private Emitter _of;
        private bool _right;             // Two points: the right button is down, and has not been dragged
        private Vector3 _rightAt;
        private float _rightFar;

        private static readonly string[] Names = { "splat", "drip line", "strand", "smear", "erasing", "two-point string", "juice strand", "juice around", "puddle stroke", "rubbing out" };

        /// <summary>
        /// Every Update. 0.19.0: only a left press that starts on a surface is the brush's, until it is let go; every
        /// other drag, and one with Ctrl held, is the camera's.
        /// </summary>
        public void Update(GooSystem sys, Emitter e, bool overWindow)
        {
            HasHit = false;
            _wheel = false;
            var io = Feed != null ? Feed() : PaintInput.Now();
            // rubbing a painted puddle out is for that puddle only
            if (Kind == 9 && (e == null || !e.IsPainted)) Kind = 8;
            bool water = Kind == 8 || Kind == 9;
            bool can = On && (e != null || Kind == 8) && !sys.Rec.Playing(sys);
            if (Kind != 5 || !On || e == null) HasFirst = false;
            if (Drawing && (!can || io.Down || !io.Held || Kind != _kind || e != _of)) Finish(sys);
            if (!Drawing) { JuiceEnd(sys); _last = -1; }
            if (!io.Held && !io.Down) _theirs = false;
            if (!can) { _right = false; return; }
            ShortRight(io);
            var cam = GooSystem.SceneCamera();
            if (cam == null) return;
            // the eraser of all goo finds every surface, not only those this source lands on
            _em = (Kind == 4 && !EraseOwn) || water ? -1 : e.Index;
            Radius = water ? PuddleR * Size : Kind == 7 ? Reach * Size : Kind == 6 ? JuiceR * 1.6f * Size : Kind == 5 ? Mathf.Max(0.002f, 1.3f * 0.5f * e[Pm.Thickness]) : Kind == 4 ? 0.02f * Size : Kind == 3 ? 0.003f * Size : Kind == 0 ? e[Pm.WebReach] * Size * 1.1f : Mathf.Max(0.002f, e[Pm.Thickness] * Size);
            // while the camera turns, or Ctrl says it is about to, nothing is looked for and no ring is drawn
            bool cameras = !Drawing && (_theirs || io.Right || io.Middle || io.Ctrl);
            GooHit hit = new GooHit();
            HasHit = !overWindow && !cameras && (Drawing || !io.OverUi) && (water ? WaterRay(sys, e, cam.ScreenPointToRay(io.At), out At, out Normal) : Ray(sys, cam.ScreenPointToRay(io.At), out hit, out At, out Normal));
            hit = _hit;
            if (HasHit && io.Wheel != 0f && Kind != 5)
            {
                // a tenth more or less each notch; a size typed past the slider's ends is only brought back towards them
                _wheel = true;
                float to = Size * Mathf.Pow(1.1f, io.Wheel);
                Size = io.Wheel > 0f ? Mathf.Max(Size, Mathf.Min(to, 4f)) : Mathf.Min(Size, Mathf.Max(to, 0.2f));
            }
            if (io.Down)
            {
                if (HasHit && water) StartWater(sys, e);
                else if (HasHit) { Drawing = true; _kind = Kind; _of = e; if (Kind != 5) sys.Strokes.Begin(sys.Strands, Names[Kind]); }
                else _theirs = true;
            }
            if (!Drawing || !HasHit) return;
            if (water) { Water(sys); return; }
            sys.Strokes.Mark(sys.Strands, true);
            try
            {
                if (Kind == 5) { if (io.Down) TwoPoints(sys, e, hit); }
                else if (Kind == 0) { if (io.Down) Splat(sys, e, hit); }
                else if (Kind == 1) Line(sys, e, hit, true);
                else if (Kind == 2) Line(sys, e, hit, false);
                else if (Kind == 3) Smear(sys, e, hit);
                else if (Kind == 6) Juice(sys, e, hit);
                else if (Kind == 7) { if (io.Down) JuiceAround(sys, e, hit); }
                else { Erase(sys, EraseOwn ? e.Index : -1, hit.Point, Radius); EraseWater(sys, EraseOwn ? e : null, hit.Point, io.Down); }
            }
            finally { sys.Strokes.Mark(sys.Strands, false); }
        }

        /// <summary>The button was let go (or the brush put away): the stroke is whole, and can be undone.</summary>
        private void Finish(GooSystem sys)
        {
            WaterEnd(sys);
            Drawing = false;
            foreach (var p in sys.Emitters) p.Shape.Drawing = false;
            sys.Strokes.Mark(sys.Strands, true);
            try { JuiceEnd(sys); }
            finally { sys.Strokes.End(sys.Strands); }
            _last = -1;
        }

        /// <summary>Takes the last stroke back; what it was, or null.</summary>
        public string Undo(GooSystem sys)
        {
            if (Drawing) { Finish(sys); _theirs = true; }
            _stroke.Clear();
            _last = -1;
            return sys.Strokes.Undo(sys);
        }

        // ------------------------------------------------------------------ puddles (0.20.0)

        public const float PuddleR = 0.05f;        // radius of the puddle brush at Size 1, m
        private const float Above = 0.003f;        // m over what it lies on, or the two flicker
        private const float Steep = 0.7071f;       // no water on what is steeper than 45 degrees
        private Vector3 _waterAt;
        private int _waterQueue;                   // how late that is drawn
        private int _waterOn = -1;                 // the item or character under the pointer

        /// <summary>
        /// Where the puddle brush is: on the water's own level while it goes on with a painted puddle; else on what is
        /// under the pointer, any source's surfaces and always the floor.
        /// </summary>
        private bool WaterRay(GooSystem sys, Emitter e, Ray ray, out Vector3 at, out Vector3 normal)
        {
            at = normal = Vector3.zero;
            var of = Drawing ? _of : e != null && e.IsPainted && !Another ? e : null;
            if (of != null && of.IsPainted && of.Src.Ok)
            {
                normal = -of.Src.Dir;
                return Level(ray, of.Src.Pos, normal, out at);
            }
            GooHit hit;
            bool any = Ray(sys, ray, out hit, out at, out normal);
            _waterOn = any && hit.Surf >= 0 ? sys.Strands.Skin.Meshes[hit.Surf].OwnerKey : -1;
            _waterQueue = 0;
            if (any && hit.Surf >= 0)
            {
                var r = sys.Strands.Skin.Meshes[hit.Surf].Rend;
                if (r != null) foreach (var m in r.sharedMaterials) if (m != null) _waterQueue = Mathf.Max(_waterQueue, m.renderQueue);
            }
            float d = any ? (at - ray.origin).sqrMagnitude : 1e9f;
            Vector3 f;
            if (Level(ray, new Vector3(0f, sys.FloorY, 0f), Vector3.up, out f) && (f - ray.origin).sqrMagnitude < d) { any = true; at = f; normal = Vector3.up; _waterOn = -1; _waterQueue = 0; }
            if (Vector3.Dot(normal, ray.direction) > 0f) normal = -normal;
            return any;
        }

        private static bool Level(Ray ray, Vector3 p, Vector3 n, out Vector3 at)
        {
            at = Vector3.zero;
            float nd = Vector3.Dot(ray.direction, n);
            if (Mathf.Abs(nd) < 1e-3f) return false;
            float d = Vector3.Dot(p - ray.origin, n) / nd;
            // towards the horizon a finger's width of the mouse is metres
            if (d < 0.01f || d > 40f) return false;
            at = ray.origin + ray.direction * d;
            return true;
        }

        private static void InFrame(Emitter e, Vector3 at, out float x, out float z)
        {
            Vector3 r, f;
            e.Src.Frame(out r, out f);
            Vector3 d = at - e.Src.Pos;
            x = Vector3.Dot(d, r); z = Vector3.Dot(d, f);
        }

        private void StartWater(GooSystem sys, Emitter e)
        {
            Refused = null;
            bool own = e != null && e.IsPainted && !Another;
            // its source is on nothing that is there: painted on it would be nowhere
            if (own && !e.Src.Ok) { Refused = e.Name + " is not on anything: set its source (Source page), or paint another puddle."; _theirs = true; return; }
            if (!own && Normal.y < Steep) { Refused = "Too steep for a puddle: paint on something flat."; _theirs = true; return; }
            sys.Strokes.Begin(sys.Strands, Names[Kind]);
            if (!own)
            {
                var from = e;
                var made = MakePuddle(sys, from, At + Normal * Above, Normal);
                // the item it lies on is no body in it
                if (made != null && Place.Lookup(_waterOn) is Studio.OCIItem) sys.RemoveSurface(_waterOn, made);
                // an item drawn late (Studio's basic shapes) would hide water drawn before it
                if (made != null && _waterQueue >= 3000) made.P[(int)Pm.PudQueue] = Mathf.Min(5000, _waterQueue + 1);
                if (made == null) { sys.Strokes.End(sys.Strands); Refused = "No room for another source (100 at most)."; _theirs = true; return; }
                sys.Strokes.Puddle(made, from);
                NewPuddle = e = made;
                Another = false;
            }
            Drawing = true; _kind = Kind; _of = e;
            e.Shape.Drawing = true;
            _waterAt = At;
            _first = true;
        }

        private bool _first;

        /// <summary>A puddle source on a folder of its own, there and lying as the surface does.</summary>
        private static Emitter MakePuddle(GooSystem sys, Emitter from, Vector3 at, Vector3 normal)
        {
            var e = sys.AddEmitter();
            if (e == null) return null;
            sys.TakeSetup(e, from);
            sys.SetKind(e, 2);
            e.P[(int)Pm.PudPaint] = 1f;
            // a stroke is narrower than an oval: an edge that fades over less
            e.P[(int)Pm.PudEdge] = 0.01f;
            int no = 1;
            while (sys.Emitters.Exists(x => x.Name == "Puddle " + no)) no++;
            e.Name = "Puddle " + no;
            var folder = Studio.AddObjectFolder.Add();
            folder.name = e.Name;
            folder.guideObject.changeAmount.pos = at;
            // what is as good as level is level
            folder.guideObject.changeAmount.rot = normal.y > 0.9998f ? Vector3.zero : Quaternion.FromToRotation(Vector3.up, normal).eulerAngles;
            e.Src.Set(folder);
            e.Src.Evaluate(0f);
            return e;
        }

        /// <summary>Dragging: water (or none) along the way.</summary>
        private void Water(GooSystem sys)
        {
            if (_of == null || !_of.Src.Ok) return;
            float x, z;
            InFrame(_of, At, out x, out z);
            if (Mathf.Abs(x) > PuddleShape.FarMost || Mathf.Abs(z) > PuddleShape.FarMost) return;
            _tip = At;
            _tipR = Radius;
            if (!_first && (At - _waterAt).sqrMagnitude < 0.04f * Radius * Radius) return;
            Dab(sys, x, z);
        }

        // where the pointer was last on the water's level, and the brush there
        private Vector3 _tip;
        private float _tipR;

        /// <summary>The button was let go: the stroke ends where the pointer was.</summary>
        private void WaterEnd(GooSystem sys)
        {
            if ((_kind != 8 && _kind != 9) || _first || _of == null || !_of.Src.Ok || (_tip - _waterAt).sqrMagnitude < 1e-8f) return;
            float x, z;
            InFrame(_of, _tip, out x, out z);
            At = _tip; Radius = _tipR;
            Dab(sys, x, z);
        }

        private void Dab(GooSystem sys, float x, float z)
        {
            _of.Shape.Add(x, z, Radius, _kind == 9 ? 1 : 0, !_first, sys.Strokes.NowId);
            sys.Strokes.Water();
            _waterAt = At;
            _first = false;
        }

        /// <summary>The eraser of goo: painted puddles it goes over are cut too.</summary>
        private void EraseWater(GooSystem sys, Emitter only, Vector3 at, bool down)
        {
            foreach (var p in sys.Puddles.List)
            {
                if (!p.Painted || !p.E.IsPainted || (only != null && p.E != only) || !p.Place()) continue;
                float x, y, z;
                p.Local(at, out x, out z, out y);
                if (Mathf.Abs(y) > Mathf.Max(0.01f, 0.5f * Radius) || !p.Near(x, z, Radius)) continue;
                InFrame(p.E, at, out x, out z);
                var s = p.E.Shape;
                int last = s.Dabs.Count - 1;
                bool on = !down && last >= 0 && s.Dabs[last].Stroke == sys.Strokes.NowId && s.Dabs[last].What == 1;
                if (on)
                {
                    float dx = s.Dabs[last].X - x, dz = s.Dabs[last].Z - z, d = dx * dx + dz * dz;
                    if (d < 0.01f * Radius * Radius) continue;
                    // it was off the water in between
                    if (d > 0.09f) on = false;
                }
                s.Drawing = true;
                s.Add(x, z, Radius, 1, on, sys.Strokes.NowId);
                sys.Strokes.Water();
                Erased++;
            }
        }

        /// <summary>All of a painted puddle's water away; can be undone like a stroke.</summary>
        public void ClearShape(GooSystem sys, Emitter e)
        {
            if (Drawing) Finish(sys);
            if (e == null || !e.Shape.HasWater) return;
            sys.Strokes.Begin(sys.Strands, "clearing of the shape");
            e.Shape.Add(0f, 0f, 0f, 2, false, sys.Strokes.NowId);
            sys.Strokes.Water();
            sys.Strokes.End(sys.Strands);
        }

        /// <summary>Two points: a short right click lets go of the first point; a right drag moves the camera and keeps it.</summary>
        private void ShortRight(PaintInput io)
        {
            if (Kind != 5) { _right = false; return; }
            if (io.RightDown) { _right = true; _rightAt = io.At; _rightFar = 0f; }
            if (!_right) return;
            // the pointer may be held where it is while the camera moves: the mouse's own way counts too
            _rightFar = Mathf.Max(_rightFar + 10f * io.Moved, (io.At - _rightAt).magnitude);
            if (io.Right) return;
            _right = false;
            if (_rightFar < 6f) HasFirst = false;
        }

        // ------------------------------------------------------------------ juice (0.13.0)

        private readonly System.Collections.Generic.List<int> _stroke = new System.Collections.Generic.List<int>();
        private Vector3 _juiceAt;        // the pen: where the stroke is, without its bends; it trails the pointer
        private Vector3 _juiceTo;        // where the pointer was last on the surface
        private float _beat, _long;      // how long the stroke is so far, m
        private int _since;              // blobs since the last fork or loop
        private JuiceSway _sway;
        private JuiceWidth _width;

        /// <summary>A blob of juice on the surface: it stays there as it is, follows the skin, and no goo touches it. -1 = none.</summary>
        public static int PutJuice(GooSystem sys, Emitter e, GooHit h, float width, float seed)
        {
            int i = Put(sys, e, h, 4.18879f * width * width * width);
            if (i < 0) return -1;
            ref Node n = ref sys.Strands.N[i];
            n.Keep = true; n.Width = n.R = n.Rd = width; n.Webbed = true; n.Lay = 1f; n.Off = Vector3.zero;
            n.Seed = Mathf.Repeat(seed, 1f);
            return i;
        }

        private static void Wide(StrandSolver S, int i, float width)
        {
            if (i < 0 || i >= S.NCount || S.N[i].St == Ns.Dead || !S.N[i].Keep) return;
            S.N[i].Width = S.N[i].R = S.N[i].Rd = width;
        }

        private static void Near(StrandSolver S, Vector3 a, Vector3 b, float more)
        {
            Vector3 m = new Vector3(more, more, more);
            S.Skin.Frame(Vector3.Min(a, b) - m, Vector3.Max(a, b) + m, true, false);
        }

        /// <summary>How thick the strand is that the button is drawing now, m.</summary>
        private float JuiceFat => JuiceR * Size;

        /// <summary>
        /// Dragging: a crooked strand along the stroke, thin where it starts, with necks and bellies, now and then with a
        /// fork or a loop. The pen trails the pointer on a short string, so a corner of the hand comes out round.
        /// </summary>
        private void Juice(GooSystem sys, Emitter e, GooHit h)
        {
            var S = sys.Strands;
            float r = JuiceFat;
            if (_stroke.Count == 0)
            {
                _beat = S.Rnd(); _since = 0; _long = 0f;
                _sway.Start(S, 0.6f * JuiceShape.BendShort, 0.8f * JuiceShape.BendLong);
                _width.Start(S, r, Uneven);
                int a = PutJuice(sys, e, h, 0.5f * r, _beat);
                if (a < 0) return;
                _stroke.Add(a);
                _juiceAt = _juiceTo = h.Point;
                return;
            }
            // the pointer left the body and came back far off: a new strand
            if ((h.Point - _juiceAt).sqrMagnitude > 0.15f * 0.15f) { JuiceEnd(sys); return; }
            // a fast hand is followed in short steps, or the corner it cut would be all one sees of its way
            Vector3 was = _juiceTo;
            int bits = Mathf.Clamp(Mathf.CeilToInt((h.Point - was).magnitude / 0.003f), 1, 60);
            Near(S, Vector3.Min(Vector3.Min(_juiceAt, was), h.Point), Vector3.Max(Vector3.Max(_juiceAt, was), h.Point), 0.03f);
            float lag = Mathf.Max(0.011f, 4f * r);
            for (int k = 1; k <= bits; k++) if (!Pen(sys, e, Vector3.Lerp(was, h.Point, k / (float)bits), lag)) break;
            _juiceTo = h.Point;
            S.Lengths();
        }

        /// <summary>The pen is pulled towards `to` until it is `lag` from it, laying blobs on its way; false: it cannot go on.</summary>
        private bool Pen(GooSystem sys, Emitter e, Vector3 to, float lag)
        {
            float r = JuiceFat, gap = JuiceShape.Gap(r);
            for (int k = 0; k < 60; k++)
            {
                float far = (to - _juiceAt).magnitude;
                if (far < lag + gap) return true;
                Vector3 way = (to - _juiceAt) / far;
                if (_stroke.Count == 0 || !JuiceOn(sys, e, _juiceAt + way * gap, way, r, gap)) return false;
                _juiceAt += way * gap;
            }
            return true;
        }

        private bool JuiceOn(GooSystem sys, Emitter e, Vector3 at, Vector3 way, float r, float gap)
        {
            var S = sys.Strands;
            int prev = _stroke[_stroke.Count - 1];
            if (prev >= S.NCount || S.N[prev].St == Ns.Dead || !S.N[prev].Keep) { _stroke.Clear(); return false; }
            Vector3 side = Vector3.Cross(S.N[prev].N, way).normalized;
            _long += gap;
            float off = 0.009f * Crook * _sway.At(S, _long).x * Mathf.Clamp01(_long / 0.02f);
            GooHit q;
            if (!S.Skin.Closest(at + side * off, 0.02f, 0.02f, out q, e.Index)) return true;
            int c = _stroke.Count;
            // it starts thin
            float w = r * Mathf.Lerp(0.5f, _width.At(S, _long), Mathf.Clamp01(_long / (4f * r)));
            int i = PutJuice(sys, e, q, w, _beat + 18f * _long);
            if (i < 0) return false;
            S.NewLink(prev, i, (S.N[i].P - S.N[prev].P).magnitude);
            _stroke.Add(i);
            _since++;
            if (_since < 8 || S.Rnd() > 0.12f) return true;
            _since = 0;
            float turn = S.Rnd() < 0.5f ? 1f : -1f;
            if (S.Rnd() < 0.5f && _stroke.Count > 9) return Eye(sys, e, side * turn, r, gap, c);
            Vector3 along = (S.N[i].P - S.N[prev].P).normalized;
            Walk(sys, e, i, along, (way + side * (turn * (0.6f + 0.5f * S.Rnd()))).normalized, (5f + 5f * S.Rnd()) * gap, 0.7f * r);
            return true;
        }

        /// <summary>A narrow oval loop: a second way beside the last eight blobs, leaving and joining the strand along it.</summary>
        private bool Eye(GooSystem sys, Emitter e, Vector3 side, float r, float gap, int c)
        {
            var S = sys.Strands;
            const int far = 8;
            int first = _stroke.Count - 1 - far, last = _stroke[first], end = _stroke[_stroke.Count - 1];
            for (int k = 0; k <= far; k++) { int j = _stroke[first + k]; if (j >= S.NCount || S.N[j].St == Ns.Dead) return true; }
            for (int k = 1; k < far; k++)
            {
                float f = Mathf.Sin(3.1415927f * k / far);
                Vector3 p = S.N[_stroke[first + k]].P + side * (3.6f * r * f * f);
                GooHit q;
                if (!S.Skin.Closest(p, 0.012f, 0.012f, out q, e.Index)) return true;
                int m = PutJuice(sys, e, q, r * Mathf.Lerp(0.6f, 0.38f, f), _beat + 0.07f * (c + k));
                if (m < 0) return false;
                S.NewLink(last, m, gap, true);
                last = m;
            }
            S.NewLink(last, end, gap, true);
            return true;
        }

        /// <summary>The button was let go: the strand goes on to where the pointer was and ends in a drop, with a thin neck before it.</summary>
        private void JuiceEnd(GooSystem sys)
        {
            if (_stroke.Count == 0) return;
            var S = sys.Strands;
            float r = JuiceFat, gap = JuiceShape.Gap(r);
            int em = _stroke[_stroke.Count - 1] < S.NCount ? S.N[_stroke[_stroke.Count - 1]].Em : -1;
            if (em >= 0 && em < sys.Emitters.Count && _stroke.Count > 1 && (_juiceTo - _juiceAt).magnitude < 0.15f) 
            {
                _since = -1000;
                Near(S, _juiceAt, _juiceTo, 0.03f);
                Pen(sys, sys.Emitters[em], _juiceTo, 0f);
            }
            float left = 0f;
            for (int k = _stroke.Count - 1; k >= 0 && left < 8f * r; k--)
            {
                int i = _stroke[k];
                if (i < S.NCount && S.N[i].Keep) Wide(S, i, r * JuiceWidth.Tip(S.N[i].Width / r, left / r, Uneven));
                left += gap;
            }
            _stroke.Clear();
            S.Lengths();
        }

        // a blob in the middle of the last strand Walk made, and its direction there
        private int _mid = -1;
        private Vector3 _midWay;

        /// <summary>A crooked strand over the surface from blob `from`, setting out along `head` and then going `way`, ending in a drop.</summary>
        private void Walk(GooSystem sys, Emitter e, int from, Vector3 head, Vector3 way, float far, float r)
        {
            var S = sys.Strands;
            _mid = -1;
            int n = Mathf.Clamp(Mathf.RoundToInt(far / JuiceShape.Gap(r)), 4, 90), prev = from;
            float beat = S.N[from].Seed, step = far / n, root = S.N[from].Width;
            var sway = new JuiceSway();
            float shorter = Mathf.Clamp(far / 0.08f, 0.35f, 1f);
            sway.Start(S, shorter * JuiceShape.BendShort, shorter * JuiceShape.BendLong);
            var width = new JuiceWidth();
            width.Start(S, r, Uneven);
            Vector3 at = S.N[from].P, d = head;
            for (int k = 1; k <= n; k++)
            {
                Vector3 nrm = S.N[prev].N;
                d -= nrm * Vector3.Dot(d, nrm);
                way -= nrm * Vector3.Dot(way, nrm);
                if (d.sqrMagnitude < 0.01f || way.sqrMagnitude < 0.01f) break;
                d.Normalize(); way.Normalize();
                float s = k * step, w = r * JuiceWidth.Tip(width.At(S, s), (far - s) / r, Uneven);
                // out of the strand it starts no thicker than it
                w = Mathf.Lerp(Mathf.Min(w, 0.85f * root), w, Mathf.Clamp01((k - 1) / 3f));
                Vector3 want = way + Vector3.Cross(nrm, way) * (1.1f * Crook * sway.At(S, s - 0.5f * step).x);
                d = JuiceShape.Turn(d, want.normalized, step, Mathf.Max(0.8f * r, w));
                GooHit q;
                if (!S.Skin.Closest(at + d * step, 0.015f, 0.015f, out q, e.Index)) break;
                at = q.Point;
                int i = PutJuice(sys, e, q, w, beat + 18f * s);
                if (i < 0) return;
                S.NewLink(prev, i, step, k == 1 && S.N[from].Deg > 1);
                prev = i;
                if (k == Mathf.Max(2, (int)(0.4f * n))) { _mid = i; _midWay = d; }
            }
            if (prev != from) Wide(S, prev, Mathf.Lerp(1.25f, 1.75f, Uneven) * r);
        }

        /// <summary>One click at the opening: strands outwards over the skin all round it, and a few drops.</summary>
        private void JuiceAround(GooSystem sys, Emitter e, GooHit h)
        {
            var S = sys.Strands;
            float r = JuiceR * Size, reach = Reach * Size, open = 0.18f * reach;
            Near(S, h.Point, h.Point, 1.5f * reach + 0.02f);
            Vector3 t1 = Vector3.Cross(h.Normal, Mathf.Abs(h.Normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(h.Normal, t1);
            float turn = S.Rnd() * 6.2832f;
            int n = Mathf.Clamp(Around, 1, 200);
            for (int a = 0; a < n; a++)
            {
                float ang = turn + (a + 0.7f * (S.Rnd() - 0.5f)) * 6.2832f / n;
                Vector3 d = t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang);
                GooHit q;
                if (!S.Skin.Closest(h.Point + d * (open * (0.7f + 0.6f * S.Rnd())), 0.02f, 0.02f, out q, e.Index)) continue;
                int i = PutJuice(sys, e, q, 0.6f * r, S.Rnd());
                if (i < 0) return;
                float far = reach * (0.35f + 0.75f * S.Rnd()), fat = r * (1f + 0.9f * Uneven * (S.Rnd() - 0.5f));
                Walk(sys, e, i, d, d, far, fat);
                // now and then an arm, out of the middle of the strand
                if (S.Rnd() < 0.3f && _mid >= 0) Walk(sys, e, _mid, _midWay, (_midWay + Vector3.Cross(h.Normal, _midWay) * (S.Rnd() < 0.5f ? 0.9f : -0.9f)).normalized, 0.5f * far, 0.65f * fat);
            }
            for (int k = 0; k < n / 3; k++)
            {
                float ang = S.Rnd() * 6.2832f;
                GooHit q;
                if (S.Skin.Closest(h.Point + (t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang)) * (reach * (0.5f + 0.8f * S.Rnd())), 0.02f, 0.02f, out q, e.Index)) PutJuice(sys, e, q, r * (0.45f + 0.8f * S.Rnd()), S.Rnd());
            }
            S.Lengths();
        }

        /// <summary>A streak along the stroke, as a running drop leaves one: a thin film.</summary>
        private void Smear(GooSystem sys, Emitter e, GooHit h)
        {
            var S = sys.Strands;
            float width = Radius, gap = 1.6f * width;
            if (_last < 0) { PutStreak(S, e, h, width, gap); _last = 1; _lastAt = h.Point; return; }
            Vector3 from = _lastAt;
            float d = (h.Point - from).magnitude;
            if (d < gap) return;
            // far in one frame: filled in, on what lies between
            int steps = d < 0.15f ? Mathf.Min(60, Mathf.CeilToInt(d / gap)) : 1;
            if (steps > 1) S.Skin.Frame(Vector3.Min(from, h.Point) - Vector3.one * 0.03f, Vector3.Max(from, h.Point) + Vector3.one * 0.03f, true, false);
            for (int k = 1; k <= steps; k++)
            {
                GooHit q = h;
                if (k < steps && !S.Skin.Closest(Vector3.Lerp(from, h.Point, k / (float)steps), 0.02f, 0.02f, out q, e.Index)) continue;
                PutStreak(S, e, q, width, gap);
            }
            _lastAt = h.Point;
        }

        private static void PutStreak(StrandSolver S, Emitter e, GooHit h, float width, float gap)
        {
            S.NewStreak(h.Point, h.Normal, h.Surf, h.At, width, 2f * width * gap * 0.0003f, e.Index, 0f, true);
        }

        /// <summary>Takes all goo within r of `at`: blobs of every kind (not those still held by a source) and pool pieces; of one emitter, or all for em &lt; 0.</summary>
        public int Erase(GooSystem sys, int em, Vector3 at, float r)
        {
            var S = sys.Strands;
            int n = 0;
            _rub.Clear();
            for (int i = 0; i < S.NCount; i++)
            {
                // a two-point string's ends are taken away with their pair, not rubbed out
                if (S.N[i].St == Ns.Dead || S.N[i].St == Ns.Held || S.N[i].Pin || (em >= 0 && S.N[i].Em != em)) continue;
                if ((S.N[i].P - at).sqrMagnitude >= r * r) continue;
                _rub.Add(i);
            }
            sys.Strokes.Erasing(sys, _rub);
            foreach (int i in _rub) { S.KillNode(i); n++; }
            n += sys.Pools.Erase(at, r, em, sys.Strokes.Open ? i => sys.Strokes.Erasing(sys, ref sys.Pools.A[i]) : (System.Action<int>)null);
            Erased += n;
            return n;
        }

        private readonly System.Collections.Generic.List<int> _rub = new System.Collections.Generic.List<int>();
        private GooHit _hit;
        private int _em = -1;            // the source painted with: only what its goo lands on is painted on

        private bool Ray(GooSystem sys, Ray ray, out GooHit hit, out Vector3 at, out Vector3 normal)
        {
            hit = new GooHit { Surf = -1 };
            at = normal = Vector3.zero;
            float best = 1e9f;
            var skin = sys.Strands.Skin;
            for (int m = 0; m < skin.Meshes.Count; m++)
            {
                var s = skin.Meshes[m];
                if (!s.Alive || !s.Shown || !skin.Uses(s, _em) || (!s.Skinned && !s.Rend.bounds.IntersectRay(ray))) continue;
                s.Frame(skin.MostOf(s), false, true);
                if (!s.Ready || !new Bounds((s.BMin + s.BMax) * 0.5f, s.BMax - s.BMin).IntersectRay(ray)) continue;
                int tri;
                Vector3 bary, o = s.ToLocal(ray.origin), dir = s.Inv * ray.direction;
                float d = s.Shape.Ray(o, dir, out tri, out bary);
                if (tri < 0 || d >= best) continue;
                best = d;
                hit.Surf = m; hit.Plane = -1;
                hit.At = s.MakeAnchor(tri, bary, o + dir * d);
                hit.Point = ray.origin + ray.direction * d;
                hit.Normal = s.Rot * s.Shape.Normal(tri);
            }
            for (int i = 0; i < skin.Planes.Count; i++)
            {
                var pl = skin.Planes[i];
                if (!skin.Uses(pl, _em)) continue;
                float nd = Vector3.Dot(ray.direction, pl.Normal);
                if (Mathf.Abs(nd) < 1e-4f) continue;
                float d = Vector3.Dot(pl.Point - ray.origin, pl.Normal) / nd;
                if (d <= 0.01f || d >= best) continue;
                Vector3 pt = ray.origin + ray.direction * d;
                if (pl.Distance(pt) == float.MaxValue) continue;
                best = d;
                hit.Surf = -1; hit.Plane = i; hit.Point = pt; hit.Normal = pl.Normal;
                hit.At = new Anchor { P = pt, N = pl.Normal };
            }
            // 0.20.0: the eraser finds the water of painted puddles too, whatever is under them
            if (Kind == 4)
                foreach (var p in sys.Puddles.List)
                {
                    if (!p.Painted || (EraseOwn && p.E.Index != _em)) continue;
                    Vector3 pt;
                    if (!Level(ray, p.C, p.Up, out pt)) continue;
                    float d = (pt - ray.origin).magnitude, x, y, z;
                    p.Local(pt, out x, out z, out y);
                    if (d >= best || !p.Inside(x, z)) continue;
                    best = d;
                    hit.Surf = hit.Plane = -1; hit.Point = pt; hit.Normal = p.Up;
                    hit.At = new Anchor { P = pt, N = p.Up };
                }
            _hit = hit;
            at = hit.Point; normal = hit.Normal;
            return best < 1e8f;
        }

        /// <summary>Two points: the first click is one end, the second the other; that makes the pair.</summary>
        private void TwoPoints(GooSystem sys, Emitter e, GooHit h)
        {
            if (!HasFirst) { First = h; HasFirst = true; return; }
            // the same place twice: still waiting for the other end
            if ((h.Point - First.Point).sqrMagnitude < 0.002f * 0.002f) return;
            HasFirst = false;
            Made = sys.Pairs.Make(e, First, h);
            Made.Still = PairStill; Made.Bend = PairBend; Made.Swing = PairSwing;
            sys.Strokes.Begin(sys.Strands, Names[5]);
            sys.Strokes.Made(Made);
        }

        public static int Put(GooSystem sys, Emitter e, GooHit h, float vol)
        {
            int i = sys.Strands.NewNode(h.Point, Vector3.zero, vol, e.Index, 0f);
            if (i < 0) return -1;
            sys.Strands.N[i].Paint = true;
            sys.Strands.N[i].R = Mathf.Pow(vol * 0.2387f, 0.3333f);
            sys.Strands.Stick(i, ref h);
            return i;
        }

        private void Splat(GooSystem sys, Emitter e, GooHit h)
        {
            var S = sys.Strands;
            S.Skin.Frame(h.Point - Vector3.one * 0.12f * Size, h.Point + Vector3.one * 0.12f * Size, true, false);
            float r0 = e[Pm.Thickness] * Size;
            int mid = Put(sys, e, h, 4.18879f * Mathf.Pow(1.5f * r0, 3f));
            if (mid < 0) return;
            int arms = 5 + (int)(S.Rnd() * 4f);
            var ends = new int[arms];
            Vector3 t1 = Vector3.Cross(h.Normal, Mathf.Abs(h.Normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(h.Normal, t1);
            for (int a = 0; a < arms; a++)
            {
                float ang = (a + 0.7f * S.Rnd()) * 6.2832f / arms;
                float len = e[Pm.WebReach] * Size * (0.5f + 1.1f * S.Rnd());
                Vector3 d = t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang);
                int prev = mid, bits = 4, third = -1;
                for (int b = 1; b <= bits; b++)
                {
                    GooHit q;
                    if (!S.Skin.Closest(h.Point + d * (len * b / bits) + S.RndDir() * (0.06f * len), 0.02f, 0.02f, out q, e.Index)) break;
                    float r = r0 * (b == bits ? 0.85f : 0.4f + 0.25f * S.Rnd());
                    int i = Put(sys, e, q, b == bits ? 4.18879f * r * r * r : 3.1416f * r * r * len / bits);
                    if (i < 0) return;
                    S.N[i].Webbed = true;
                    S.NewLink(prev, i, len / bits, b > 1);
                    prev = i;
                    if (b == 2) third = i;
                }
                ends[a] = third;
            }
            // cross threads: the gaps between them are the holes
            for (int a = 0; a < arms; a++)
            {
                int b = (a + 1) % arms;
                if (ends[a] >= 0 && ends[b] >= 0 && S.Rnd() < 0.6f * e[Pm.Web] + 0.2f) S.NewLink(ends[a], ends[b], Vector3.Distance(S.N[ends[a]].P, S.N[ends[b]].P), true);
            }
            S.N[mid].Webbed = true;
            S.Lengths();
        }

        private void Line(GooSystem sys, Emitter e, GooHit h, bool drip)
        {
            var S = sys.Strands;
            float r0 = e[Pm.Thickness] * Size;
            float gap = Mathf.Max(0.006f, 1.6f * r0);
            if (_last >= 0 && _last < S.NCount && S.N[_last].St != Ns.Dead && (h.Point - _lastAt).magnitude < gap) return;
            float r = r0 * (drip ? 0.6f + 0.5f * S.Rnd() : 0.5f);
            int i = Put(sys, e, h, 3.1416f * r * r * gap);
            if (i < 0) return;
            if (!drip) S.N[i].Webbed = true;
            if (_last >= 0 && _last < S.NCount && S.N[_last].St != Ns.Dead)
            {
                float d = (h.Point - _lastAt).magnitude;
                if (d < 0.1f) S.NewLink(_last, i, d);
            }
            _last = i;
            _lastAt = h.Point;
            S.Lengths();
        }
    }
}
