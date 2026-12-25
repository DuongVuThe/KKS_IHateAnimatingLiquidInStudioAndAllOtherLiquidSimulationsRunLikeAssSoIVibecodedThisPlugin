// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using GL = UnityEngine.GUILayout;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.20.1: GUILayout for the window, without its garbage. The window used to ask for some 200 KB each frame it was
    /// open: every row made its option objects, option arrays, labels and joined texts anew, for each event. KK's garbage
    /// collector stops the whole game for a fifth of a second whenever enough of that has come together. Unity reads
    /// options and labels at once and keeps none of them, so the same ones serve again.
    /// </summary>
    internal static class Lay
    {
        private static readonly GUILayoutOption[] None = new GUILayoutOption[0], One = new GUILayoutOption[1], Two = new GUILayoutOption[2];

        private static readonly Dictionary<int, GUILayoutOption> Widths = new Dictionary<int, GUILayoutOption>(), Heights = new Dictionary<int, GUILayoutOption>();
        private static readonly GUILayoutOption Wide = GL.ExpandWidth(true), Narrow = GL.ExpandWidth(false);
        private static GUILayoutOption _min60, _min120;

        private static GUILayoutOption Get(Dictionary<int, GUILayoutOption> d, float v, bool width)
        {
            // kept only when it is a whole number of eighths (exact in the key); a page's height can be anything
            float k = v * 8f;
            int i = (int)k;
            GUILayoutOption o;
            if (i != k) return width ? GL.Width(v) : GL.Height(v);
            if (d.TryGetValue(i, out o)) return o;
            if (d.Count > 2000) d.Clear();
            return d[i] = width ? GL.Width(v) : GL.Height(v);
        }

        public static GUILayoutOption Width(float v) => Get(Widths, v, true);
        public static GUILayoutOption Height(float v) => Get(Heights, v, false);
        public static GUILayoutOption ExpandWidth(bool on) => on ? Wide : Narrow;
        public static GUILayoutOption MinWidth(float v) => v == 60f ? _min60 ?? (_min60 = GL.MinWidth(60f)) : v == 120f ? _min120 ?? (_min120 = GL.MinWidth(120f)) : GL.MinWidth(v);

        private static GUILayoutOption[] O(GUILayoutOption a) { One[0] = a; return One; }
        private static GUILayoutOption[] O(GUILayoutOption a, GUILayoutOption b) { Two[0] = a; Two[1] = b; return Two; }

        public static void BeginHorizontal() => GL.BeginHorizontal(None);
        public static void EndHorizontal() => GL.EndHorizontal();
        public static void BeginVertical() => GL.BeginVertical(None);
        public static void BeginVertical(GUILayoutOption a) => GL.BeginVertical(O(a));
        public static void EndVertical() => GL.EndVertical();
        public static void BeginArea(Rect r) => GL.BeginArea(r);
        public static void EndArea() => GL.EndArea();
        public static void Space(float v) => GL.Space(v);
        public static void FlexibleSpace() => GL.FlexibleSpace();
        public static Vector2 BeginScrollView(Vector2 at, GUILayoutOption a) => GL.BeginScrollView(at, O(a));
        public static Vector2 BeginScrollView(Vector2 at, bool h, bool v, GUIStyle hs, GUIStyle vs, GUILayoutOption a) => GL.BeginScrollView(at, h, v, hs, vs, O(a));
        public static void EndScrollView() => GL.EndScrollView();

        public static void Label(string t) => GL.Label(t, None);
        public static void Label(string t, GUILayoutOption a) => GL.Label(t, O(a));
        public static void Label(string t, GUIStyle s) => GL.Label(t, s, None);
        public static void Label(string t, GUIStyle s, GUILayoutOption a) => GL.Label(t, s, O(a));
        public static void Label(string t, GUIStyle s, GUILayoutOption a, GUILayoutOption b) => GL.Label(t, s, O(a, b));
        public static void Label(GUIContent t, GUILayoutOption a) => GL.Label(t, O(a));
        public static void Label(GUIContent t, GUIStyle s, GUILayoutOption a) => GL.Label(t, s, O(a));
        public static void Box(string t, GUIStyle s, GUILayoutOption a, GUILayoutOption b) => GL.Box(t, s, O(a, b));

        public static bool Button(string t) => GL.Button(t, None);
        public static bool Button(string t, GUILayoutOption a) => GL.Button(t, O(a));
        public static bool Button(string t, GUIStyle s) => GL.Button(t, s, None);
        public static bool Button(string t, GUIStyle s, GUILayoutOption a) => GL.Button(t, s, O(a));
        public static bool Button(GUIContent t) => GL.Button(t, None);
        public static bool Button(GUIContent t, GUILayoutOption a) => GL.Button(t, O(a));
        public static bool Button(GUIContent t, GUILayoutOption a, GUILayoutOption b) => GL.Button(t, O(a, b));
        public static bool Button(GUIContent t, GUIStyle s) => GL.Button(t, s, None);
        public static bool Button(GUIContent t, GUIStyle s, GUILayoutOption a) => GL.Button(t, s, O(a));
        public static bool Button(GUIContent t, GUIStyle s, GUILayoutOption a, GUILayoutOption b) => GL.Button(t, s, O(a, b));

        public static bool Toggle(bool v, string t) => GL.Toggle(v, t, None);
        public static bool Toggle(bool v, string t, GUILayoutOption a) => GL.Toggle(v, t, O(a));
        public static bool Toggle(bool v, GUIContent t) => GL.Toggle(v, t, None);
        public static bool Toggle(bool v, GUIContent t, GUILayoutOption a) => GL.Toggle(v, t, O(a));
        public static bool Toggle(bool v, GUIContent t, GUIStyle s) => GL.Toggle(v, t, s, None);

        public static string TextField(string t, GUILayoutOption a) => GL.TextField(t, O(a));
        public static float HorizontalSlider(float v, float from, float to, GUILayoutOption a) => GL.HorizontalSlider(v, from, to, O(a));
        public static float HorizontalSlider(float v, float from, float to, GUILayoutOption a, GUILayoutOption b) => GL.HorizontalSlider(v, from, to, O(a, b));

        // ---------------------------------------------------------------- a row placed by hand

        private static GUIStyle _row;
        private static GUISkin _rowOf;
        private static float _label, _button, _text, _slide;

        /// <summary>
        /// The place of one row, as wide as there is room. A slider row is six to eight controls; laid out by Unity it is
        /// a group and as many entries, a thousand bytes each time. Placed by hand in here it is one entry. The parts sit
        /// where GUILayout puts them: 4 apart, from the top, each as high as its style says.
        /// </summary>
        public static Rect Row()
        {
            var k = GUI.skin;
            if (_row == null || _rowOf != k)
            {
                _rowOf = k;
                _row = new GUIStyle { margin = new RectOffset(4, 4, 4, 4) };
                var x = new GUIContent("X");
                _label = k.label.CalcHeight(x, 150f);
                _button = k.button.CalcHeight(x, 22f);
                _text = k.textField.CalcHeight(x, 58f);
                _slide = k.horizontalSlider.CalcHeight(x, 100f);
            }
            float h = Mathf.Max(Mathf.Max(_label, _button), Mathf.Max(_text, _slide));
            return GUILayoutUtility.GetRect(230f, 10000f, h, h, _row, O(Wide));
        }

        public static Rect LabelAt(Rect row, float x, float w) => new Rect(row.x + x, row.y, w, _label);
        public static Rect ButtonAt(Rect row, float x, float w) => new Rect(row.x + x, row.y, w, _button);
        public static Rect TextAt(Rect row, float x, float w) => new Rect(row.x + x, row.y, w, _text);
        public static Rect SliderAt(Rect row, float x, float w) => new Rect(row.x + x, row.y, w, _slide);

        // ---------------------------------------------------------------- labels and texts

        private static readonly GUIContent Content = new GUIContent();

        /// <summary>A label and its tip, for the control drawn next (one object, used over and over).</summary>
        public static GUIContent C(string text, string tip)
        {
            Content.text = text;
            Content.tooltip = tip;
            return Content;
        }

        private struct Parts { public string A, B, C, D; }

        private class PartsEqual : IEqualityComparer<Parts>
        {
            public bool Equals(Parts x, Parts y) => x.A == y.A && x.B == y.B && x.C == y.C && x.D == y.D;
            public int GetHashCode(Parts x)
            {
                unchecked { return ((x.A.GetHashCode() * 31 + x.B.GetHashCode()) * 31 + x.C.GetHashCode()) * 31 + x.D.GetHashCode(); }
            }
        }

        private static readonly Dictionary<Parts, string> Joined = new Dictionary<Parts, string>(new PartsEqual());

        /// <summary>The texts joined: made once, then the same again. Not for texts that are never the same twice.</summary>
        public static string J(string a, string b, string c = "", string d = "")
        {
            var p = new Parts { A = a ?? "", B = b ?? "", C = c ?? "", D = d ?? "" };
            string s;
            if (Joined.TryGetValue(p, out s)) return s;
            if (Joined.Count > 6000) Joined.Clear();
            return Joined[p] = string.Concat(p.A, p.B, p.C, p.D);
        }

        private struct Num { public float V; public string F, S; }
        private static readonly Num[] Nums = new Num[1024];

        /// <summary>A number as text: the same one again while the number stays.</summary>
        public static string N(float v, string f)
        {
            int h;
            unchecked { h = v.GetHashCode() * 486187739 + f.Length * 16777619 + f[f.Length - 1]; h ^= h >> 15; }
            h &= Nums.Length - 1;
            if (Nums[h].S == null || !Nums[h].V.Equals(v) || Nums[h].F != f) Nums[h] = new Num { V = v, F = f, S = v.ToString(f, CultureInfo.InvariantCulture) };
            return Nums[h].S;
        }

        private static readonly string[] Ints = new string[2048];

        public static string I(int v)
        {
            if (v < -1 || v >= Ints.Length - 1) return N(v, "F0");
            return Ints[v + 1] ?? (Ints[v + 1] = v.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The name of the box being typed in, asked for once an event: Unity makes a new text each time.</summary>
        public static string Focused = "";

        public static void NewEvent()
        {
            Focused = GUIUtility.keyboardControl == 0 ? "" : GUI.GetNameOfFocusedControl();
        }
    }
}
