// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace LiveUI
{
    /// <summary>
    /// Window rows for what the scene reports while it plays (warnings, numbers, progress).
    ///
    /// The rule: playback may change a text or its colour, never the size or place of anything. A line that is only
    /// drawn while something is wrong, or a text that wraps when its numbers grow, pushes everything under it up and
    /// down and the window flickers. So: always draw the row, with a height and width that don't come from the text.
    /// </summary>
    internal static class LiveRow
    {
        private static readonly Dictionary<GUIStyle, GUIStyle[]> Styles = new Dictionary<GUIStyle, GUIStyle[]>();

        private static GUIStyle Of(GUIStyle style, bool wrap)
        {
            if (!Styles.TryGetValue(style, out var pair)) Styles[style] = pair = new GUIStyle[2];
            int i = wrap ? 1 : 0;
            return pair[i] ?? (pair[i] = new GUIStyle(style) { wordWrap = wrap, clipping = TextClipping.Clip });
        }

        private static float Height(GUIStyle style, int lines)
            => style.CalcHeight(new GUIContent(lines > 1 ? "X" + new string('\n', lines - 1) + "X" : "X"), 10000f);

        /// <summary>A row as wide as there is room, in a column or beside other controls, always this many lines high.</summary>
        public static void Text(string text, GUIStyle style, int lines = 1, float maxWidth = 10000f)
        {
            var s = Of(style, lines > 1);
            float h = Height(s, lines);
            GUI.Label(GUILayoutUtility.GetRect(0f, maxWidth, h, h, s, GUILayout.ExpandWidth(maxWidth >= 10000f)), text ?? "", s);
        }

        /// <summary>One line of a fixed width, for a number beside other controls.</summary>
        public static void Cell(string text, GUIStyle style, float width)
        {
            var s = Of(style, false);
            float h = Height(s, 1);
            GUI.Label(GUILayoutUtility.GetRect(width, width, h, h, s, GUILayout.ExpandWidth(false)), text ?? "", s);
        }

        /// <summary>
        /// A row with a button at its end that is only there while it is needed. The button keeps its place and is still
        /// passed over by IMGUI while it can't be seen: leaving it out would renumber the controls after it, and a number
        /// box being typed in would lose the cursor.
        /// </summary>
        public static bool Text(string text, GUIStyle style, int lines, string button, float width, bool shown)
        {
            GUILayout.BeginHorizontal();
            Text(text, style, lines);
            bool was = GUI.enabled; var colour = GUI.color;
            if (!shown) { GUI.enabled = false; GUI.color = Color.clear; }
            bool hit = GUILayout.Button(button, GUILayout.Width(width));
            GUI.enabled = was; GUI.color = colour;
            GUILayout.EndHorizontal();
            return hit && shown;
        }
    }

    /// <summary>The highest value of the last second, so a warning doesn't blink with every thrust.</summary>
    internal class HeldValue
    {
        private float _value, _at = -100f;
        public float Of(float now, float seconds = 1f)
        {
            if (now >= _value || Time.unscaledTime - _at > seconds) { _value = now; _at = Time.unscaledTime; }
            return _value;
        }
    }

    /// <summary>The last message, kept for a second after it is gone.</summary>
    internal class HeldText
    {
        private string _text = "";
        private float _at = -100f;
        public string Of(string now, float seconds = 1f)
        {
            if (!string.IsNullOrEmpty(now)) { _text = now; _at = Time.unscaledTime; }
            else if (Time.unscaledTime - _at > seconds) _text = "";
            return _text;
        }
        public void Clear() { _text = ""; }
    }
}
