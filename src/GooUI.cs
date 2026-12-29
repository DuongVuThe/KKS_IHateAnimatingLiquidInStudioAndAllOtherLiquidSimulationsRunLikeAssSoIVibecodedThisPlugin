// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    // 0.20.1: GUILayout without its garbage
    using GUILayout = Lay;
    using static Lay;

    /// <summary>
    /// What the window is drawn with, after BubbleBody's window: a solid dark window, warm headings, sections that fold
    /// (remembered in the config), number boxes that keep what is being typed, a "?" per row, two-click confirms.
    /// </summary>
    internal static class GooUI
    {
        public static readonly Color Gold = new Color(1f, 0.85f, 0.6f);
        public static GUIStyle Win, Head, Dim, Wrap, Warn, TabOn, TabOff, PillOn, PillOff, Changed, FoldHead, EditBox;
        private static Texture2D _white;
        /// <summary>The triangle in the window's lower right corner (0.20.3); drawn at this size, pixel by pixel.</summary>
        public static Texture2D Corner;
        public const int CornerSize = 28;

        private static GUIStyle _chip;

        /// <summary>1.0.0: the window minimized: a small button in the window's own colours.</summary>
        public static void Chip(Rect r, bool over)
        {
            if (_chip == null)
            {
                _chip = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), wordWrap = false, clipping = TextClipping.Overflow };
                _chip.normal.textColor = Gold;
            }
            var was = GUI.color;
            GUI.color = over ? Gold : new Color(0.62f, 0.55f, 0.42f);
            GUI.DrawTexture(r, _white);
#if KKS
            GUI.color = over ? new Color(0.24f, 0.24f, 0.26f) : new Color(0.13f, 0.13f, 0.14f);
#else
            // the step to screen colours is on here, so these are the same greys before it
            GUI.color = over ? new Color(0.047f, 0.047f, 0.055f) : new Color(0.0152f, 0.0152f, 0.0176f);
#endif
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), _white);
            GUI.color = was;
            _chip.Draw(r, "Goo", false, false, false, false);
        }

        public static void Styles()
        {
            if (Win != null) return;
            // a solid window: the scene behind does not show through the text
            var bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
#if KKS
            bg.SetPixel(0, 0, new Color(0.13f, 0.13f, 0.14f, 0.98f));
#else
            // the same grey on the screen: KK draws the window's back before Draw, so without the step to screen colours
            bg.SetPixel(0, 0, new Color(0.4f, 0.4f, 0.41f, 0.98f));
#endif
            bg.Apply();
            _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
            Corner = new Texture2D(CornerSize, CornerSize, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < CornerSize; y++)
                for (int x = 0; x < CornerSize; x++)
                    Corner.SetPixel(x, y, new Color(1f, 1f, 1f, x > y ? 1f : x == y ? 0.5f : 0f));     // row 0 is the lowest
            Corner.Apply();
            Win = new GUIStyle(GUI.skin.window);
            Win.normal.background = bg; Win.onNormal.background = bg;
            Win.normal.textColor = Color.white; Win.onNormal.textColor = Color.white;
            Head = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            Head.normal.textColor = Gold;
            Dim = new GUIStyle(GUI.skin.label);
            Dim.normal.textColor = new Color(0.75f, 0.75f, 0.75f);
            Wrap = new GUIStyle(Dim) { wordWrap = true };
            Warn = new GUIStyle(GUI.skin.label) { wordWrap = true };
            Warn.normal.textColor = new Color(1f, 0.6f, 0.3f);
            TabOff = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft };
            TabOn = new GUIStyle(TabOff) { fontStyle = FontStyle.Bold };
            TabOn.normal.textColor = Gold; TabOn.hover.textColor = Gold;
            PillOff = new GUIStyle(GUI.skin.button);
            PillOn = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
            PillOn.normal.textColor = Gold; PillOn.hover.textColor = Gold;
            Changed = new GUIStyle(GUI.skin.label);
            Changed.normal.textColor = Gold;
            // a heading to click: a label look, no button box
            FoldHead = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            FoldHead.normal.textColor = Gold; FoldHead.hover.textColor = Color.white; FoldHead.active.textColor = Color.white;
            EditBox = new GUIStyle(GUI.skin.box) { fontStyle = FontStyle.Bold, fontSize = 14, alignment = TextAnchor.MiddleLeft };
            EditBox.normal.textColor = new Color(1f, 0.85f, 0.4f);
        }

        public static string F(float v, string f) => v.ToString(f, CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- the message line

        private static string _msg = "";
        private static float _msgAt = -100f;

        /// <summary>A message for the top of the window: shown a few seconds, then it fades.</summary>
        public static void Say(string m) { _msg = m ?? ""; _msgAt = Time.unscaledTime; }

        public static void Message()
        {
            float age = Time.unscaledTime - _msgAt;
            // one line, always: a message coming or going does not change the window's height
            if (_msg == "" || age > 6f) { GUILayout.Label(" ", Dim, GUILayout.Height(20f)); return; }
            Color was = GUI.color;
            GUI.color = new Color(was.r, was.g, was.b, was.a * Mathf.Clamp01((6f - age) / 1.5f));
            GUILayout.Label(C(_msg, _msg), Dim, GUILayout.Height(20f));
            GUI.color = was;
        }

        /// <summary>For tests: the last message.</summary>
        public static string LastMessage => _msg;

        // ---------------------------------------------------------------- folding sections

        /// <summary>The page drawn now, for the folds' names.</summary>
        public static string Page = "";

        /// <summary>One Layout pass that opens (1) or closes (0) every fold it meets; -1 = as they are.</summary>
        public static int ForceAll = -1;

        /// <summary>Folds starting closed until opened once (rarely used ones).</summary>
        private static readonly string[] ClosedAtFirst = { "COLLIDERS", "RECORD" };

        private static bool _hidden;
        private static readonly HashSet<string> _flip = new HashSet<string>();
        private static HashSet<string> _closed;

        private static HashSet<string> Closed
        {
            get
            {
                if (_closed != null) return _closed;
                _closed = new HashSet<string>();
                string v = GooPlugin.ClosedFolds != null ? GooPlugin.ClosedFolds.Value : "";
                foreach (var k in v.Split('|')) if (k.Length > 0) _closed.Add(k);
                return _closed;
            }
        }

        private static void SaveFolds()
        {
            if (GooPlugin.ClosedFolds == null) return;
            var a = new string[Closed.Count];
            Closed.CopyTo(a);
            GooPlugin.ClosedFolds.Value = string.Join("|", a);
        }

        private static void SetOpen(string key, bool open)
        {
            Closed.Remove(key);
            Closed.Add("seen:" + key);
            if (!open) Closed.Add(key);
            SaveFolds();
        }

        /// <summary>
        /// A section heading that folds (► / ▼ and the title), with what it is for under it while open; extra draws
        /// buttons on its right (a Reset). While closed, what follows up to the next heading (or EndFold) is drawn off
        /// the window, out of reach.
        /// </summary>
        public static bool Fold(string title, string what = null, Action extra = null)
        {
            EndFold();
            string key = J(Page, "/", title);
            bool open = !Closed.Contains(key) && !(Array.IndexOf(ClosedAtFirst, title) >= 0 && !Closed.Contains(J("seen:", key)));
            if (ForceAll >= 0) { open = ForceAll == 1; SetOpen(key, open); GUIUtility.keyboardControl = 0; }
            // the rows of a closed section are not drawn: the boxes below get other numbers, so none stays being typed in
            // a click is applied at the next layout pass (this event's layout was made with it as it was)
            if (Event.current.type == EventType.Layout && _flip.Remove(key)) { open = !open; SetOpen(key, open); GUIUtility.keyboardControl = 0; }
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C(J(open ? "▼  " : "►  ", title), open ? "Fold this section" : "Unfold this section"), FoldHead)) _flip.Add(key);
            GUILayout.FlexibleSpace();
            if (extra != null) extra();
            GUILayout.EndHorizontal();
            if (!open)
            {
                GUILayout.BeginArea(new Rect(-40000f, -40000f, 900f, 40000f));
                _hidden = true;
                return false;
            }
            if (!string.IsNullOrEmpty(what)) GUILayout.Label(what, Wrap);
            return true;
        }

        /// <summary>Ends a closed fold's hidden part (at a page's end).</summary>
        public static void EndFold()
        {
            if (!_hidden) return;
            GUILayout.EndArea();
            _hidden = false;
        }

        // ---------------------------------------------------------------- controls

        private static readonly Dictionary<string, string> _typed = new Dictionary<string, string>();
        private static readonly HashSet<string> _helpOpen = new HashSet<string>();

        /// <summary>A box to type a value into: what is typed stays while it has the focus ("-", "0."). min, max: what would break something, not the slider's ends.</summary>
        public static float Number(string key, float val, float min, float max, string fmt)
        {
            string shown;
            Typed(key, val, fmt, out shown);
            string t = GUILayout.TextField(shown, GUILayout.Width(58f));
            return Taken(key, val, min, max, shown, t);
        }

        /// <summary>The same at a place of its own (Lay.Row).</summary>
        public static float Number(Rect at, string key, float val, float min, float max, string fmt)
        {
            string shown;
            Typed(key, val, fmt, out shown);
            string t = GUI.TextField(at, shown);
            return Taken(key, val, min, max, shown, t);
        }

        private static void Typed(string key, float val, string fmt, out string shown)
        {
            string ctl = J("sgn_", key);
            shown = N(val, fmt);
            string buf;
            if (Focused == ctl && _typed.TryGetValue(key, out buf)) shown = buf;
            else _typed.Remove(key);
            GUI.SetNextControlName(ctl);
        }

        private static float Taken(string key, float val, float min, float max, string shown, string t)
        {
            if (t == shown) return val;
            _typed[key] = t;
            float f;
            return float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && !float.IsNaN(f) && !float.IsInfinity(f) ? Mathf.Clamp(f, min, max) : val;
        }

        /// <summary>A "?" that shows (and hides) the help under its row; true while shown. Without help, a gap as wide.</summary>
        public static bool HelpButton(string key, string help)
        {
            if (string.IsNullOrEmpty(help)) { GUILayout.Space(26f); return false; }
            bool open = _helpOpen.Contains(key);
            return Help(key, open, GUILayout.Button(C("?", help), open ? PillOn : PillOff, GUILayout.Width(22f)));
        }

        public static bool HelpButton(Rect at, string key, string help)
        {
            if (string.IsNullOrEmpty(help)) return false;
            bool open = _helpOpen.Contains(key);
            return Help(key, open, GUI.Button(at, C("?", help), open ? PillOn : PillOff));
        }

        private static bool Help(string key, bool open, bool pressed)
        {
            if (!pressed) return open;
            if (open) _helpOpen.Remove(key); else _helpOpen.Add(key);
            return !open;
        }

        private static string _sure;

        /// <summary>A button that asks "Sure?" first; true on the second press.</summary>
        public static bool Sure(string key, string label, string tip, float width)
        {
            bool asking = _sure == key;
            if (!GUILayout.Button(C(asking ? "Sure?" : label, tip), asking ? PillOn : PillOff, GUILayout.Width(asking ? Mathf.Max(width, 50f) : width))) return false;
            if (!asking) { _sure = key; return false; }
            _sure = null;
            return true;
        }

        /// <summary>A patch of colour.</summary>
        public static void Swatch(Color c, float w, float h)
        {
            Rect r = GUILayoutUtility.GetRect(w, h, GUILayout.Width(w), GUILayout.Height(h));
            if (Event.current.type != EventType.Repaint) return;
            Color was = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 1f);
            GUI.DrawTexture(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _white);
            GUI.color = new Color(c.r, c.g, c.b, 1f);
            GUI.DrawTexture(r, _white);
            GUI.color = was;
        }
    }
}
