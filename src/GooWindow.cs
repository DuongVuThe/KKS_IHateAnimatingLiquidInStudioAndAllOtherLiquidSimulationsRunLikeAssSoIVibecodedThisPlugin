// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Linq;
using KKAPI.Studio;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    // 0.20.1: GUILayout without its garbage
    using GUILayout = Lay;
    using static Lay;

    /// <summary>
    /// The window, built like BubbleBody's. At the top: counts and time, the goo being edited (◄ ►, + New, Remove), the
    /// action buttons with their Timeline keys. On the left the pages, each made of sections that fold; on the right the
    /// presets; at the bottom what the control under the mouse does.
    ///
    /// Its height follows the open page. The height is worked out once a frame, before the frame's first event, and
    /// never while a mouse button is held in it: within a frame every event sees the same window (no flicker).
    /// </summary>
    internal class GooWindow : MonoBehaviour
    {
        private const int WindowId = 0x53474F4F;
        private const float TitleH = 20f, LeftW = 110f, RightW = 190f, MinPage = 240f;
        private const float Grip = 34f;            // the corner to resize from: within the line of help at the foot of the window

        internal static GooWindow Instance;
        public static bool Visible;
        internal static Emitter Selected;
        /// <summary>The two-point string open on the Surfaces page.</summary>
        internal static GooPair SelectedPair;
        internal readonly PaintTool Paint = new PaintTool();

        private Rect _rect = new Rect(160, 60, 900, 640);
        private Vector2 _scroll, _scrollR;
        private int _tab;
        private bool _confirmSave;
        internal static readonly string[] Pages = { "Source", "Shooting", "Strings", "Landing", "Look", "Surfaces", "Timeline", "Speed" };
        private string _newPreset = "", _newLook = "";
        private LineRenderer[] _arrow;

        // the height: the window without its page (measured), the open page's list (measured), the most the corner allows
        private float _fixed = 300f, _fixedNext = 300f, _content = 300f, _contentNext = 300f;
        private float _userMaxH = 4000f;
        private float _before = -1f;       // the height before the last change: one that flips straight back to it is not taken
        private int _changedAt = -10, _flips;
        private bool _swing;
        private int _fitFrame = -1;
        private bool _held, _sizing, _resize;
        private Vector2 _sizeMouse;
        private Rect _sizeStart;
        private float _newW, _newH;
        private static int _forceNext = -1;

        /// <summary>Messages go to the window's top line, where they fade.</summary>
        private string _status { set { GooUI.Say(value); } }

        /// <summary>For tests: the window as it is, and a log of what each event drew with (frame, event, rect, page).</summary>
        internal Rect WindowRect => _rect;
        internal static List<string> EventLog;
        /// <summary>For the tests: what the Surfaces page drew in each event (source, keys, scroll, page and content height).</summary>
        internal static List<string> SurfaceLog;
        internal static int TestFold = -1;

        internal static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("GooWindow");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GooWindow>();
            Instance.Paint.PairStill = GooPlugin.PairStill.Value;
            Instance.Paint.PairBend = GooPlugin.PairBend.Value;
            Instance.Paint.PairSwing = GooPlugin.PairSwing.Value;
        }

        private bool OverWindow => Visible && Shown.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));

        private void Update()
        {
            if (GooPlugin.WindowHotkey.Value.IsDown()) { if (Visible && _small) Unfold(); else Visible = !Visible; }
            var sys = GooSystem.Instance;
            if (Selected != null && !sys.Emitters.Contains(Selected)) Selected = null;
            if (Selected == null && sys.Emitters.Count > 0) Selected = sys.Emitters[0];
            Keys(sys);
            Listed(sys);
            bool over = OverWindow;
            if (_undoFrame != Time.frameCount && TakesUndo) { _undoFrame = Time.frameCount; UndoStroke(sys); }
            long pt = Prof.Now;
            Paint.Update(sys, Selected, over || !Visible);
            Prof.Lap(Prof.Brush, pt);
            if (Paint.NewPuddle != null)
            {
                // 0.20.0: painted on from here: its own page has the brush too
                Selected = Paint.NewPuddle; Paint.NewPuddle = null;
                _tab = 1; _scroll = Vector2.zero;
                _status = Selected.Name + " made, on a folder of its own. Paint on to make it bigger.";
            }
            if (Paint.Refused != null) { _status = Paint.Refused; Paint.Refused = null; }
            CameraGuard.SetSuspended(over || _held || _sizing || (Visible && Paint.TakesMouse));
            if (Visible) WindowBlocker.Cover(Shown); else WindowBlocker.Hide();
            Arrows(sys);
        }

        /// <summary>0.21.0: the shortcuts of the plugin's settings; none is set until the user does.</summary>
        private void Keys(GooSystem sys)
        {
            if (Pressed(GooPlugin.KeyClear)) RunKey(sys, 0);
            if (Pressed(GooPlugin.KeyClearAll)) RunKey(sys, 1);
            if (Pressed(GooPlugin.KeyDraw)) RunKey(sys, 2);
            if (Pressed(GooPlugin.KeyNext)) RunKey(sys, 3);
            if (Pressed(GooPlugin.KeyPrevious)) RunKey(sys, 4);
        }

        /// <summary>What a shortcut does: 0 clear this, 1 clear all, 2 start or stop drawing, 3 next goo, 4 previous goo.</summary>
        internal void RunKey(GooSystem sys, int which)
        {
            var all = sys.Emitters;
            if (which == 0 && Selected != null) { sys.DoClear(Selected); _status = Selected.Name + " cleared."; }
            if (which == 1) { sys.DoClearAll(true); _status = "All goo cleared."; }
            if (which == 2)
            {
                // the brush is there only while the window is
                Paint.On = !(Paint.On && Visible);
                if (Paint.On) Visible = true;
                _status = Paint.On ? "Drawing: on." : "Drawing: off.";
            }
            if (which >= 3 && all.Count > 0)
            {
                int at = Selected != null ? all.IndexOf(Selected) : -1;
                Selected = all[at < 0 ? 0 : (at + (which == 3 ? 1 : all.Count - 1)) % all.Count];
                _status = Selected.Name + " is open now.";
            }
        }

        private static bool Pressed(BepInEx.Configuration.ConfigEntry<BepInEx.Configuration.KeyboardShortcut> entry)
        {
            var k = entry.Value;
            if (k.MainKey == KeyCode.None || !k.IsDown()) return false;
            // while something is typed only keys that type nothing: F1-F15, or with Ctrl or Alt
            bool types = k.MainKey < KeyCode.F1 || k.MainKey > KeyCode.F15;
            foreach (var m in k.Modifiers) if (m == KeyCode.LeftControl || m == KeyCode.RightControl || m == KeyCode.LeftAlt || m == KeyCode.RightAlt) types = false;
            return !types || !Typing;
        }

        /// <summary>A text field has the keys: Studio's own, or one of any plugin's window.</summary>
        private static bool Typing => Singleton<Studio.Studio>.Instance.isInputNow || GUIUtility.keyboardControl != 0;

        // the box of this window that has the keyboard, 0 = none; a click may just have given it to one
        private int _box;
        private bool _clicked;

        private void LeaveBox()
        {
            if (_box != 0 && GUIUtility.keyboardControl == _box) GUIUtility.keyboardControl = 0;
            _box = 0; _clicked = false;
        }

        private int _undoFrame = -1;

        /// <summary>0.19.0: Ctrl+Z takes back a stroke of the brush now (Studio's own undo then waits).</summary>
        internal bool TakesUndo
        {
            get
            {
                if (_undoFrame == Time.frameCount) return true;
                var sys = GooSystem.Instance;
                if (!Visible || !Paint.On || sys == null || (sys.Strokes.Count == 0 && !Paint.Drawing) || sys.Rec.Playing(sys)) return false;
                if (!Input.GetKeyDown(KeyCode.Z) || !(Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))) return false;
                return !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) && !Singleton<Studio.Studio>.Instance.isInputNow;
            }
        }

        internal void UndoStroke(GooSystem sys)
        {
            string was = Paint.Undo(sys);
            // the puddle it made is gone: back to the source it was painted from
            if (Selected != null && !sys.Emitters.Contains(Selected)) Selected = sys.Strokes.Back != null && sys.Emitters.Contains(sys.Strokes.Back) ? sys.Strokes.Back : null;
            _status = was != null ? "Undid the last " + was + "." : "No stroke to undo.";
        }

        private int _listed;

        /// <summary>Another goo, or another one open: Timeline's list is redrawn, because it lists what is open here.</summary>
        private void Listed(GooSystem sys)
        {
            int h = sys.Emitters.Count * 100003 + (Selected != null ? Selected.Id : 0);
            foreach (var e in sys.Emitters) unchecked { h = h * 31 + (e.Name ?? "").GetHashCode(); }
            if (h == _listed) return;
            _listed = h;
            if (TimelineClock.Installed) TimelineKeys.Refresh();
        }

        private void OnDisable()
        {
            CameraGuard.SetSuspended(false);
            WindowBlocker.Hide();
        }

        /// <summary>Markers on the two ends: only while the window is open, never in a capture.</summary>
        private void Arrows(GooSystem sys)
        {
            bool show = Visible && Selected != null && !sys.Capturing;
            if (_arrow == null)
            {
                var sh = show ? Shader.Find("Sprites/Default") : null;
                if (sh == null) return;
                var mat = new Material(sh);
                _arrow = new LineRenderer[2];
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("stringgoo_marker" + i) { layer = 10 };
                    go.transform.SetParent(transform, false);
                    _arrow[i] = go.AddComponent<LineRenderer>();
                    _arrow[i].sharedMaterial = mat;
                    _arrow[i].startColor = _arrow[i].endColor = i == 0 ? new Color(0.3f, 0.9f, 1f) : new Color(0.6f, 1f, 0.4f);
                    _arrow[i].startWidth = 0.004f; _arrow[i].endWidth = 0.0005f;
                    _arrow[i].positionCount = 2;
                }
            }
            for (int i = 0; i < 2; i++)
            {
                var p = show ? (i == 0 ? Selected.Src : Selected.Second) : null;
                _arrow[i].enabled = p != null && p.Ok;
                if (!_arrow[i].enabled) continue;
                _arrow[i].SetPosition(0, p.Pos);
                _arrow[i].SetPosition(1, p.Pos + p.Dir * 0.07f);
            }
        }

        // ------------------------------------------------------------------ the window and its height

        private void OnGUI()
        {
            if (!Visible) { LeaveBox(); return; }
            long pt = Prof.Now;
            Gui();
            Prof.Lap(Prof.Window, pt);
        }

        private void Gui()
        {
            GooUI.Styles();
            var ev = Event.current;
            if (ev.rawType == EventType.MouseUp) { _held = false; LetGo(); }
            if (ev.rawType == EventType.MouseDown && !Shown.Contains(ev.mousePosition)) LeaveBox();
            // the frame's first event: the height for the whole frame
            if (ev.type == EventType.Layout && Time.frameCount != _fitFrame) { _fitFrame = Time.frameCount; if (_small) FitChip(); else Fit(); }
            if (Paint.On && Paint.HasHit && ev.type == EventType.Repaint) Ring(Paint.At, Paint.Normal, Paint.Radius);
            if (ev.type == EventType.Repaint) { PairRings(); ShapeLine(); }
            if (_small) { GUI.Window(WindowId + 1, _chip, _chipIt ?? (_chipIt = DrawChip), GUIContent.none, GUIStyle.none); return; }
            _rect = GUI.Window(WindowId, _rect, _drawIt ?? (_drawIt = Draw), Title(), GooUI.Win);
            if (_resize)
            {
                // the corner dragged: the window follows the mouse, and the height dragged to is the most it grows to
                _resize = false;
                _rect.width = _newW;
                _rect.height = _newH;
                _userMaxH = _newH;
            }
        }

        // ------------------------------------------------------------------ 1.0.0: minimized to a small button

        private const float ChipSize = 34f;
        private bool _small, _chipMoved;
        private Rect _chip, _smallAt;      // where the button is; where the window's own minimize button is, within the window
        private Vector2 _chipFrom, _chipMouse;
        private GUI.WindowFunction _chipIt;

        /// <summary>What of it is on the screen: the window, or the button it is minimized to.</summary>
        private Rect Shown => _small ? _chip : _rect;
        internal bool Small => _small;
        internal Rect ShownRect => Shown;

        /// <summary>The window goes, a small button stays where its minimize button was.</summary>
        internal void Fold()
        {
            LeaveBox(); LetGo();
            _small = true; _held = _chipMoved = false;
            _chip = new Rect(_rect.x + _smallAt.x, _rect.y + _smallAt.y, ChipSize, ChipSize);
            FitChip();
        }

        /// <summary>The window again: where it was, or, if the button was moved, so that its minimize button is there.</summary>
        internal void Unfold()
        {
            _small = _held = false;
            if (!_chipMoved) return;
            _rect.x = Mathf.Clamp(_chip.x - _smallAt.x, 0f, Mathf.Max(0f, Screen.width - _rect.width));
            _rect.y = Mathf.Clamp(_chip.y - _smallAt.y, 0f, Mathf.Max(0f, Screen.height - _rect.height));
        }

        private void FitChip()
        {
            if (!Input.GetMouseButton(0)) _held = false;
            _chip.x = Mathf.Clamp(_chip.x, 0f, Mathf.Max(0f, Screen.width - ChipSize));
            _chip.y = Mathf.Clamp(_chip.y, 0f, Mathf.Max(0f, Screen.height - ChipSize));
        }

        /// <summary>Clicked it opens the window; pulled by more than a few pixels it moves.</summary>
        private void DrawChip(int id)
        {
#if !KKS
            bool was = GL.sRGBWrite;
            GL.sRGBWrite = true;      // as the window's own Draw
#endif
            var ev = Event.current;
            var all = new Rect(0f, 0f, ChipSize, ChipSize);
            int me = GUIUtility.GetControlID(FocusType.Passive);
            if (ev.type == EventType.Repaint) GooUI.Chip(all, all.Contains(ev.mousePosition) || GUIUtility.hotControl == me);
            else if (ev.type == EventType.ScrollWheel || (ev.isMouse && ChipMouse(ev.type, ev.button, GUIUtility.GUIToScreenPoint(ev.mousePosition), me))) ev.Use();
#if !KKS
            GL.sRGBWrite = was;
#endif
        }

        private bool _chipPulled;

        /// <summary>The mouse on the button, `at` on the screen; `me`: the button's control. True: it was meant for it.</summary>
        internal bool ChipMouse(EventType type, int button, Vector2 at, int me)
        {
            if (type == EventType.MouseDown)
            {
                if (button != 0) return true;
                GUIUtility.hotControl = me;
                _held = true; _chipPulled = false;
                _chipFrom = _chip.position;
                _chipMouse = at;
                return true;
            }
            if (GUIUtility.hotControl != me) return false;
            if (type == EventType.MouseDrag)
            {
                Vector2 by = at - _chipMouse;
                if (by.sqrMagnitude > 16f) _chipPulled = true;
                if (_chipPulled) { _chip.position = _chipFrom + by; _chipMoved = true; FitChip(); }
                return true;
            }
            if (type != EventType.MouseUp || button != 0) return false;
            GUIUtility.hotControl = 0;
            _held = false;
            if (!_chipPulled) Unfold();
            return true;
        }

        private GUI.WindowFunction _drawIt;
        private string _title = "", _keyText = "";
        private BepInEx.Configuration.KeyboardShortcut _titleKey;

        private string Title()
        {
            var k = GooPlugin.WindowHotkey.Value;
            if (_title == "" || !k.Equals(_titleKey))
            {
                _titleKey = k;
                _keyText = k.ToString();
                _title = GooPlugin.Name + " " + GooPlugin.Version + "  (" + _keyText + ")";
            }
            return _title;
        }

        /// <summary>Where a two-point string is being put (its first point), and the two ends of the one open.</summary>
        private void PairRings()
        {
            var sys = GooSystem.Instance;
            if (sys == null) return;
            if (Paint.On && Paint.HasFirst) Ring(Paint.First.Point, Paint.First.Normal, 0.006f);
            var p = SelectedPair;
            if (p == null || !sys.Pairs.List.Contains(p) || Pages[_tab] != "Surfaces") return;
            var S = sys.Strands;
            foreach (int i in new[] { p.A[0], p.B[0] })
                if (i >= 0 && i < S.NCount && S.N[i].St == Ns.Stuck) Ring(S.N[i].P, S.N[i].N, Mathf.Max(0.004f, 1.6f * S.N[i].R));
        }

        /// <summary>The paint brush: a ring of dots on the surface under the mouse.</summary>
        private static void Ring(Vector3 at, Vector3 n, float r)
        {
            var cam = GooSystem.SceneCamera();
            if (cam == null || n.sqrMagnitude < 0.5f) return;
            Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(n, t1);
            var was = GUI.color;
            for (int k = 0; k < 40; k++)
            {
                float a = k * 6.2832f / 40f;
                Vector3 sp = cam.WorldToScreenPoint(at + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r + n * 0.001f);
                if (sp.z <= 0f) continue;
                float x = sp.x, y = Screen.height - sp.y;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(x - 1.5f, y - 1.5f, 3f, 3f), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(x - 0.5f, y - 0.5f, 1f, 1f), Texture2D.whiteTexture);
            }
            GUI.color = was;
        }

        /// <summary>The height for this frame, from what the last frame measured; not while a mouse button is held in the window.</summary>
        private void Fit()
        {
            _fixed = _fixedNext;
            _content = _contentNext;
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1)) { _held = false; LetGo(); }
            if (_held || _sizing) return;
            float most = Mathf.Max(300f, Mathf.Min(_userMaxH, Screen.height - 8f));
            // the scroll view's own padding too, or a page that just fits shows a scrollbar
            float pad = GUI.skin != null ? GUI.skin.scrollView.padding.vertical + GUI.skin.scrollView.border.vertical : 0f;
            float want = Mathf.Clamp(_fixed + Mathf.Max(_content + 4f + pad, MinPage), 300f, most);
            if (Mathf.Abs(want - _rect.height) > 2f)
            {
                // 0.7.1: a size swinging to and fro every frame (back to the one before, several times running): the taller
                // one stays. A single change back (a page or a fold that changed a frame late) is still taken.
                bool back = Mathf.Abs(want - _before) <= 2f;
                if (_swing && back) want = _rect.height;      // still between the same two: stays
                else
                {
                    _swing = false;
                    _flips = back && Time.frameCount - _changedAt <= 2 ? _flips + 1 : 0;
                    if (_flips >= 3) { _swing = true; want = Mathf.Max(want, _rect.height); }
                }
                if (Mathf.Abs(want - _rect.height) > 2f)
                {
                    _before = _rect.height;
                    _changedAt = Time.frameCount;
                    _rect.height = want;
                }
            }
            // kept on the screen: moved up rather than made shorter
            if (_rect.yMax > Screen.height) _rect.y = Mathf.Max(0f, Screen.height - _rect.height);
            _rect.x = Mathf.Clamp(_rect.x, 60f - _rect.width, Screen.width - 60f);
        }

#if !KKS
        /// <summary>KK draws plugin windows without the step from linear light to screen colours: grey comes out nearly
        /// black, and buttons and slider tracks could not be seen. On for this window only.</summary>
        private void Draw(int id)
        {
            bool was = GL.sRGBWrite;
            GL.sRGBWrite = true;
            try { DrawAll(id); }
            finally { GL.sRGBWrite = was; }
        }

        private void DrawAll(int id)
#else
        private void Draw(int id)
#endif
        {
            var ev = Event.current;
            long pt = Prof.Now;
            // 0.21.0: a box keeps the keyboard until something else takes it, and no shortcut of Studio or a plugin works that long:
            // Enter, Esc or a click beside it lets go
            if (GUIUtility.keyboardControl != 0)
            {
                if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter || ev.keyCode == KeyCode.Escape)) { GUIUtility.keyboardControl = 0; ev.Use(); }
                else if (ev.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;   // a box that is clicked takes it back
            }
            NewEvent();
            if (_clicked || Focused != "") { _clicked = false; _box = GUIUtility.keyboardControl; }
            if (ev.type == EventType.MouseDown) _held = _clicked = true;
            var sys = GooSystem.Instance;
            float pageH = Mathf.Max(MinPage, _rect.height - _fixed);
            if (EventLog != null) EventLog.Add(Time.frameCount + " " + ev.type + " " + _rect.x.ToString("0") + " " + _rect.y.ToString("0") + " " + _rect.width.ToString("0") + " " + _rect.height.ToString("0") + " " + pageH.ToString("0"));

            GUILayout.BeginArea(new Rect(6f, TitleH, _rect.width - 12f, _rect.height - TitleH - 4f));
            GUILayout.BeginVertical();
            Header(sys);
            EditBar(sys);
            ActionBar(sys);

            GUILayout.BeginHorizontal();
            // the pages
            GUILayout.BeginVertical(GUILayout.Width(LeftW));
            if (!PageShown(_tab)) _tab = 0;
            for (int i = 0; i < Pages.Length; i++)
            {
                if (!PageShown(i)) continue;
                if (GUILayout.Button(PageLabel(i), i == _tab ? GooUI.TabOn : GooUI.TabOff, GUILayout.Height(26f))) { _tab = i; _scroll = Vector2.zero; }
            }
            GUILayout.EndVertical();

            // the page
            float pageW = Mathf.Max(380f, _rect.width - 12f - LeftW - RightW - 16f);
            GUILayout.BeginVertical(GUILayout.Width(pageW));
            GooUI.Page = Pages[_tab];
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            int force = -1;
            if (GUILayout.Button(C("Open all", "Unfold every section of this page"), GooUI.PillOff, GUILayout.Width(80f))) force = 1;
            if (GUILayout.Button(C("Close all", "Fold every section of this page"), GooUI.PillOff, GUILayout.Width(80f))) force = 0;
            GUILayout.EndHorizontal();
            // Open all / Close all reach the folds at the next layout pass
            GooUI.ForceAll = ev.type == EventType.Layout ? _forceNext : -1;
            if (ev.type == EventType.Layout) _forceNext = -1;
            if (force >= 0) _forceNext = force;
            if (TestFold >= 0) { _forceNext = TestFold; TestFold = -1; }
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(pageH));
            // 0.7.1: always as wide as with a scrollbar, so wrapped lines (and so the height) do not change when it
            // shows; else the height swings between two sizes every frame
            var sb = GUI.skin.verticalScrollbar;
            GUILayout.BeginVertical(GUILayout.Width(Mathf.Max(100f, pageW - sb.fixedWidth - sb.margin.horizontal - 6f)));
            DrawPage(sys);
            GooUI.EndFold();
            GooUI.ForceAll = -1;
            GUILayout.EndVertical();
            if (ev.type == EventType.Repaint) _contentNext = GUILayoutUtility.GetLastRect().height;
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            // the presets
            GUILayout.BeginVertical(GUILayout.Width(RightW));
            // up and down only: the presets are made to fit its width
            _scrollR = GUILayout.BeginScrollView(_scrollR, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(pageH + 22f));
            Presets(sys);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            // what the control under the mouse does
            // (as far as the corner to resize from)
            GUILayout.Label(string.IsNullOrEmpty(GUI.tooltip) ? " " : GUI.tooltip, GooUI.Wrap, GUILayout.Width(_rect.width - 12f - Grip), GUILayout.Height(34f));
            GUILayout.EndVertical();
            if (ev.type == EventType.Repaint)
            {
                // all of it but the page's list: the next frame's window is this plus the list
                _fixedNext = TitleH + 4f + GUILayoutUtility.GetLastRect().height - pageH;
            }
            GUILayout.EndArea();

            // the corner to resize from
            int gripId = GUIUtility.GetControlID(FocusType.Passive);
            var grip = new Rect(_rect.width - Grip, _rect.height - Grip, Grip, Grip);
            GUI.Label(grip, C("", "Drag to make the window wider, or taller (the most it grows to)"), GooUI.Dim);
            if (ev.type == EventType.Repaint)
            {
                var was = GUI.color;
                GUI.color = _sizing || grip.Contains(ev.mousePosition) ? GooUI.Gold : new Color(0.75f, 0.75f, 0.75f);
                GUI.DrawTexture(new Rect(Mathf.Round(_rect.width) - GooUI.CornerSize - 4f, Mathf.Round(_rect.height) - GooUI.CornerSize - 4f, GooUI.CornerSize, GooUI.CornerSize), GooUI.Corner);
                GUI.color = was;
            }
            if (ev.type == EventType.MouseDown && grip.Contains(ev.mousePosition))
            {
                _sizing = true;
                // the mouse is this corner's until it is let go: pulled outward it is outside the window at once (0.20.3)
                GUIUtility.hotControl = _gripHot = gripId;
                _sizeStart = _rect;
                _sizeMouse = GUIUtility.GUIToScreenPoint(ev.mousePosition);
                ev.Use();
            }
            else if (_sizing && ev.type == EventType.MouseDrag)
            {
                Vector2 m = GUIUtility.GUIToScreenPoint(ev.mousePosition);
                Resize(_sizeStart.width + m.x - _sizeMouse.x, _sizeStart.height + m.y - _sizeMouse.y);
                ev.Use();
            }
            GUI.DragWindow();
            // what no control took must not reach another window underneath
            if (ev.type == EventType.MouseDown || ev.type == EventType.ScrollWheel) ev.Use();
            Prof.Lap(Prof.Window, pt);
        }

        /// <summary>The corner is let go.</summary>
        private void LetGo()
        {
            _sizing = false;
            if (_gripHot != 0 && GUIUtility.hotControl == _gripHot) GUIUtility.hotControl = 0;
            _gripHot = 0;
        }

        private int _gripHot;

        private void Resize(float w, float h)
        {
            _newW = Mathf.Clamp(w, 780f, 1700f);
            _newH = Mathf.Clamp(h, 300f, Screen.height);
            _resize = true;
        }

        /// <summary>For tests: what a mouse drag does, a frame's worth: the title bar moves the window, the corner sizes it.</summary>
        internal void TestDrag(float dx, float dy, bool corner)
        {
            if (corner)
            {
                if (!_sizing) { _sizing = true; _sizeStart = _rect; _sizeMouse = Vector2.zero; _testCorner = Vector2.zero; }
                _testCorner += new Vector2(dx, dy);
                Resize(_sizeStart.width + _testCorner.x, _sizeStart.height + _testCorner.y);
                _rect.width = _newW; _rect.height = _newH; _userMaxH = _newH; _resize = false;
            }
            else { _held = true; _rect.x += dx; _rect.y += dy; }
        }

        private Vector2 _testCorner;

        internal void TestRelease() { _held = false; _sizing = false; }

        internal void TestRect(float x, float y, float w, float h) { _rect = new Rect(x, y, w, _rect.height); _userMaxH = h; }

        // ------------------------------------------------------------------ the top

        private int _cSources = -1, _cBlobs, _cPieces;
        private bool _cFrozen;
        private string _counts = "";

        /// <summary>What the scene holds: a new text only when a number changed.</summary>
        private string Counts(GooSystem sys)
        {
            int n = sys.Emitters.Count, b = sys.Strands.Alive, p = sys.Pools.Alive;
            if (n == _cSources && b == _cBlobs && p == _cPieces && sys.Frozen == _cFrozen) return _counts;
            _cSources = n; _cBlobs = b; _cPieces = p; _cFrozen = sys.Frozen;
            return _counts = n + (n == 1 ? " source" : " sources") + "  ·  " + b + " blobs  ·  " + p + " pool pieces" + (sys.Frozen ? "  ·  FROZEN" : "");
        }

        private void Header(GooSystem sys)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Counts(sys), GooUI.Dim);
            GUILayout.FlexibleSpace();
            GUILayout.Label(J(N(Mathf.Round((sys.MsBake + sys.MsStep + sys.MsDraw) * 10f) * 0.1f, "F1"), " ms a frame"), GooUI.Dim);
            if (GUILayout.Button(C("−", J("Minimize the window to a small button; click that, or press ", _keyText, ", to open it again")), GUILayout.Width(24f))) Fold();
            if (Event.current.type == EventType.Repaint) { _smallAt = GUILayoutUtility.GetLastRect(); _smallAt.x += 6f; _smallAt.y += TitleH; }
            if (GUILayout.Button(C("×", J("Close the window (", _keyText, " opens it again)")), GUILayout.Width(24f))) Visible = false;
            GUILayout.EndHorizontal();
            if (!sys.Draw.Ok) GUILayout.Label("Cannot draw: " + sys.Draw.Problem, GooUI.Warn);
            if (sys.Note != "") GUILayout.Label("Error: " + sys.Note, GooUI.Warn);
            GooUI.Message();
        }

        private void EditBar(GooSystem sys)
        {
            var all = sys.Emitters;
            int at = Selected != null ? all.IndexOf(Selected) : -1;
            GUILayout.BeginHorizontal();
            GUI.enabled = all.Count > 1;
            if (GUILayout.Button(C("◄", "The goo source before"), GUILayout.Width(26f), GUILayout.Height(26f))) Selected = all[(at - 1 + all.Count) % all.Count];
            GUI.enabled = true;
            string box = Selected == null
                ? "No goo source yet: press + New (select an item or folder first and it starts there)"
                : J("EDITING   ", Selected.Name, J("     (", I(at + 1), " of ", I(all.Count)), J(")   ", Selected.Src.IsSet ? "on " : "not placed yet", Selected.Src.IsSet ? Selected.Src.Label : ""));
            GUILayout.Box(box, GooUI.EditBox, GUILayout.Height(26f), GUILayout.ExpandWidth(true));
            GUI.enabled = all.Count > 1;
            if (GUILayout.Button(C("►", "The goo source after"), GUILayout.Width(26f), GUILayout.Height(26f))) Selected = all[(at + 1) % all.Count];
            GUI.enabled = true;
            if (GUILayout.Button(C("+ New", "A new goo source, on the item or folder selected in the Workspace"), GUILayout.Width(64f), GUILayout.Height(26f)))
            {
                var from = Selected;
                var e = sys.AddEmitter();
                if (e != null) sys.TakeSetup(e, from);
                if (e != null) { Selected = e; e.Src.Set(SelectedObject()); _status = e.Name + " made."; }
            }
            GUI.enabled = Selected != null;
            if (GooUI.Sure("remove", "Remove", "Take this goo source and its goo away", 64f)) { _status = Selected.Name + " removed."; sys.RemoveEmitter(Selected); Selected = null; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private static int KindNow => Selected != null ? Selected.Kind : 0;

        /// <summary>0.10.0: a rain shows no strings; a puddle neither strings nor landing.</summary>
        private static bool PageShown(int i)
        {
            int k = KindNow;
            if (k == 1) return i != 2;
            if (k == 2) return i != 2 && i != 3;
            return true;
        }

        private static string PageLabel(int i)
        {
            int k = KindNow;
            if (i == 1 && k == 1) return "Rain";
            if (i == 1 && k == 2) return "Puddle";
            return Pages[i];
        }

        private void ActionBar(GooSystem sys)
        {
            int sel = Selected != null ? Selected.Id : -1;
            bool em = Selected != null && Selected[Pm.Emitting] > 0.5f;
            GUILayout.BeginHorizontal();
            GUI.enabled = Selected != null;
            if (KindNow == 1)
            {
                if (GUILayout.Button(C(em ? "STOP RAIN" : "RAIN", "Rain on or off (Rain page)"), em ? GooUI.PillOn : GooUI.PillOff, GUILayout.Height(28f))) Selected.P[(int)Pm.Emitting] = em ? 0f : 1f;
                KeyButton("g_Emitting", sel, em ? "Rain on" : "Rain off", em ? 1f : 0f);
            }
            else if (KindNow == 2)
            {
                if (GUILayout.Button(C("CALM", "The ripples die down at once"), GUILayout.Height(28f))) Selected.Calm.Press();
                KeyButton("g_calm", sel, "Calm", null);
            }
            if (KindNow != 0) GUILayout.FlexibleSpace();
            else {
            if (GUILayout.Button(C(em ? "STOP" : "POUR", "Steady flow on or off"), em ? GooUI.PillOn : GooUI.PillOff, GUILayout.Height(28f))) Selected.P[(int)Pm.Emitting] = em ? 0f : 1f;
            KeyButton("g_Emitting", sel, em ? "Pour on" : "Pour off", em ? 1f : 0f);
            if (GUILayout.Button(C("SQUIRT", "A few strong pulses (Shooting page)"), GUILayout.Height(28f))) Selected.Squirt.Press();
            KeyButton("g_squirt", sel, "Squirt", null);
            if (GUILayout.Button(C("BURST", "One big load at once (Shooting page)"), GUILayout.Height(28f))) Selected.Burst.Press();
            KeyButton("g_burst", sel, "Burst", null);
            if (GUILayout.Button(C("FADE BURST", "A burst whose goo vanishes soon and can pass through everything (Shooting page)"), GUILayout.Height(28f))) Selected.FadeBurst.Press();
            KeyButton("g_fburst", sel, "Fade burst", null);
            if (GUILayout.Button(C("STRINGS", "Strings shot from the source to the other end (Strings page)"), GUILayout.Height(28f))) Selected.Between.Press();
            KeyButton("g_between", sel, "Strings", null);
            if (_rect.width >= 760f) FillButton(sel, 28f);
            if (_rect.width >= 680f) BubblesButton(sel, 28f);
            }
            GUI.enabled = true;
            GUILayout.Space(10f);
            if (GUILayout.Button(C(sys.Frozen ? "FROZEN" : "Freeze", "Stop all goo where it is"), sys.Frozen ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(80f), GUILayout.Height(28f))) sys.Frozen = !sys.Frozen;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = Selected != null;
            if (GUILayout.Button(C("Clear this", "Takes away the goo of this source"), GUILayout.Width(100f))) sys.DoClear(Selected);
            GUI.enabled = true;
            if (GUILayout.Button(C("CLEAR ALL", "Takes away all goo (Undo clear brings it back)"), GUILayout.Width(100f))) sys.DoClearAll(true);
            KeyButton("clearall", -1, "Clear all", null);
            GUI.enabled = sys.CanUndo;
            if (GUILayout.Button(C("Undo clear", "Brings back the goo of the last clear"), GUILayout.Width(100f))) sys.Undo();
            GUI.enabled = Selected != null;
            // a narrow window has no room for it in the row above
            if (KindNow == 0 && _rect.width < 760f) FillButton(sel, 0f);
            if (KindNow == 0 && _rect.width < 680f) BubblesButton(sel, 0f);
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            // 0.10.1: how much rain and how hard, at hand on every page (each can be keyed)
            if (KindNow == 1 && Selected != null) Rows(Selected, "Rain power");
        }

        private void FillButton(int sel, float height)
        {
            var c = C("FILL", "Pumps goo into an unseen shape, half a ball or a bottle (Shooting page)");
            if (height > 0f ? GUILayout.Button(c, GUILayout.Height(height)) : GUILayout.Button(c, GUILayout.Width(48f))) Selected.Filling.Press();
            KeyButton("g_fill", sel, "Fill", null);
        }

        private void BubblesButton(int sel, float height)
        {
            var c = C("BUBBLES", "Bubbles that come, push one another and pop (Shooting page)");
            if (height > 0f ? GUILayout.Button(c, GUILayout.Height(height)) : GUILayout.Button(c, GUILayout.Width(80f))) Selected.Foam.Press();
            KeyButton("g_foam", sel, "Make bubbles", null);
        }

        /// <summary>K beside an action: keys it at Timeline's cursor (makes the track if there is none).</summary>
        private void KeyButton(string id, int em, string name, float? state)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && TimelineClock.Installed && (em >= 0 || id == "clearall");
            if (GUILayout.Button(C("K", J("Key ", name, " at Timeline's cursor")), GUILayout.Width(22f), GUILayout.Height(28f))) _status = TimelineKeys.Key(id, em, name, state);
            GUI.enabled = was;
        }

        // ------------------------------------------------------------------ pages

        private void DrawPage(GooSystem sys)
        {
            bool needs = _tab <= 3;
            if (needs && Selected == null)
            {
                GUILayout.Label("Press + New at the top to add a goo source. Select an item or folder in the Workspace first and it starts there.", GooUI.Wrap);
                return;
            }
            switch (_tab)
            {
                case 0: PageSource(Selected); break;
                case 1 when Selected.IsRain:
                    Group(Selected, "Rain", "RAIN", "Drops start at random over an area at the source item, across its axis, and fall along it. With the source on a -Y axis the area lies flat, under the item.");
                    Group(Selected, "Splash", "SPLASH", "Where a drop lands it splashes: a spray off something hard, where it also leaves a wet patch that dries; a crown when it falls into a puddle or goo, where it vanishes. Stays on surfaces turns some drops into goo that may run down. How the drops, splashes and wet patches look (sizes, colours, strength) is on the Look page.\n\nSplash pictures: Raindrop Animations by Michael Dashow (https://mdashow.itch.io/) and Watercolor Splatter by Applesplosion, CC BY 4.0, cut into frames and scaled.");
                    break;
                case 1 when Selected.IsPuddle:
                    Group(Selected, "Puddle", "PUDDLE", "A thin plane of liquid at the source item, across its axis (on a -Y axis it lies flat, the item's up being its up): a puddle with a rounded, uneven edge, a rectangle (lay it over a bath for bath water), or any shape you paint. Its colour and see-through are on the Look page.");
                    Group(Selected, "Waves", "WAVES", "It ripples where goo or rain falls into it (sources with Falls into puddles on, Landing page) and where the bodies on its Surfaces page cross it: the faster they go, the higher the waves, and hard hits splash.");
                    Group(Selected, "Ocean", "OCEAN", "Turns the puddle into a sea: waves that roll in from a direction, whitecaps and foam that thins out into lace, and with Shore a beach on the item's front side, where they break and run up. For a real ocean first make Size X and Size Z big (up to 100 m), then press one of the buttons. Bodies on its Surfaces page get white water round them, and crests splash against them. The waves fit into Timeline's length, so a loop has no seam.");
                    break;
                case 1:
                    Group(Selected, "Pour", "POUR", "A steady flow while POUR is on: how fast, how much and how thick.");
                    Group(Selected, "Squirt", "SQUIRT", "SQUIRT: a few strong pulses, one after the other.");
                    Group(Selected, "Burst", "BURST", "BURST: one big load at once that tears into strings as it flies.");
                    Group(Selected, "Fade burst", "FADE BURST", "FADE BURST: a burst that slowly turns see-through and is gone, and can pass through everything. With Keeps its shape on it is juice: crooked strands that shoot out, fly on and break up, with Spread angle, Unevenness and Duration from BURST above. Off: the same goo as BURST. Keys for it from a movement: Timeline page.");
                    Group(Selected, "Foam", "BUBBLES", "BUBBLES at the top: a batch of clear bubbles that grow, push one another and pop. They gather at the source, or fly off it when Stick to the source is off. Steady keeps them coming. How they look: Look page.");
                    FillFolds(Selected);
                    break;
                case 2:
                    Group(Selected, "Strings", "STRINGS", "How strings stretch, thin out, gather into heads and snap in the air.");
                    Group(Selected, "Between", "BETWEEN", "STRINGS at the top: strings shot from the source to the other end, hanging between them.");
                    Group(Selected, "Bubbles", "BUBBLES IN THE GOO", "Bubbles in the goo, and froth at the rim of a pool. (Bubbles on their own: Shooting page.)");
                    break;
                case 3 when Selected.IsRain:
                    Group(Selected, "Surface", "ON SURFACES", "How the drops that stay hold on, slide and run where they land.");
                    break;
                case 3:
                    Group(Selected, "Surface", "ON SURFACES", "How goo holds on, slides, drips and webs where it lands on a body or an item.");
                    Group(Selected, "Pool", "POOL", "Goo that lands on something flat piles up into a heap and creeps.");
                    break;
                case 4: PageLook(sys); break;
                case 5: PageSurfaces(sys); break;
                case 6: PageTimeline(sys); break;
                default: PageSpeed(sys); break;
            }
        }

        private int _shapeSeen = -9;

        /// <summary>0.23.0: goo pumped into a flat shape.</summary>
        private void FillFolds(Emitter e)
        {
            _foldOf = e; _foldGroup = "Fill";
            if (GooUI.Fold("FILL", "FILL at the top: goo is pumped hard into an unseen shape, as if cut open: it comes in surges, bursts apart at the far end, runs down the curved inside and fills it up. Press again for more. Its colour and shine are on the Look page.", _resetIt ?? (_resetIt = () => ResetButton(_foldOf, _foldGroup))))
            {
                var f = e.Fill;
                // always there, or the window would jump
                string how = !f.Any ? "Empty." : f.Sim.Blocked ? "Full: no more goes in (Opening closed, Stretch 0)." : f.Sim.Shape.Forced ? "Full: the goo keeps the shape from getting smaller." : J(I(Mathf.RoundToInt(100f * f.Sim.Full)), " % full.");
                GUILayout.BeginHorizontal();
                GUILayout.Label(how, GooUI.Dim);
                GUILayout.EndHorizontal();
                Rows(e, "Fill");
            }
            FillShapeFold(e);
            _foldGroup = "Balloon skin";
            if (!GooUI.Fold("BALLOON SKIN", "A see-through skin round the shape of FILL, as if goo is pumped into a balloon: it swells with the goo, hangs from its neck, is thrown forward by each push, and is dented by what it touches. FILL's Pulses and Duration say how often it is pumped.", _resetIt)) return;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Balloon", "Puts the sliders of FILL, FILL SHAPE and this section to a balloon like a teardrop that is pumped up push by push"))) { GooPresets.PutBalloon(e); _status = "Balloon on " + e.Name + ". Press FILL to pump it up."; }
            if (GUILayout.Button(C("No skin", "Switches the skin off, and all that makes it swing, swell and dent"))) { foreach (var p in new[] { Pm.BsOn, Pm.BsSwells, Pm.BsSag, Pm.BsWeight, Pm.BsPush, Pm.BsFollow, Pm.BsBob, Pm.BsHit }) e.P[(int)p] = Params.All[(int)p].Default; _status = "No skin on " + e.Name + "."; }
            GUILayout.EndHorizontal();
            Rows(e, "Balloon skin");
        }

        private void FillShapeFold(Emitter e)
        {
            _foldGroup = "Fill shape";
            if (!GooUI.Fold("FILL SHAPE", "The shape FILL pumps goo into. Its opening is at the source, and it points where the source aims. Every slider can be keyed, and the goo is pushed along. The dotted line shows the shape while this section is open; it is not in screenshots or videos.", _resetIt)) return;
            _shapeSeen = Time.frameCount;
            GUILayout.BeginHorizontal();
            foreach (var n in GooPresets.Shapes.Keys)
                if (GUILayout.Button(C(n, "Puts the sliders below to this shape"))) { GooPresets.PutShape(n, e); _status = "Shape " + n + " on " + e.Name + "."; }
            GUILayout.EndHorizontal();
            Rows(e, "Fill shape");
        }

        /// <summary>The outline of the shape being set, as dots.</summary>
        private void ShapeLine()
        {
            if (Time.frameCount - _shapeSeen > 1 || Selected == null || !Selected.IsGoo || !Selected.Src.Ok) return;
            var cam = GooSystem.SceneCamera();
            if (cam == null) return;
            var f = Selected.Fill;
            f.Face(cam);
            var sh = f.Outline();
            for (int i = 0; i < FillShape.N; i++)
            {
                Vector3 a = cam.WorldToScreenPoint(f.World(sh.P[i])), b = cam.WorldToScreenPoint(f.World(sh.P[i + 1 < FillShape.N ? i + 1 : 0]));
                if (a.z <= 0f || b.z <= 0f) continue;
                bool mouth = i == FillShape.N - 1;
                float len = new Vector2(b.x - a.x, b.y - a.y).magnitude;
                int n = Mathf.Clamp(Mathf.RoundToInt(len / 6f), 1, 40);
                for (int k = 0; k < n; k++)
                {
                    float t = (float)k / n, off = Mathf.Abs(t - 0.5f) * 2f;
                    if (mouth && off < Mathf.Clamp01(Selected[Pm.FsOpen])) continue;      // the hole
                    float x = Mathf.Lerp(a.x, b.x, t), y = Screen.height - Mathf.Lerp(a.y, b.y, t);
                    GUI.color = new Color(0f, 0f, 0f, 0.6f);
                    GUI.DrawTexture(new Rect(x - 1.5f, y - 1.5f, 3f, 3f), Texture2D.whiteTexture);
                    GUI.color = mouth ? new Color(1f, 0.75f, 0.3f, 0.9f) : new Color(1f, 1f, 1f, 0.9f);
                    GUI.DrawTexture(new Rect(x - 0.5f, y - 0.5f, 1f, 1f), Texture2D.whiteTexture);
                }
            }
            GUI.color = Color.white;
        }

        private void PageSource(Emitter e)
        {
            GooUI.Fold("KIND", "Goo, rain (or a shower), or a puddle (or bath water). Each source is one of them.");
            GUILayout.BeginHorizontal();
            for (int k = 0; k < 3; k++)
                if (GUILayout.Button(KindNames[k], e.Kind == k ? GooUI.PillOn : GooUI.PillOff) && e.Kind != k)
                {
                    GooSystem.Instance?.SetKind(e, k);
                    _status = e.Name + " is " + (k == 0 ? "goo" : k == 1 ? "rain" : "a puddle") + " now.";
                }
            GUILayout.EndHorizontal();
            GooUI.Fold("NAME", "What this goo source is called here and in Timeline.");
            e.Name = GUILayout.TextField(e.Name ?? "", GUILayout.Width(220f));
            GooUI.Fold("SOURCE", "Where the goo comes out: an item, folder or bone, and which way of it.");
            PlaceRow(e.Src, "src", e.Id);
            GooUI.Fold("OTHER END", "Where STRINGS run to.");
            PlaceRow(e.Second, "sec", e.Id);
        }

        private static int _selFrame = -1;
        private static ObjectCtrlInfo _selObject, _selCollider;

        /// <summary>What is selected in the Workspace, looked up once a frame.</summary>
        private static void Workspace()
        {
            if (_selFrame == Time.frameCount) return;
            _selFrame = Time.frameCount;
            _selObject = _selCollider = null;
            foreach (var o in StudioAPI.GetSelectedObjects())
            {
                if (_selObject == null && Place.Usable(o)) _selObject = o;
                if (_selCollider == null && MeshFinder.Usable(o)) _selCollider = o;
            }
        }

        private static ObjectCtrlInfo SelectedObject() { Workspace(); return _selObject; }

        private static readonly string[] AxisNames = { "+X", "-X", "+Y", "-Y", "+Z", "-Z" }, KindNames = { "Goo", "Rain / shower", "Puddle / bath" }, DetailNames = { "Fast", "Normal", "Exact" };
        private static readonly int[] Queues = { 2450, 3000, 3100 };

        private void PlaceRow(Place p, string track, int em)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(p.IsSet ? p.Label : "not on anything", p.IsSet && !p.Ok ? GooUI.Warn : GooUI.Head, GUILayout.MinWidth(120f));
            GUILayout.FlexibleSpace();
            GUI.enabled = SelectedObject() != null;
            if (GUILayout.Button(C("Set to selected", "The item, folder or character selected in the Workspace"))) p.Set(SelectedObject());
            GUI.enabled = p.IsSet;
            if (GUILayout.Button(C(AxisNames[Mathf.Clamp(p.Axis, 0, 5)], "Which way of it the goo leaves (click for the next)"), GUILayout.Width(40f))) p.Axis = (p.Axis + 1) % 6;
            if (GUILayout.Button(C("none", "Not on anything"), GUILayout.Width(46f))) p.Set(null);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (!p.IsSet) return;
            p.Offset.x = Slide("Offset X", p.Offset.x, -0.5f, 0.5f, 0, "Moved along its X, m", J(track, "_ox"), em);
            p.Offset.y = Slide("Offset Y", p.Offset.y, -0.5f, 0.5f, 0, "Moved along its Y, m", J(track, "_oy"), em);
            p.Offset.z = Slide("Offset Z", p.Offset.z, -0.5f, 0.5f, 0, "Moved along its Z, m", J(track, "_oz"), em);
            p.Pitch = Slide("Aim up/down", p.Pitch, -180, 180, 0, "Degrees", J(track, "_pitch"), em);
            p.Yaw = Slide("Aim left/right", p.Yaw, -180, 180, 0, "Degrees", J(track, "_yaw"), em);
        }

        /// <summary>The track of a look slider: the selected source's own, or the old one for all goo when there is none.</summary>
        private static string LookId(string field) => Selected != null ? J("gl_", field) : GooInterpolables.LookTrack(field);
        private static int LookEm => Selected != null ? Selected.Id : -1;

        private static readonly GooLook Fresh = new GooLook();       // the defaults, only read

        private void PageLook(GooSystem sys)
        {
            var k = Selected != null ? Selected.Look : sys.Look;
            var d = Fresh;
            if (Selected == null || !Selected.IsRain) GooUI.Fold("DRAWN WITH", "This goo is drawn flat by this plugin's own look, or as a mesh with an item's material (any shader).");
            if (Selected == null) GUILayout.Label("No goo source yet: the look below is for all goo.", GooUI.Wrap);
            else
            {
                var e = Selected;
                if (e.IsPuddle)
                {
                    GooUI.Fold("COLOUR", "The colour of the water, and how clear it is.", ColourOf(e));
                    Rows(e, "Colour");
                    GUILayout.Label("A puddle is drawn with its own water shader: the colour and See-through above, the waves and Refraction on the Puddle page.", GooUI.Wrap);
                    return;
                }
                if (e.IsRain)
                {
                    GooUI.Fold("COLOUR", "The colour of the water, and how clear it is (clearer water is drawn lighter). Each part below can be tinted on top of it.", ColourOf(e));
                    Rows(e, "Colour");
                    Group(e, "Drops look", "DROPS AND TRAILS", "The falling drops and the trails behind them.");
                    Group(e, "Splash look", "SPLASHES", "The splash pictures: a spray off something hard, a crown in a puddle or goo.");
                    Group(e, "Wet look", "WET PATCHES", "The wet patches drops leave on something hard. Darkening and Wet colour change what they lie on; white = only darker.");
                    GooUI.Fold("DROPS THAT STAY", "The look of the drops that stay as goo (Stays on surfaces, Rain page): drawn flat by this plugin's own look, or as a mesh with an item's material (any shader).");
                }
                bool own = e[Pm.Material] > 0.5f;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Built-in 2D", own ? GooUI.PillOff : GooUI.PillOn)) e.P[(int)Pm.Material] = 0f;
                if (GUILayout.Button("Material of an item (any shader)", own ? GooUI.PillOn : GooUI.PillOff)) e.P[(int)Pm.Material] = 1f;
                GUILayout.EndHorizontal();
                if (own)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Item: " + (e.Shader.IsSet ? Place.NameOf(e.Shader.Key) : "none"), GooUI.Head);
                    GUILayout.FlexibleSpace();
                    GUI.enabled = SelectedObject() is OCIItem;
                    if (GUILayout.Button("Set to selected item")) e.Shader.Set(SelectedObject());
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                    var mat = e.Shader.Current();
                    if (mat != null) GUILayout.Label("Material " + mat.name + ", shader " + mat.shader.name, GooUI.Dim);
                    else GUILayout.Label(e.Shader.Problem + ": drawn built-in for now", GooUI.Warn);
                    var names = e.Shader.Names();
                    if (names.Count > 1)
                        foreach (var n in names)
                            if (GUILayout.Button(n, e.Shader.MaterialName == n ? GooUI.PillOn : GooUI.PillOff)) e.Shader.MaterialName = n;
                    GUILayout.Label("Change its shader, colours and textures in MaterialEditor on that item; the goo follows at once. The item can be hidden. A see-through shader does not thin out the tails by itself, and 3D / 360 captures see a shape made for the main view.", GooUI.Wrap);
                    Rows(e, "Shader");
                    GUILayout.Label(sys.MeshTris + " triangles, " + sys.MsMesh.ToString("F1") + " ms", GooUI.Dim);
                    if (sys.MeshFull) GUILayout.Label("This goo is more than one mesh can hold in KK (65,000 corners): some of it is left out. Lower its Mesh detail.", GooUI.Warn);
                }
                else if (!e.IsRain)
                {
                    GooUI.Fold("COLOUR", "The colour of this goo, and how clear its thin parts are.", ColourOf(e));
                    Rows(e, "Colour");
                }
                if (e.IsGoo) Group(e, "Foam look", "BUBBLES", "The bubbles of the BUBBLES button. They have this source's colour, and its Opacity. Clear and drawn by default; Use the goo's shader makes each a ball that looks like this goo (the look on this page, or its item's material).");
                if (own) return;
                if (sys.Emitters.Count > 1)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("The look below is this source's own.", GooUI.Dim);
                    GUILayout.FlexibleSpace();
                    if (GooUI.Sure("look/all", "Copy to all sources", "Every other goo source gets this look (not its colour)", 130f))
                    {
                        foreach (var o in sys.Emitters) if (o != e) o.Look.CopyFrom(e.Look);
                        _status = "Every source has " + e.Name + "'s look now.";
                    }
                    GUILayout.EndHorizontal();
                }
            }
            if (GooUI.Fold("OPACITY", "How see-through the thick and thin parts and the edges are.", LookReset1))
            {
                k.Opacity = Slide("Opacity", k.Opacity, 0, 1, d.Opacity, "All of the goo", LookId("Opacity"), LookEm);
                k.AlphaHead = Slide("Thick opacity", k.AlphaHead, 0, 1, d.AlphaHead, "Heads and thick parts", LookId("AlphaHead"), LookEm);
                k.AlphaTail = Slide("Thin opacity", k.AlphaTail, 0, 1, d.AlphaTail, "Thin strings and tails", LookId("AlphaTail"), LookEm);
                k.Fresnel = Slide("Edge opacity", k.Fresnel, 0, 1, d.Fresnel, "How much more solid the edges look", LookId("Fresnel"), LookEm);
            }
            if (GooUI.Fold("SHADING", "Light and shade on the goo, its highlights, and how much the scene's light colours it.", LookReset2))
            {
                k.Shade = Slide("Shading", k.Shade, 0, 1, d.Shade, "", LookId("Shade"), LookEm);
                k.DepthRelief = Slide("Pile shading", k.DepthRelief, 0, 2, d.DepthRelief, "Shade where goo lies on goo", LookId("DepthRelief"), LookEm);
                k.Spec = Slide("Highlights", k.Spec, 0, 1, d.Spec, "", LookId("Spec"), LookEm);
                k.SpecSize = Slide("Highlight size", k.SpecSize, 0.005f, 0.2f, d.SpecSize, "", LookId("SpecSize"), LookEm);
                k.Relief = Slide("Relief", k.Relief, 0, 30, d.Relief, "How round the goo looks", LookId("Relief"), LookEm);
                k.Light = Slide("Scene light", k.Light, 0, 1, d.Light, "How much the scene's light colours the goo", LookId("Light"), LookEm);
            }
            if (GooUI.Fold("CLEAR LIQUID", "For juice and other clear liquid, as it is drawn: hardly any fill, a bright line along its edge, big hard glints where it is thick, and a faint glow round it. The shader preset Love juice sets it all; everything at 0 = off.", LookReset3))
            {
                k.Clarity = Slide("Clear inside", k.Clarity, 0, 1, d.Clarity, "How much the fill goes, so that the skin behind shows; rim and glints stay", LookId("Clarity"), LookEm);
                k.Rim = Slide("Bright rim", k.Rim, 0, 1, d.Rim, "A bright line just inside the edge, brighter towards the light. Thin strands are all rim", LookId("Rim"), LookEm);
                k.RimWidth = Slide("Rim width", k.RimWidth, 0.5f, 8, d.RimWidth, "Pixels, in a picture 960 high", LookId("RimWidth"), LookEm);
                k.Glint = Slide("Glints", k.Glint, 0, 1, d.Glint, "Big hard highlights on drops and thick strands", LookId("Glint"), LookEm);
                k.GlintSize = Slide("Glint size", k.GlintSize, 0.02f, 0.5f, d.GlintSize, "", LookId("GlintSize"), LookEm);
                k.Shine = Slide("Shine on thin goo", k.Shine, 0, 1, d.Shine, "A hard white light along the middle of a FADE BURST's strands and dashes, however thin they are", LookId("Shine"), LookEm);
                k.Glow = Slide("Glow", k.Glow, 0, 1, d.Glow, "A faint halo round it", LookId("Glow"), LookEm);
                k.GlowWidth = Slide("Glow width", k.GlowWidth, 1, 30, d.GlowWidth, "Pixels, in a picture 960 high", LookId("GlowWidth"), LookEm, null, 0.5f, 100f);
                k.Contour = Slide("Contour", k.Contour, 0, 1, d.Contour, "A soft dark line just outside the bright one: without it clear liquid is hard to see on pale skin. It has the outline's colour", LookId("Contour"), LookEm);
            }
            if (GooUI.Fold("OUTLINE AND EDGES", "A line round the goo, and how soft its edge is.", LookReset4))
            {
                k.LineAlpha = Slide("Outline", k.LineAlpha, 0, 1, d.LineAlpha, "", LookId("LineAlpha"), LookEm);
                k.LineWidth = Slide("Outline width", k.LineWidth, 0.5f, 6, d.LineWidth, "Pixels", LookId("LineWidth"), LookEm);
                k.EdgeSoft = Slide("Edge softness", k.EdgeSoft, 0, 0.9f, d.EdgeSoft, "", LookId("EdgeSoft"), LookEm);
            }
            if (GooUI.Fold("SHAPE", "How fat the goo is drawn and what melts together on screen.", LookReset5))
            {
                k.Iso = 1f - FatSlide(1f - k.Iso, 1f - d.Iso);
                k.MergeRange = Slide("Merge depth", k.MergeRange, 0.002f, 0.1f, d.MergeRange, "Goo further apart in depth than this does not melt together on screen", LookId("MergeRange"), LookEm);
                k.Bias = Slide("Surface overlap", k.Bias, 0, 0.02f, d.Bias, "How far goo is drawn in front of what it lies on", LookId("Bias"), LookEm);
            }
            DrawOrder(k);
        }

        /// <summary>0.7.0: the render queue the goo is sorted at, like MaterialEditor's; Last = after everything see-through.</summary>
        private void DrawOrder(GooLook k)
        {
            if (!GooUI.Fold("DRAW ORDER", "When the goo is drawn among see-through things (glass, see-through clothes, hair tips, effects): Last puts it over all of them; a render queue sorts it with them, by queue and then by distance.", LookReset6)) return;
            var sys = GooSystem.Instance;
            if (sys != null && sys.Draw.Ok && !sys.Draw.CanPlace) GUILayout.Label("The shader for render queues did not load: this goo is drawn last.", GooUI.Warn);
            bool last = k.Queue < 0f;
            const string tip = "Render queue, as in MaterialEditor: 2000 solid things, 2450 cut-out things (most hair), 3000 see-through things; drawn in this order, the same queue furthest first. Last: after everything (how this plugin drew before 0.7.0). Not keyable in Timeline.";
            GUILayout.BeginHorizontal();
            GUILayout.Label(C("Render queue", tip), last ? GUI.skin.label : GooUI.Changed, GUILayout.Width(150f));
            if (GUILayout.Button(C("Last", "After everything see-through (as before)"), last ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(44f))) k.Queue = -1f;
            foreach (int q in Queues)
                if (GUILayout.Button(I(q), Mathf.RoundToInt(k.Queue) == q ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(44f))) k.Queue = q;
            GUILayout.FlexibleSpace();
            float t = GooUI.Number("queue", last ? 3000f : k.Queue, 1000f, 5000f, "F0");
            if (!last && Mathf.Round(t) != k.Queue) k.Queue = Mathf.Round(t);
            else if (last && t != 3000f) k.Queue = Mathf.Round(t);
            GUI.enabled = !last;
            if (GUILayout.Button(C("R", "Back to Last"), GUILayout.Width(22f))) k.Queue = -1f;
            GUI.enabled = true;
            bool help = GooUI.HelpButton("queue", tip);
            GUILayout.EndHorizontal();
            if (help) GUILayout.Label(tip, GooUI.Wrap);
            // a character's hidden shadow mesh is at 2000 and its body at 2350: at 2000 or lower the goo can go black
            // (with "Hide what's behind it") or vanish under the body (without)
            if (!last && k.Queue <= 2000f) GUILayout.Label("At 2000 or lower the goo is drawn before characters: it can show black or be hidden by the body. 2001 or more is safe.", GooUI.Warn);
            GUI.enabled = !last;
            bool wd = GUILayout.Toggle(k.WriteDepth > 0.5f, C(" Hide what's behind it", "Solid goo hides things drawn after it that are behind it (thin see-through tails do not)"));
            k.WriteDepth = wd ? 1f : 0f;
            GUI.enabled = true;
        }

        private System.Action _lr1, _lr2, _lr3, _lr4, _lr5, _lr6;
        private System.Action LookReset1 => _lr1 ?? (_lr1 = () => LookReset("opacity", "Opacity", "AlphaHead", "AlphaTail", "Fresnel"));
        private System.Action LookReset2 => _lr2 ?? (_lr2 = () => LookReset("shading", "Shade", "DepthRelief", "Spec", "SpecSize", "Relief", "Light"));
        private System.Action LookReset3 => _lr3 ?? (_lr3 = () => LookReset("clear", "Clarity", "Rim", "RimWidth", "Glint", "GlintSize", "Glow", "GlowWidth", "Contour", "Shine"));
        private System.Action LookReset4 => _lr4 ?? (_lr4 = () => LookReset("outline", "LineAlpha", "LineWidth", "EdgeSoft"));
        private System.Action LookReset5 => _lr5 ?? (_lr5 = () => LookReset("shape", "Iso", "MergeRange", "Bias"));
        private System.Action LookReset6 => _lr6 ?? (_lr6 = () => LookReset("order", "Queue", "WriteDepth"));

        /// <summary>Reset beside a look section: those fields back to how a new look has them.</summary>
        private void LookReset(string key, params string[] fields)
        {
            if (!GooUI.Sure(J("look/", key), "Reset", "Put this section back to its defaults (this source)", 56f)) return;
            var d = new GooLook();
            var k = Selected != null ? Selected.Look : GooSystem.Instance.Look;
            foreach (var f in fields)
            {
                var fi = typeof(GooLook).GetField(f);
                if (fi != null) fi.SetValue(k, fi.GetValue(d));
            }
            _status = "Look section put back to its defaults.";
        }

        /// <summary>Fatness is the look's Iso turned round: its track keys Iso, its K keys what is shown turned back.</summary>
        private float FatSlide(float fat, float def)
        {
            const string tip = "How fat the goo is drawn round its blobs";
            GUILayout.BeginHorizontal();
            bool changed = Mathf.Abs(fat - def) > 1e-5f;
            GUILayout.Label(C("Fatness", tip), changed ? GooUI.Changed : GUI.skin.label, GUILayout.Width(150f));
            float n = GUILayout.HorizontalSlider(fat, 0.2f, 0.92f, GUILayout.ExpandWidth(true));
            float t = GooUI.Number("fatness", fat, 0.03f, 0.98f, "F2");
            if (t != fat) n = t;
            GUI.enabled = changed;
            if (GUILayout.Button(C("R", J("Back to ", N(def, "0.##"))), GUILayout.Width(22f))) n = def;
            GUI.enabled = true;
            TlButtons(LookId("Iso"), LookEm, "Fatness", 1f - n, true);
            bool open = GooUI.HelpButton("fatness", tip);
            GUILayout.EndHorizontal();
            if (open) GUILayout.Label(tip, GooUI.Wrap);
            return n;
        }

        private readonly MeshScan _scan = new MeshScan();

        internal MeshScan Scan => _scan;

        private static ObjectCtrlInfo SelectedCollider() { Workspace(); return _selCollider; }

        private void PageSurfaces(GooSystem sys)
        {
            var e = Selected;
            var keys = sys.SurfacesOf(e);
            var picked = sys.PickedOf(e);
            if (SurfaceLog != null) SurfaceLog.Add(Time.frameCount + " " + Event.current.type + " src=" + (e != null ? e.Name : "-") + " keys=" + string.Join(",", keys.Select(x => x.ToString()).ToArray()) + " scroll=" + _scroll.y.ToString("0") + " h=" + _rect.height.ToString("0") + " fixed=" + _fixed.ToString("0") + " content=" + _content.ToString("0") + " next=" + _contentNext.ToString("0"));
            if (e != null && e.IsPuddle)
                GUILayout.Label("What makes " + e.Name + " ripple: the bodies and items added here, where they cross its surface. Nothing else stirs it, except goo and rain that fall into it. Planes and the floor do nothing for a puddle.", GooUI.Wrap);
            bool pud = e != null && e.IsPuddle;
            if (e != null && sys.Emitters.Count > 1 && !pud)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(J("What ", e.Name, "'s goo lands on; each source has its own."), GooUI.Dim);
                GUILayout.FlexibleSpace();
                if (GooUI.Sure("surf/all", "Copy to all sources", "Every other goo source lands on the same things, floor and planes", 130f))
                {
                    foreach (var o in sys.Emitters)
                        if (o != e) { o.TakeSurfaces(e.Surfaces, e.Picked, e.Outside); o.FloorOn = e.FloorOn; o.UsePlanes = e.UsePlanes; }
                    sys.RefreshSurfaces();
                    _status = "Every source lands where " + e.Name + " does now.";
                }
                GUILayout.EndHorizontal();
            }
            if (!pud) {
            GooUI.Fold("PLANES AND FLOOR", "Flat things goo lands on without a mesh.");
            bool planes = e != null ? e.UsePlanes : sys.UsePlanes, floor = e != null ? e.FloorOn : sys.FloorOn;
            bool np = GUILayout.Toggle(planes, PlaneBridge.Available ? " Plane Collider planes" : " Plane Collider planes (plugin not installed)");
            bool nf = GUILayout.Toggle(floor, " Floor");
            if (np != planes || nf != floor)
            {
                if (e != null) { e.UsePlanes = np; e.FloorOn = nf; } else { sys.UsePlanes = np; sys.FloorOn = nf; }
                sys.RefreshSurfaces();
            }
            if (nf) sys.FloorY = Slide("Floor height", sys.FloorY, -3, 3, 0, "Metres (the same for all goo)", "floory", -1);
            }

            if (pud) GooUI.Fold("WHAT MAKES IT RIPPLE", "Characters (body and clothes) and items that stir it where they cross its surface. Add what is selected, or scan to pick single meshes.");
            else GooUI.Fold("WHAT GOO LANDS ON", "Characters (body and clothes) and items. Add what is selected, or scan to pick single meshes.");
            GUILayout.BeginHorizontal();
            GUI.enabled = SelectedCollider() != null;
            if (GUILayout.Button(C("Add selected", "All of an item; body and clothes of a character")))
                foreach (var o in StudioAPI.GetSelectedObjects().Where(MeshFinder.Usable)) sys.AddSurface(Place.KeyOf(o), null, e);
            if (GUILayout.Button(C("Scan selected", "List the meshes of what is selected, to tick them one by one"))) _scan.Selected(sys);
            GUI.enabled = true;
            if (GUILayout.Button(C("Scan whole scene", "List the meshes of the whole scene"))) _scan.Scene(sys);
            GUILayout.EndHorizontal();
            if (_scan.Any)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("All", GUILayout.Width(40))) _scan.TickAll(true);
                if (GUILayout.Button("None", GUILayout.Width(50))) _scan.TickAll(false);
                if (GUILayout.Button("Add ticked", GUILayout.Width(90))) _status = _scan.Add(sys);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(C("Close list", "Close the scanned list"), GUILayout.Width(80))) _scan.Close();
                GUILayout.EndHorizontal();
                _scan.Draw(GooUI.PillOn, GooUI.Dim, GooUI.Warn);
            }
            if (keys.Count == 0) GUILayout.Label("Nothing added yet.", GooUI.Dim);
            int drop = -1, flip = -1;
            foreach (int k in keys)
            {
                GUILayout.BeginHorizontal();
                HashSet<string> pick;
                GUILayout.Label(Place.NameOf(k), GooUI.Head, GUILayout.Width(180f));
                GUILayout.Label(MeshScan.Say(picked.TryGetValue(k, out pick) ? pick : null, Place.Lookup(k) is OCIChar), GooUI.Dim);
                GUILayout.FlexibleSpace();
                if (!pud)
                {
                    bool only = sys.OutsideOf(e).Contains(k);
                    if (GUILayout.Button(C("Outside only", only ? "On: goo from inside it flies out through the wall and lands only when it comes from outside. Click: it catches goo from both sides again" : "Off: it catches goo from both sides. Click: goo from inside it flies out through the wall and lands only when it comes from outside. The outside is the side the game draws"), only ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(104f))) flip = k;
                }
                if (GUILayout.Button(C("x", "Goo no longer lands on it"), GUILayout.Width(24))) drop = k;
                GUILayout.EndHorizontal();
            }
            if (flip >= 0) sys.SetOutside(flip, !sys.OutsideOf(e).Contains(flip), e);
            if (drop >= 0) sys.RemoveSurface(drop, e);
            if (sys.Strands.Skin.Meshes.Count > 400) GUILayout.Label(sys.Strands.Skin.Meshes.Count + " meshes: each one costs a little time every frame, also where there is no goo.", GooUI.Warn);

            // a puddle is not painted, and has no two-point strings
            if (pud) return;
            GooUI.Fold("PAINT", "Paint goo by hand onto what goo lands on and the floor, or a puddle onto something flat, with the left mouse button.");
            Paint.On = GUILayout.Toggle(Paint.On, " Paint with the left mouse button");
            if (Paint.On) GUILayout.Label("Camera: hold Ctrl and drag, or drag beside the body, or use the right and middle buttons. " + (Paint.Kind == 5 ? "It may be moved between the two clicks." : "The wheel over the body sets the size."), GooUI.Dim);
            GUILayout.BeginHorizontal();
            string[] kinds = { "Splat", "Drip line", "Strand", "Smear", "Erase", "Two points" };
            string[] tips = { "A splat with a web where you click", "A line of drops as you drag", "A thin strand as you drag", "A thin streak as you drag, like a smear of blood", "Takes goo away where you drag",
                              "Strings between two places: click one, then the other. They snap when the two move apart and form again when they come together (see TWO-POINT STRINGS below)" };
            for (int i = 0; i < kinds.Length; i++) if (GUILayout.Button(C(kinds[i], tips[i]), Paint.Kind == i ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = i;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Juice strand", "A crooked strand of juice as you drag, ending in a drop where you let go"), Paint.Kind == 6 ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = 6;
            if (GUILayout.Button(C("Juice around", "One click: strands of juice outwards over the skin, all round the place you click"), Paint.Kind == 7 ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = 7;
            if (GUILayout.Button(C("Puddle", "Real water in any shape you draw, on the floor or another flat place: it ripples and splashes. The first stroke makes a new puddle source on a folder of its own"), Paint.Kind == 8 ? GooUI.PillOn : GooUI.PillOff)) Paint.Kind = 8;
            GUILayout.FlexibleSpace();
            if (e != null && GUILayout.Button(C("Give this source the Love juice look", J("Paint is drawn with its source's look: sets the colour and look of ", e.Name, " to the shader preset Love juice. White goo wants a source of its own"))))
            {
                GooPresets.PutLook("Love juice", e, e.Look);
                _status = e.Name + " has the Love juice look now.";
            }
            GUILayout.EndHorizontal();
            if (Paint.Kind == 6 || Paint.Kind == 7) GUILayout.Label("Juice hangs on where it is drawn and follows the skin. It is drawn with this source's look, so keep white goo in another source (+ New).", GooUI.Dim);
            if (Paint.Kind == 8) GUILayout.Label("Draw on the floor or something flat. The first stroke makes a new puddle and opens its Puddle page, where you paint on, rub out and set its depth.", GooUI.Dim);
            if (Paint.Kind == 5) GUILayout.Label(Paint.HasFirst ? "Now click the other place (short right click: start again)." : "Click the first place, e.g. the upper lip.", GooUI.Warn);
            if (Paint.Kind == 5) NewPairs();
            else Paint.Size = Slide("Size", Paint.Size, 0.2f, 4, 1, "How big a stroke is");
            if (Paint.Kind == 7)
            {
                Paint.Around = Mathf.RoundToInt(Slide("Juice strands", Paint.Around, 1, 30, 9, "How many strands a click makes", null, -1, "F0", 1f, 200f));
                Paint.Reach = Slide("Juice reach", Paint.Reach, 0.01f, 0.2f, 0.045f, "How long they are, m (times Size)", null, -1, null, 0.003f, 1f);
            }
            if (Paint.Kind == 6 || Paint.Kind == 7) Paint.Crook = Slide("Juice crooked", Paint.Crook, 0, 1.5f, 0.5f, "How bent the strands are; 0 = as you draw them", null, -1, null, 0f, 4f);
            if (Paint.Kind == 6 || Paint.Kind == 7) Paint.Uneven = Slide("Juice uneven", Paint.Uneven, 0, 1, 0.7f, "How much the strands swell into bellies and thin into necks along their way; 0 = the same all along", null, -1, null, 0f, 1f);
            if (Paint.Kind == 4) Paint.EraseOwn = GUILayout.Toggle(Paint.EraseOwn, C(" Only this source", "Off: the eraser takes all goo; on: only the goo of the selected source"));
            sys.ProtectPaint = GUILayout.Toggle(sys.ProtectPaint, " Clear leaves painted goo");
            GUILayout.BeginHorizontal();
            bool could = GUI.enabled;
            GUI.enabled = could && sys.Strokes.Count > 0;
            if (GUILayout.Button(C(sys.Strokes.Count > 0 ? J("Undo stroke (", I(sys.Strokes.Count), ")") : "Undo stroke", "Takes back what the brush did last, or puts back what it erased; the last 20 strokes. Ctrl+Z does the same while the brush is on"), GUILayout.Width(150f))) UndoStroke(sys);
            GUI.enabled = could;
            if (GUILayout.Button("Clear painted goo too")) sys.ClearEverything();
            GUILayout.EndHorizontal();
            if (e != null && e.IsGoo) Group(e, "Juice", "QUIVER", "Lets drawn juice and a fade burst that keeps its shape waver a little, only in the picture: they stay where they are.");
            Pairs(sys, e);
        }

        private const string StillTip = "On: a string is a curve between its two ends and nothing pushes it: set below how far it hangs and whether it swings. It still thins, snaps and forms again. It goes straight through whatever is between its ends. Off: goo with weight, flung about when the body moves";
        private const string BendTip = "How far the middle hangs down, times the way between the two ends: 0 = straight, 0.1 = 1 cm on a string of 10 cm. All of it when the string is level, less when it slants, none when it is upright";
        private const string SwingTip = "How much the middle trails behind when the body moves, and swings back: 0 = it goes with the body as if it were stiff";

        /// <summary>What the next two-point string starts with.</summary>
        private void NewPairs()
        {
            Paint.PairStill = GUILayout.Toggle(Paint.PairStill, C(" New strings without physics (they keep their shape)", StillTip));
            if (Paint.PairStill)
            {
                Paint.PairBend = Slide("Bends down", Paint.PairBend, 0f, 0.5f, 0.1f, BendTip, null, -1, null, 0f, 3f);
                Paint.PairSwing = Slide("Swings", Paint.PairSwing, 0f, 1f, 0f, SwingTip, null, -1, null, 0f, 3f);
            }
            KeepPairs();
        }

        /// <summary>The next strings start as last set, also after Studio was closed.</summary>
        private void KeepPairs()
        {
            if (Input.GetMouseButton(0)) return;
            if (GooPlugin.PairStill.Value != Paint.PairStill) GooPlugin.PairStill.Value = Paint.PairStill;
            if (GooPlugin.PairBend.Value != Paint.PairBend) GooPlugin.PairBend.Value = Paint.PairBend;
            if (GooPlugin.PairSwing.Value != Paint.PairSwing) GooPlugin.PairSwing.Value = Paint.PairSwing;
        }

        private void Pairs(GooSystem sys, Emitter e)
        {
            if (Paint.Made != null) { SelectedPair = Paint.Made; Paint.Made = null; _status = SelectedPair.Name + " made."; }
            GooUI.Fold("TWO-POINT STRINGS", "Strings between two places that come together and part, like saliva between lips. Paint with 'Two points': click one place, then the other. A string thins as the two places move apart and snaps at 'Snaps at'; its halves pull back into beads. New strings form when the two come closer than 'Forms at'.");
            if (e == null) { GUILayout.Label("Pick a source first: the strings are of its goo.", GooUI.Dim); return; }
            var mine = sys.Pairs.Of(e);
            if (SelectedPair != null && !sys.Pairs.List.Contains(SelectedPair)) SelectedPair = null;
            if (mine.Count == 0) { GUILayout.Label("None for " + e.Name + " yet.", GooUI.Dim); return; }
            foreach (var p in mine)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(C(p.Name, "Open this one"), p == SelectedPair ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(120f))) SelectedPair = p;
                string now = p.Dist < 0f ? "an end is missing (is what it was put on there?)" : (p.Joined > 0 ? "joined " + p.Joined + "/" + p.Strings : "snapped") + ", " + GooUI.F(p.Dist * 100f, "0.0") + " cm apart" + (p.On ? "" : ", off");
                GUILayout.Label(now, GooUI.Dim);
                GUILayout.EndHorizontal();
            }
            var q = SelectedPair;
            if (q == null || q.Em != e) return;
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(150f));
            q.Name = GUILayout.TextField(q.Name, GUILayout.Width(140f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool on = GUILayout.Toggle(q.On, C(" On", "Off: its strings snap and no new ones form"), GUILayout.Width(150f));
            if (on != q.On) { q.On = on; if (on) q.JoinAll = true; }
            GUILayout.FlexibleSpace();
            TlButtons("pr_on", q.Id, J(q.Name, " on"), q.On ? 1f : 0f, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            q.Through = GUILayout.Toggle(q.Through, C(" Pass through surfaces", "On: the strings and the beads left when they snap never land on anything; they hang through it. The two ends stay where they were put either way"), GUILayout.Width(190f));
            GUILayout.FlexibleSpace();
            TlButtons("pr_through", q.Id, J(q.Name, " pass through"), q.Through ? 1f : 0f, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool still = GUILayout.Toggle(q.Still, C(" No physics (keeps its shape)", StillTip), GUILayout.Width(210f));
            if (still != q.Still) { q.Still = Paint.PairStill = still; if (still) { Paint.PairBend = q.Bend; Paint.PairSwing = q.Swing; } KeepPairs(); }
            GUILayout.FlexibleSpace();
            TlButtons("pr_still", q.Id, J(q.Name, " no physics"), q.Still ? 1f : 0f, false);
            GUILayout.EndHorizontal();
            if (q.Still)
            {
                float bend = Slide("Bends down", q.Bend, 0f, 0.5f, 0.1f, BendTip, "pr_bend", q.Id, null, 0f, 3f), swing = Slide("Swings", q.Swing, 0f, 1f, 0f, SwingTip, "pr_swing", q.Id, null, 0f, 3f);
                // as last set by hand (a Timeline key moves the slider without that)
                if (bend != q.Bend) q.Bend = Paint.PairBend = bend;
                if (swing != q.Swing) q.Swing = Paint.PairSwing = swing;
                KeepPairs();
            }
            q.Strings = Mathf.RoundToInt(Slide("Strings", q.Strings, 1, GooPair.Most, 3, "How many strings run between the two places. They spread a little around each place and snap one after another", "pr_strings", q.Id, "F0", 1f, GooPair.Most));
            q.SnapsAt = Slide("Snaps at (cm)", q.SnapsAt * 100f, 0.5f, 30f, 5f, "How far apart the two places get before the strings snap: one after another, between 0.8 and 1.2 times this", "pr_snaps", q.Id) / 100f;
            q.FormsAt = Slide("Forms at (cm)", q.FormsAt * 100f, 0.1f, 5f, 1f, "New strings form when the two places come closer than this (at most 0.75 of Snaps at, or they would snap again at once)", "pr_forms", q.Id) / 100f;
            q.Thick = Slide("Thickness", q.Thick, 0.1f, 3f, 0.5f, "How thick the strings are, times the source's thickness (Physics page). They thin as they stretch", "pr_thick", q.Id);
            q.Spread = Slide("Spread (cm)", q.Spread * 100f, 0f, 6f, 1.2f, "How wide the row of strings is, along the gap between the two places (along the lips). Changing it puts the strings again", "pr_spread", q.Id) / 100f;
            if (q.FormsAt > 0.75f * q.SnapsAt) GUILayout.Label("Forms at is more than 0.75 of Snaps at: strings form at " + GooUI.F(75f * q.SnapsAt, "0.0") + " cm.", GooUI.Dim);
            GUILayout.Label("Snapped " + q.Snaps + " times" + (q.LastSnap > 0f ? ", last at " + GooUI.F(q.LastSnap * 100f, "0.0") + " cm" : "") + ".", GooUI.Dim);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Join now", "Every string forms now, if the two places are closer than where it would snap"))) q.JoinAll = true;
            if (GUILayout.Button(C("Snap now", "Every string snaps now; new ones form when the two places come close again"))) q.SnapAll = true;
            if (GooUI.Sure(J("pair/del/", I(q.Id)), "Remove", "Removes this pair, its strings and the goo at its ends", 80f)) { sys.Pairs.Remove(sys, q); SelectedPair = null; _status = "Removed " + q.Name + "."; }
            GUILayout.EndHorizontal();
        }

        private void TriggerRow(string name, Trigger t, string id, int em, string tip)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(C(name, tip), GUILayout.Width(150f));
            bool was = GUI.enabled;
            GUI.enabled = TimelineClock.Installed;
            if (GUILayout.Button(C("key here", J("Puts ", name, " into Timeline at its cursor")), GUILayout.Width(74f))) _status = TimelineKeys.Key(id, em, name, null);
            GUI.enabled = was;
            if (GUILayout.Button(C(t.Value > 0.5f ? "TL KEY 1" : "TL KEY 0", J("The value of '", name, "' to key in Timeline")), t.Value > 0.5f ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(74f)))
                t.Value = t.Value > 0.5f ? 0f : 1f;
            if (GUILayout.Button(C("now", "Do it now"), GUILayout.Width(50f))) t.Press();
            GUILayout.EndHorizontal();
        }

        private void PageTimeline(GooSystem sys)
        {
            GooUI.Fold("TRIGGERS", "\"key here\" puts a key at Timeline's cursor and makes the track if there is none. A trigger fires once when its value goes from 0 to 1, and again in every loop.");
            TriggerRow("Clear all", sys.ClearAll, "clearall", -1, "Takes away all goo");
            if (Selected != null && Selected.IsGoo)
            {
                TriggerRow("Squirt", Selected.Squirt, "g_squirt", Selected.Id, "A few strong pulses");
                TriggerRow("Burst", Selected.Burst, "g_burst", Selected.Id, "One big load at once");
                TriggerRow("Fade burst", Selected.FadeBurst, "g_fburst", Selected.Id, "A burst that vanishes soon");
                TriggerRow("Make bubbles", Selected.Foam, "g_foam", Selected.Id, "A batch of bubbles that pop");
                TriggerRow("Fill", Selected.Filling, "g_fill", Selected.Id, "Goo pumped into the flat shape");
                TriggerRow("Strings between", Selected.Between, "g_between", Selected.Id, "Strings shot to the other end");
                TriggerRow("Clear this", Selected.Clear, "g_clear", Selected.Id, "Takes away this source's goo");
            }

            if (TimelineClock.Installed && Selected != null && Selected.IsGoo) StrokeRows(Selected);

            GooUI.Fold("LOOPS AND SPEED", "What happens when Timeline loops, and how fast goo runs.");
            if (Selected != null && Selected.IsGoo)
            {
                var c = Selected;
                if (sys.Emitters.Count > 1) GUILayout.Label(J("Clearing of ", c.Name, "; each source has its own."), GooUI.Dim);
                c.ClearAtLoop = GUILayout.Toggle(c.ClearAtLoop, " Clear at loop start (off = goo carries over)");
                c.ClearFade = Slide("Clear fades over", c.ClearFade, 0, 3, 0, "Seconds a clear takes to fade this goo out", "g_clearfade", c.Id);
            }
            else
            {
                sys.ClearAtLoop = GUILayout.Toggle(sys.ClearAtLoop, " Clear at loop start (off = goo carries over)");
                sys.ClearFade = Slide("Clear fades over", sys.ClearFade, 0, 3, 0, "Seconds a clear takes to fade the goo out", "clearfade", -1);
            }
            sys.SimSpeed = Slide("Goo speed", sys.SimSpeed, 0, 2, 1, "1 = natural speed", "simspeed", -1, null, 0f, 10f);
            sys.FollowScale = GUILayout.Toggle(sys.FollowScale, " Timescale also speeds up goo (off = goo keeps its speed)");
            // Timescale can be keyed, so the line is always there
            LiveUI.LiveRow.Text(Mathf.Abs(Time.timeScale - 1f) <= 0.005f ? "Timescale is 1: goo and animation run at natural speed." : sys.FollowScale ? "Timescale is " + Time.timeScale.ToString("0.##") + ": goo and animation run " + Time.timeScale.ToString("0.##") + " times as fast." : "Timescale is " + Time.timeScale.ToString("0.##") + " for the animation; goo keeps its natural speed.", GooUI.Dim);
            float dur = TimelineClock.Duration;
            if (TimelineClock.Installed && dur > 0f)
            {
                var e = sys.Emitters.FirstOrDefault(x => !x.ClearAtLoop && !(x.IsGoo && x.Keep > 0f) && x[Pm.Lifetime] > dur * 3f);
                if (e != null) GUILayout.Label(e.Name + " lives " + e[Pm.Lifetime].ToString("F0") + " s in a " + dur.ToString("F1") + " s loop: goo piles up from loop to loop, so the loop cannot be seamless. Lower Lifetime, turn on Clear at loop start, key Clear all, or let the pile keep its size (RECORD, below).", GooUI.Warn);
            }

            if (TimelineClock.Installed)
            {
                GooUI.Fold("TIMELINE LIST", "Beside each slider: R puts it back, O picks it so that Timeline's list offers it, K keys its value at Timeline's cursor. Pour, squirt, burst, strings, clear and freeze are always offered.");
                GUILayout.BeginHorizontal();
                GUILayout.Label(J("Sliders picked with O: ", I(GooInterpolables.Picks.Count)), GooUI.Dim);
                GUILayout.FlexibleSpace();
                GUI.enabled = GooInterpolables.Picks.Count > 0;
                if (GUILayout.Button("Unpick all", GUILayout.Width(90))) { GooInterpolables.Picks.Clear(); TimelineKeys.Refresh(); _status = "No slider is offered in Timeline now; the buttons still are."; }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GooUI.Fold("RECORD", "Keeps one pass of Timeline frame by frame. After that, scrubbing shows the exact frame and an export shows what you saw.");
            GUI.enabled = TimelineClock.Installed;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(sys.Rec.Recording ? "Recording..." : "Record a pass", sys.Rec.Recording ? GooUI.PillOn : GooUI.PillOff)) sys.Rec.Start(sys);
            GUI.enabled = sys.Rec.Frames.Count > 0;
            sys.Rec.Enabled = GUILayout.Toggle(sys.Rec.Enabled, " Use it", GUILayout.Width(70));
            if (GUILayout.Button("Delete", GUILayout.Width(60))) sys.Rec.Drop();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            sys.Rec.Prewarm = Mathf.RoundToInt(Slide("Loops before", sys.Rec.Prewarm, 0, 6, 1, "Loops played before the pass that is kept", null, -1, null, 0f, 50f));
            float blend = Slide("Loop blend", sys.Rec.Blend, 0, 2, 0.5f, "Seconds over which the end of the loop melts into its start, so the loop has no jump. Recorded with the pass: record again after changing it. 0 = off", null, -1, null, 0f, 30f);
            if (Mathf.Abs(blend - sys.Rec.Blend) > 1e-4f) sys.Rec.Blend = Mathf.Round(blend * 100f) / 100f;
            if (Selected != null && Selected.IsGoo)
            {
                bool keep = GUILayout.Toggle(Selected.Keep > 0f, C(Selected.Keep > 0f ? J(" The pile keeps its size: ", (Selected.Keep * 1e6f).ToString("0"), " ml") : " The pile keeps its size", "For a pile that loops while more is poured on. Let the pile grow as big as you want it, switch this on, then record a pass. What lands on it is taken from inside the pile, so it stays as big as it was at that moment; it is not cleared when the loop starts"));
                if (keep != Selected.Keep > 0f)
                {
                    Selected.Keep = keep ? sys.Pools.VolumeOf(Selected.Index) : 0f;
                    if (keep && Selected.Keep <= 0f) _status = Selected.Name + " has no pile yet: pour one first.";
                }
                if (sys.KeepsPile) sys.Rec.PileBlend = Slide("Pile blend", sys.Rec.PileBlend, 0, 5, 1.5f, "As Loop blend, for piles that keep their size: seconds, at most the whole loop", null, -1, null, 0f, 30f);
            }
            GUILayout.Label("A seamless loop needs a recording: goo is a simulation and never repeats by itself. For a video loop, VideoExport with Realign off and Prewarm 3.", GooUI.Wrap);
            if (!sys.Rec.Ready) return;
            string mb = (sys.Rec.Bytes / 1048576f).ToString("F1") + " MB";
            GUILayout.Label(sys.Rec.Frames.Count + " frames, " + mb + (sys.Rec.Tail.Count > 0 ? ", seam blended over " + sys.Rec.BlendTime.ToString("0.##") + " s" : ", no seam blend"), GooUI.Dim);
            bool want = GUILayout.Toggle(sys.Rec.SaveInScene, " Save it in the scene (adds " + mb + " to the file)");
            if (want && !sys.Rec.SaveInScene) _confirmSave = true;
            if (!want && sys.Rec.SaveInScene) sys.Rec.SaveInScene = false;
            if (_confirmSave)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Really add it to the scene file?", GooUI.Warn);
                if (GUILayout.Button("Yes", GUILayout.Width(50))) { sys.Rec.SaveInScene = true; _confirmSave = false; }
                if (GUILayout.Button("No", GUILayout.Width(50))) _confirmSave = false;
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>0.13.0: FADE BURST keyed at every stroke of a movement, as Plap Generator keys sounds.</summary>
        private void StrokeRows(Emitter e)
        {
            if (!GooUI.Fold("FADE BURST FROM A MOVEMENT", "Keys FADE BURST at every stroke of a movement that is in Timeline (the hips, a bone, an item). In Timeline select the movement's key at the deepest point, press Use Timeline selection, then Write keys. What is written are ordinary keys.")) return;
            var s = e.Strokes;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Use Timeline selection", "Takes the track and the time of the key selected in Timeline: the deepest point"), GUILayout.Width(170f))) { bool ok; _status = StrokeKeys.TakeSelection(s, out ok); }
            GUILayout.Label(s.IsSet ? s.Alias + ", deepest at " + s.Time.ToString("F2") + " s" : "no movement picked yet", s.IsSet ? GooUI.Head : GooUI.Dim);
            GUILayout.EndHorizontal();
            if (!s.IsSet) return;
            s.PushIn = Slide("Min push in", s.PushIn, 0.1f, 1, 0.8f, "How far in it must come to count, as a share of the way it last went out. Lower = fires earlier, and at shallower strokes", null, -1, null, 0.01f, 1f);
            s.PullOut = Slide("Min pull out", s.PullOut, 0, 0.9f, 0.2f, "How far it must go back out before the next one counts, as a share of the last stroke", null, -1, null, 0f, 1f);
            s.Offset = Slide("Earlier / later", s.Offset, -0.5f, 0.5f, 0, "Seconds added to each key: below 0 = before the deepest point");
            float dur = Mathf.Max(1f, TimelineClock.Duration);
            s.From = Slide("From", s.From, 0, dur, 0, "Only strokes after this time, s");
            s.To = Slide("To", s.To, 0, dur, 0, "Only strokes before this time, s; 0 = to the end");
            s.Invert = GUILayout.Toggle(s.Invert, C(" The other way round", "When it finds the way out instead of the way in"));
            s.Replace = GUILayout.Toggle(s.Replace, C(" Replace this source's fade burst keys", "Off: the new keys are added to those that are there"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Write keys", J("A fade burst of ", e.Name, " at each stroke")), GUILayout.Width(170f))) { int n; _status = StrokeKeys.Write(s, e, out n); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private float _c, _st, _dr, _me;

        private static void TimeRow(string what, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(what, GooUI.Dim, GUILayout.Width(200f));
            GUILayout.Label(value);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private static void SetCap(GooSystem sys, int n)
        {
            if (Selected != null) Selected.MaxBlobs = n; else sys.Strands.MaxNodes = n;
        }

        private readonly LiveUI.HeldValue _behind = new LiveUI.HeldValue();

        private void PageSpeed(GooSystem sys)
        {
            _c += (sys.MsBake - _c) * 0.05f; _st += (sys.MsStep - _st) * 0.05f; _dr += (sys.MsDraw - sys.MsMesh - _dr) * 0.05f; _me += (sys.MsMesh - _me) * 0.05f;
            GooUI.Fold("TIME", "Milliseconds a frame, averaged.");
            // the speed swings around the limit while a scene plays, so the line's place is always kept
            float behind = _behind.Of(1f - sys.Speed);
            LiveUI.LiveRow.Text(behind > 0.05f ? "This scene is too slow for goo to keep up on screen: it runs at " + ((1f - behind) * 100f).ToString("F0") + " % of its speed. An export shows its full speed." : "Goo keeps up with the scene.", behind > 0.05f ? GooUI.Warn : GooUI.Dim, 2);
            TimeRow("Colliders", J(N(_c, "F2"), " ms"));
            TimeRow("Strings and pool", J(N(_st, "F2"), " ms"));
            TimeRow("Draw list", J(N(_dr, "F2"), " ms"));
            TimeRow("Item material mesh", J(N(_me, "F2"), " ms"));
            TimeRow("Following characters", J(N(sys.MsLate, "F2"), " ms"));
            TimeRow("Blobs / pool pieces", sys.Strands.Alive + " / " + sys.Pools.Alive);
            TimeRow("Splats", sys.SplatCount.ToString());
            TimeRow("Surface searches", sys.Strands.Skin.Questions.ToString());
            TimeRow("Meshes in use", sys.Strands.Skin.Used + ", " + sys.Strands.Skin.TrisLast + " triangles near goo");
            TimeRow("Field", sys.Draw.LastW + " x " + sys.Draw.LastH);

            GooUI.Fold("DETAIL", "Lighter or finer goo. The two switches only ever change what you see while working, never pictures or exports.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Fast", "Fewer blobs (this source), coarser colliders and drawing"))) { sys.Strands.Skin.Detail = 0; SetCap(sys, 600); sys.Look.AutoDetail = 1f; sys.Look.FieldScale = 0.6f; }
            if (GUILayout.Button(C("Normal", "As it starts"))) { sys.Strands.Skin.Detail = 1; SetCap(sys, 1200); sys.Look.AutoDetail = 1f; sys.Look.FieldScale = 1f; }
            GUILayout.EndHorizontal();
            if (Selected != null && Selected.IsGoo)
                Selected.MaxBlobs = Mathf.RoundToInt(Slide("Max blobs (this source)", Selected.MaxBlobs, 200, StrandSolver.HardMax, 1200, J("Most blobs of ", Selected.Name, ": its oldest make room for new ones"), "g_maxblobs", Selected.Id, null, 200f, StrandSolver.HardMax));
            else
                sys.Strands.MaxNodes = Mathf.RoundToInt(Slide("Max blobs", sys.Strands.MaxNodes, 200, StrandSolver.HardMax, 1200, "The oldest make room for new ones", null, -1, null, 200f, StrandSolver.HardMax));
            if (sys.Emitters.Count > 1) GUILayout.Label("All sources together: " + sys.TotalCap() + " blobs at most (" + StrandSolver.HardMax + " in all).", GooUI.Dim);
            if (sys.TotalCap() > 5000) GUILayout.Label("More than 5,000 blobs: each frame costs more, roughly in step with the number of blobs.", GooUI.Warn);
            sys.Look.FieldScale = Slide("Drawing detail", sys.Look.FieldScale, 0.25f, 1, 1f, "How finely the goo is drawn on screen (all goo). Lower = faster, softer", GooInterpolables.LookTrack("FieldScale"), -1, null, 0.25f, 1f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(C("Collider detail", "How finely characters and items are followed"), GUILayout.Width(150f));
            for (int i = 0; i < 3; i++) if (GUILayout.Button(DetailNames[i], sys.Strands.Skin.Detail == i ? GooUI.PillOn : GooUI.PillOff)) sys.Strands.Skin.Detail = i;
            GUILayout.EndHorizontal();
            sys.Look.AutoDetail = GUILayout.Toggle(sys.Look.AutoDetail > 0.5f, C(" Auto detail: coarser on screen when goo fills much of it", "Never in pictures or exports")) ? 1f : 0f;
            sys.Lod = GUILayout.Toggle(sys.Lod, C(" Less detail while working (never in pictures, exports or recordings)", "Goo out of view is not drawn, and goo that has lain still is looked at less often"));

            GooUI.Fold("COLLIDERS", "Each mesh goo can land on, and how it is followed.");
            foreach (var m in sys.Strands.Skin.Meshes)
            {
                if (m.Rend == null) continue;
                GUILayout.Label(Place.NameOf(m.OwnerKey) + " / " + m.Rend.name + ": " + (m.Problem != "" ? m.Problem : m.Ready ? m.Triangles + " of " + m.FullTriangles + " triangles" + (m.Skinned ? ", animated" : "") : m.FullTriangles > 0 ? "being made" : "not near goo yet"), m.Problem != "" ? GooUI.Warn : GooUI.Dim);
            }
        }

        // ------------------------------------------------------------------ rows

        /// <summary>A section of the selected goo's numbers: a heading that folds, with Reset, then its rows.</summary>
        private void Group(Emitter e, string group, string title, string what)
        {
            _foldOf = e; _foldGroup = group;
            // 0.20.1: a closed section's rows are not laid out at all (they were, off the window)
            if (GooUI.Fold(title, what, _resetIt ?? (_resetIt = () => ResetButton(_foldOf, _foldGroup)))) Rows(e, group);
        }

        // whose Reset the heading being drawn has
        private Emitter _foldOf;
        private string _foldGroup;
        private System.Action _resetIt, _colourIt;

        /// <summary>The right side of a COLOUR heading: a patch of it, and Reset.</summary>
        private System.Action ColourOf(Emitter e)
        {
            _foldOf = e;
            return _colourIt ?? (_colourIt = () =>
            {
                var o = _foldOf;
                GooUI.Swatch(new Color(o[Pm.ColR], o[Pm.ColG], o[Pm.ColB]), 40f, 16f);
                GUILayout.Space(8f);
                ResetButton(o, "Colour");
            });
        }

        private void ResetButton(Emitter e, string group)
        {
            if (!GooUI.Sure(J("reset/", group, "/", I(e.Id)), "Reset", "Put this section back to its defaults (this goo)", 56f)) return;
            foreach (var d in InGroup(group))
                if (d.Id != Pm.Emitting && d.Id != Pm.Material) e.P[(int)d.Id] = d.Default;
            _status = group + " of " + e.Name + " put back to its defaults.";
        }

        /// <summary>0.11.0, 0.12.0: sections whose rows are not simply their group's, in the order they read best.</summary>
        private static readonly Dictionary<string, Pm[]> Lists = new Dictionary<string, Pm[]>
        {
            { "Rain", new[] { Pm.RainX, Pm.RainZ, Pm.RainRound, Pm.RainRate, Pm.RainSize, Pm.RainSizeVary, Pm.RainSpeed, Pm.RainSpread, Pm.WindX, Pm.WindZ } },
            { "Splash", new[] { Pm.SplashLife, Pm.WetPatchLife, Pm.RainStick, Pm.WetLife } },
            { "Drops look", new[] { Pm.DropLook, Pm.DropStretch, Pm.DropAlpha, Pm.RainStreak, Pm.TrailWidth, Pm.TrailAlpha, Pm.RainR, Pm.RainG, Pm.RainB, Pm.RainBright, Pm.RainLight } },
            { "Splash look", new[] { Pm.SprSize, Pm.SprHeight, Pm.SprCrown, Pm.SprVary, Pm.SprAlpha, Pm.SprR, Pm.SprG, Pm.SprB, Pm.SprBright, Pm.SprLight } },
            { "Wet look", new[] { Pm.WetSize, Pm.WetVary, Pm.WetAlpha, Pm.WetDark, Pm.WetSkinDark, Pm.WetShine, Pm.WetR, Pm.WetG, Pm.WetB } },
            { "Fill", new[] { Pm.FlAmount, Pm.FlSpeed, Pm.FlTime, Pm.FlPulses, Pm.FlJet, Pm.FlThick, Pm.FlCling, Pm.FlFirst, Pm.FlSurge, Pm.FlRag, Pm.FlSplash, Pm.FlThreads, Pm.FlAim, Pm.FlLayer, Pm.FlGravity, Pm.FlGravTurn, Pm.FlGravOwn, Pm.FlFolds, Pm.FlTones, Pm.FlSwirl, Pm.FlWhirl, Pm.FlKeep, Pm.FlDetail } },
            { "Balloon skin", new[] { Pm.BsOn, Pm.BsR, Pm.BsG, Pm.BsB, Pm.BsSee, Pm.BsEdge, Pm.BsShine, Pm.BsThin, Pm.BsSwells, Pm.BsWeight, Pm.BsSag, Pm.BsNeck, Pm.BsDraw, Pm.BsPush, Pm.BsBounce, Pm.BsSpeed, Pm.BsFirm, Pm.BsFollow, Pm.BsBob, Pm.BsHit, Pm.BsSoft } },
            { "Fill shape", new[] { Pm.FsSize, Pm.FsLength, Pm.FsW0, Pm.FsW1, Pm.FsW2, Pm.FsW3, Pm.FsW4, Pm.FsRound, Pm.FsBend, Pm.FsHang, Pm.FsOpen, Pm.FsStretch, Pm.FsWobble, Pm.FsSlosh, Pm.FsFace, Pm.FsOver, Pm.FsDepth } },
            { "Foam look", new[] { Pm.BbGoo, Pm.BbFill, Pm.BbRim, Pm.BbGlint, Pm.BbContour } },
            { "Waves", new[] { Pm.WaveSpeed, Pm.RippleFade, Pm.RippleStrength, Pm.RippleHeight, Pm.PudFoam, Pm.PudSplash, Pm.PudSplashV, Pm.PudSplashSize, Pm.IdleWaves, Pm.IdleSize } },
            { "Puddle", new[] { Pm.PudX, Pm.PudZ, Pm.PudDepth, Pm.PudBottom, Pm.PudRound, Pm.PudUneven, Pm.PudSeed, Pm.PudCorner, Pm.PudEdge, Pm.PudDetail, Pm.Refraction, Pm.PudReflect, Pm.PudSpec, Pm.PudMirror, Pm.PudMirrorA, Pm.PudQueue } },
        };

        private static readonly Dictionary<string, ParamDef[]> Groups = new Dictionary<string, ParamDef[]>();

        private static ParamDef[] InGroup(string group)
        {
            ParamDef[] a;
            if (Groups.TryGetValue(group, out a)) return a;
            Pm[] list;
            return Groups[group] = Lists.TryGetValue(group, out list) ? list.Select(id => Params.All[(int)id]).ToArray() : Params.All.Where(d => d.Group == group).ToArray();
        }

        /// <summary>0.12.0: a tint's three rows start with a patch of it.</summary>
        private static string TintTitle(Pm id) => id == Pm.RainR ? "Rain colour" : id == Pm.SprR ? "Splash colour" : id == Pm.WetR ? "Wet colour" : id == Pm.BsR ? "Skin colour" : null;

        private static readonly string[] SeaTips = { "Low, soft waves with hardly any foam", "High waves with whitecaps", "Very high, steep waves, white all over", "Waves that roll in, break and run up a beach on the item's front side (makes it a rectangle that lies on a floor)", "Clear, shallow turquoise water with gentle waves: the bottom is seen" };

        private void Rows(Emitter e, string group)
        {
            foreach (var d in InGroup(group))
            {
                // 0.25.0: ready-made seas, and only the rows that do something
                if (d.Id == Pm.SeaHigh)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(C("Start from", "Sets waves, foam, depth and colour, as big as the water has room for. Its size stays as it is"), GUILayout.Width(120f));
                    for (int i = 0; i < Puddle.SeaNames.Length; i++)
                        if (GUILayout.Button(C(Puddle.SeaNames[i], SeaTips[i]))) Puddle.PutSea(e, i);
                    GUILayout.EndHorizontal();
                }
                if (d.Id > Pm.SeaHigh && d.Id <= Pm.SeaSlope && e[Pm.SeaHigh] <= 0f) continue;
                if (d.Id >= Pm.SeaBreak && d.Id <= Pm.SeaSlope && e[Pm.SeaShore] <= 0f) continue;
                // 0.12.0: a puddle's shape: two pills, and only its own rows
                if (d.Id == Pm.PudRound)
                {
                    bool painted = e.IsPainted, pud = e[Pm.PudRound] > 0.5f && !painted, rect = !pud && !painted;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(C("Shape", d.Tip), GUILayout.Width(120f));
                    if (GUILayout.Button(C("Puddle", "An oval with a rounded, uneven edge"), pud ? GooUI.PillOn : GooUI.PillOff)) { e.P[(int)Pm.PudRound] = 1f; if (rect) e.P[(int)Pm.PudBottom] = 0f; NoPaint(e); }
                    if (GUILayout.Button(C("Rectangle", "A flat rectangle (a bath's water), its corners sharp or rounded"), rect ? GooUI.PillOn : GooUI.PillOff)) { e.P[(int)Pm.PudRound] = 0f; if (!rect) e.P[(int)Pm.PudBottom] = 1f; NoPaint(e); }
                    if (GUILayout.Button(C("Painted", "The shape you draw with the brush, any shape you like"), painted ? GooUI.PillOn : GooUI.PillOff) && !painted)
                    {
                        if (rect) e.P[(int)Pm.PudBottom] = 0f;
                        e.P[(int)Pm.PudPaint] = 1f;
                        Paint.On = true; Paint.Kind = 8; Paint.Another = false;
                    }
                    TlButtons(J("g_", d.Key), e.Id, d.Label, e.P[(int)d.Id], false);
                    GUILayout.EndHorizontal();
                    if (painted) PaintPuddle(e);
                    continue;
                }
                if ((d.Id == Pm.PudX || d.Id == Pm.PudZ) && e.IsPainted) continue;
                if ((d.Id == Pm.PudUneven || d.Id == Pm.PudSeed) && e[Pm.PudRound] <= 0.5f && !e.IsPainted) continue;
                if (d.Id == Pm.PudCorner && (e[Pm.PudRound] > 0.5f || e.IsPainted)) continue;
                if ((d.Id == Pm.PudBottom || d.Id == Pm.PudFoam) && e[Pm.PudDepth] <= 0f) continue;
                if ((d.Id == Pm.PudSplashV || d.Id == Pm.PudSplashSize) && e[Pm.PudSplash] <= 0f) continue;
                if (((d.Id >= Pm.FbStrands && d.Id <= Pm.FbDrops) || (d.Id >= Pm.FbFly && d.Id <= Pm.FbVaried)) && e[Pm.FbKeep] <= 0.5f) continue;
                if (d.Id == Pm.FsWobble && e[Pm.FsStretch] <= 0f) continue;
                // 0.14.0: how they fly, only for those that do
                if ((d.Id == Pm.BbSpeed || d.Id == Pm.BbSpread || d.Id == Pm.BbGravity) && e[Pm.BbStick] > 0.5f) continue;
                // 0.15.0: with the goo's shader the goo's own look stands for these; an item's material has no fill either
                if ((d.Id == Pm.BbRim || d.Id == Pm.BbGlint || d.Id == Pm.BbContour) && e[Pm.BbGoo] > 0.5f) continue;
                if (d.Id == Pm.BbFill && BallsOf(e)) { GUILayout.Label("The bubbles are balls with the item's material, which decides how see-through they are.", GooUI.Dim); continue; }
                string tint = TintTitle(d.Id);
                if (tint != null)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(tint, GooUI.Head);
                    GUILayout.Space(8f);
                    GooUI.Swatch(new Color(e.P[(int)d.Id], e.P[(int)d.Id + 1], e.P[(int)d.Id + 2]), 40f, 16f);
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                }
                if (!d.Toggle) { e.P[(int)d.Id] = Slide(d.Label, e.P[(int)d.Id], d.Min, (d.Id == Pm.PudX || d.Id == Pm.PudZ) && e[Pm.SeaHigh] > 0f ? 100f : d.Max, d.Default, d.Tip, J("g_", d.Key), e.Id, d.Id >= Pm.FsLength && d.Id <= Pm.FsW4 ? "F1" : null, d.Least, d.Most); continue; }
                bool on = e.P[(int)d.Id] > 0.5f;
                bool changed = on != d.Default > 0.5f;
                GUILayout.BeginHorizontal();
                on = GUILayout.Toggle(on, C(J(" ", d.Label), d.Tip), changed ? Toggled : GUI.skin.toggle);
                e.P[(int)d.Id] = on ? 1f : 0f;
                GUILayout.FlexibleSpace();
                GUI.enabled = changed;
                if (GUILayout.Button(C("R", d.Default > 0.5f ? "Back to on" : "Back to off"), GUILayout.Width(22f))) e.P[(int)d.Id] = d.Default;
                GUI.enabled = true;
                TlButtons(J("g_", d.Key), e.Id, d.Label, e.P[(int)d.Id], false);
                bool open = GooUI.HelpButton(J("g_", d.Key, "_", I(e.Id)), d.Tip);
                GUILayout.EndHorizontal();
                if (open) GUILayout.Label(d.Tip, GooUI.Wrap);
            }
        }

        /// <summary>Its shape is an oval or a rectangle now; what was painted is kept, for when Painted is chosen again.</summary>
        private void NoPaint(Emitter e)
        {
            e.P[(int)Pm.PudPaint] = 0f;
            if (Paint.Kind == 8 || Paint.Kind == 9) Paint.On = false;
        }

        /// <summary>0.20.0: the brush of a painted puddle, on its own page.</summary>
        private void PaintPuddle(Emitter e)
        {
            var sys = GooSystem.Instance;
            bool water = Paint.Kind == 8 || Paint.Kind == 9, on = Paint.On && water;
            bool now = GUILayout.Toggle(on, C(" Paint with the left mouse button", "Drag on the floor or whatever the puddle lies on. Camera: hold Ctrl and drag, or use the right and middle buttons; the wheel sets the brush's size"));
            if (now != on) { Paint.On = now; if (now && !water) Paint.Kind = 8; }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("Add water", "Water along what you draw. Strokes that touch become one piece"), on && Paint.Kind == 8 && !Paint.Another ? GooUI.PillOn : GooUI.PillOff)) { Paint.On = true; Paint.Kind = 8; Paint.Another = false; }
            if (GUILayout.Button(C("Rub out", "Takes water of this puddle away where you draw"), on && Paint.Kind == 9 ? GooUI.PillOn : GooUI.PillOff)) { Paint.On = true; Paint.Kind = 9; Paint.Another = false; }
            if (GUILayout.Button(C("Another puddle", "The next stroke starts a new puddle, with a source and a folder of its own: elsewhere, higher or lower, or with another look"), on && Paint.Kind == 8 && Paint.Another ? GooUI.PillOn : GooUI.PillOff)) { Paint.On = true; Paint.Kind = 8; Paint.Another = true; }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Paint.Size = Slide("Brush size", Paint.Size, 0.2f, 4, 1, "1 is 10 cm across. The mouse wheel does the same over the floor");
            GUILayout.BeginHorizontal();
            bool could = GUI.enabled;
            GUI.enabled = could && sys.Strokes.Count > 0;
            if (GUILayout.Button(C(sys.Strokes.Count > 0 ? J("Undo stroke (", I(sys.Strokes.Count), ")") : "Undo stroke", "Takes the last stroke back; the last 20. Ctrl+Z does the same while the brush is on"))) UndoStroke(sys);
            GUI.enabled = could && e.Shape.HasWater;
            if (GUILayout.Button(C("Clear shape", "All of its water away, to draw it anew. Undo stroke brings it back"))) { Paint.ClearShape(sys, e); _status = "The shape of " + e.Name + " is empty. Undo stroke brings it back."; }
            GUI.enabled = could;
            GUILayout.EndHorizontal();
            if (!e.Shape.HasWater) GUILayout.Label("No water yet: turn the brush on and draw on the floor.", GooUI.Warn);
        }

        /// <summary>0.15.0: this source's bubbles are drawn with an item's material.</summary>
        private static bool BallsOf(Emitter e) => e[Pm.BbGoo] > 0.5f && e[Pm.Material] > 0.5f && e.Shader.Current() != null;

        private static GUIStyle _toggled;

        /// <summary>A switch that is not as it starts: its label in the heading colour.</summary>
        private static GUIStyle Toggled
        {
            get
            {
                if (_toggled != null) return _toggled;
                _toggled = new GUIStyle(GUI.skin.toggle);
                _toggled.normal.textColor = _toggled.onNormal.textColor = _toggled.hover.textColor = _toggled.onHover.textColor = GooUI.Gold;
                return _toggled;
            }
        }

        /// <summary>
        /// A slider row: its name (in the heading colour once changed), the slider, a box to type into, R (back to the
        /// default), O and K for one Timeline can key (O picks it so that Timeline's list offers it, as MaterialEditor's
        /// O does; K keys its value at the cursor), and "?" that shows what it does under the row.
        /// </summary>
        private float Slide(string label, float v, float min, float max, float def, string tip = "", string track = null, int em = -1, string fmt = null, float least = float.NaN, float most = float.NaN)
        {
            float lo, hi;
            Params.Limits(min, max, out lo, out hi);
            if (!float.IsNaN(least)) lo = least;
            if (!float.IsNaN(most)) hi = most;
            string key = J(track ?? label, "_", I(em));
            bool changed = Mathf.Abs(v - def) > 1e-6f;
            // from the right: "?" 22, K and O 22 each, R 22, the box 58, with 4 between them; the slider has the rest
            var row = Row();
            float x = row.width - 22f, help = x;
            if (track != null && TimelineClock.Installed) x -= 52f;
            else if (TimelineClock.Installed) x -= 56f;
            float tl = x, back = x - 26f, box = back - 62f;
            GUI.Label(LabelAt(row, 0f, 150f), C(label, tip), changed ? GooUI.Changed : GUI.skin.label);
            float n = GUI.HorizontalSlider(SliderAt(row, 154f, Mathf.Max(60f, box - 158f)), v, min, max);
            float t = GooUI.Number(TextAt(row, box, 58f), key, v, lo, hi, fmt ?? (max <= 0.2f ? "F4" : max < 30f ? "F2" : "F0"));
            if (t != v) n = t;
            GUI.enabled = changed;
            if (GUI.Button(ButtonAt(row, back, 22f), C("R", J("Back to ", N(def, "0.####"))))) n = def;
            GUI.enabled = true;
            if (track != null) TlButtons(ButtonAt(row, tl, 22f), ButtonAt(row, tl + 26f, 22f), track, em, label, n, true);
            bool open = GooUI.HelpButton(ButtonAt(row, help, 22f), key, tip);
            if (open) GUILayout.Label(tip, GooUI.Wrap);
            return n;
        }

        private void TlButtons(string track, int em, string label, float value, bool slider)
        {
            if (!TimelineClock.Installed) return;
            bool on = GooInterpolables.Picked(track, em);
            Picking(track, em, label, on, GUILayout.Button(C("O", on ? J("Picked: Timeline offers '", label, "' (click to stop)") : J("Pick '", label, "' so that Timeline offers it")), on ? GooUI.PillOn : GooUI.PillOff, GUILayout.Width(22f)));
            if (GUILayout.Button(C("K", J("Key '", label, "' at the Timeline cursor with this value")), GUILayout.Width(22f)))
                _status = TimelineKeys.Key(track, em, label, value, slider);
        }

        private void TlButtons(Rect o, Rect k, string track, int em, string label, float value, bool slider)
        {
            if (!TimelineClock.Installed) return;
            bool on = GooInterpolables.Picked(track, em);
            Picking(track, em, label, on, GUI.Button(o, C("O", on ? J("Picked: Timeline offers '", label, "' (click to stop)") : J("Pick '", label, "' so that Timeline offers it")), on ? GooUI.PillOn : GooUI.PillOff));
            if (GUI.Button(k, C("K", J("Key '", label, "' at the Timeline cursor with this value"))))
                _status = TimelineKeys.Key(track, em, label, value, slider);
        }

        private void Picking(string track, int em, string label, bool on, bool pressed)
        {
            if (!pressed) return;
            GooInterpolables.Pick(track, em, !on);
            TimelineKeys.Refresh();
            _status = on ? label + " is not offered in Timeline any more." : label + " is offered in Timeline now.";
        }

        // ------------------------------------------------------------------ presets (right)

        private void Presets(GooSystem sys)
        {
            if (Selected != null && Selected.IsPuddle)
            {
                // a puddle has no goo physics: only its colour comes from a preset
                GUILayout.Label("A puddle has no physics presets; a shader preset below gives it its colour (Water, Clear wet, Milky white...).", GooUI.Wrap);
                GUILayout.Space(10f);
            }
            else PhysicsPresets();
            ShaderPresets(sys);
        }

        private void PhysicsPresets()
        {
            GUILayout.Label("PHYSICS PRESETS", GooUI.Head);
            GUILayout.Label("How the goo being edited moves; its colour stays.", GooUI.Wrap);
            GUI.enabled = Selected != null;
            foreach (var n in GooPresets.BuiltIn.Keys)
                if (GUILayout.Button(n)) { GooPresets.Put(n, Selected); _status = "Physics preset " + n + " on " + Selected.Name + "."; }
            GUI.enabled = true;
            GUILayout.Label("YOURS", GooUI.Dim);
            string del = null, save = null;
            foreach (var n in GooPresets.OwnNames)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = Selected != null;
                if (GUILayout.Button(C(n, "Put this preset on the goo being edited"))) { GooPresets.Put(n, Selected); _status = "Physics preset " + n + " on " + Selected.Name + "."; }
                if (GooUI.Sure(J("save/", n), "Save", "Save the goo being edited into this preset", 40f)) save = n;
                GUI.enabled = true;
                if (GooUI.Sure(J("del/", n), "X", "Delete this preset", 22f)) del = n;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            _newPreset = GUILayout.TextField(_newPreset, GUILayout.Width(92f));
            GUI.enabled = Selected != null && _newPreset.Trim() != "";
            if (GUILayout.Button(C("Save new", "A new preset from the goo being edited"), GUILayout.Width(66f))) { save = _newPreset.Trim(); _newPreset = ""; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (del != null) { GooPresets.Delete(del); _status = "Deleted " + del + "."; }
            if (save != null) { GooPresets.Save(save, Selected); _status = "Saved " + save + "."; }
            GUILayout.Space(10f);
        }

        private void ShaderPresets(GooSystem sys)
        {
            string del = null, save = null;
            GUILayout.Label("SHADER PRESETS", GooUI.Head);
            GUILayout.Label("The colour and look of the goo being edited.", GooUI.Wrap);
            if (Selected != null && Selected[Pm.Material] > 0.5f) GUILayout.Label("This goo uses an item's material: a shader preset changes only its colour numbers and its built-in look (for when it is drawn built-in).", GooUI.Wrap);
            var look = Selected != null ? Selected.Look : sys.Look;
            foreach (var n in GooPresets.BuiltInLooks.Keys)
                if (GUILayout.Button(n)) { GooPresets.PutLook(n, Selected, look); _status = "Shader preset " + n + "."; }
            GUILayout.Label("YOURS", GooUI.Dim);
            del = null; save = null;
            foreach (var n in GooPresets.OwnLookNames)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(C(n, "Put this shader preset on"))) { GooPresets.PutLook(n, Selected, look); _status = "Shader preset " + n + "."; }
                if (GooUI.Sure(J("savelook/", n), "Save", "Save the colour and look as they are into this preset", 40f)) save = n;
                if (GooUI.Sure(J("dellook/", n), "X", "Delete this preset", 22f)) del = n;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            _newLook = GUILayout.TextField(_newLook, GUILayout.Width(92f));
            GUI.enabled = _newLook.Trim() != "";
            if (GUILayout.Button(C("Save new", "A new shader preset from the colour and look as they are"), GUILayout.Width(66f))) { save = _newLook.Trim(); _newLook = ""; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (del != null) { GooPresets.DeleteLook(del); _status = "Deleted " + del + "."; }
            if (save != null) { GooPresets.SaveLook(save, Selected, look); _status = "Saved shader preset " + save + "."; }
        }
    }
}
