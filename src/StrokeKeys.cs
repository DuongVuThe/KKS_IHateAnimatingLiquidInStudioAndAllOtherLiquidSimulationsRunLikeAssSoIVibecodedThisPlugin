// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.13.0: what a source's FADE BURST is keyed from: a track that moves in and out, and its key at the deepest point.
    /// The track is remembered by what it is (Timeline's own number for it changes from session to session).
    /// </summary>
    internal class StrokeSetup
    {
        public string Owner = "", Id = "", Param = "", Alias = "";
        public int Oci = -1;                     // the object it belongs to, by its scene key
        public float Time;                       // of the key at the deepest point
        public float PushIn = 0.8f, PullOut = 0.2f, Offset, From, To;      // To 0 = to the end
        public bool Invert, Replace = true;

        public bool IsSet => Id != "";

        public string Write()
        {
            System.Func<float, string> f = v => v.ToString("R", CultureInfo.InvariantCulture);
            return string.Join("\t", new[] { Clean(Owner), Clean(Id), Clean(Param), Clean(Alias), Oci.ToString(CultureInfo.InvariantCulture), f(Time), f(PushIn), f(PullOut), f(Offset), f(From), f(To), Invert ? "1" : "0", Replace ? "1" : "0" });
        }

        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');

        public static StrokeSetup Read(string line, System.Func<int, int> map)
        {
            var p = line.Split('\t');
            if (p.Length < 13) return null;
            System.Func<int, float> f = i => { float v; return float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f; };
            int oci = (int)f(4);
            return new StrokeSetup
            {
                Owner = p[0], Id = p[1], Param = p[2], Alias = p[3], Oci = oci >= 0 && map != null ? map(oci) : oci, Time = f(5), PushIn = f(6), PullOut = f(7),
                Offset = f(8), From = f(9), To = f(10), Invert = p[11] == "1", Replace = p[12] == "1",
            };
        }
    }

    /// <summary>
    /// Keys FADE BURST at every stroke of a movement that is already in Timeline, the way Plap Generator keys sounds:
    /// the strokes are found from the track's own keys, so what is written is ordinary keys to move or delete.
    /// Everything here names Timeline's types: nothing is called without Timeline.
    /// </summary>
    internal static class StrokeKeys
    {
        internal struct Sample { public float Time; public Vector3 Value; }

        internal static string Named(global::Timeline.Interpolable i) => string.IsNullOrEmpty(i.alias) ? i.name : i.alias;

        private static string ParamOf(global::Timeline.Interpolable i) => i.parameter != null ? i.parameter.ToString() : "";

        /// <summary>The track and key selected in Timeline, as the movement. Says what it took.</summary>
        public static string TakeSelection(StrokeSetup s, out bool ok)
        {
            ok = false;
            global::Timeline.Interpolable track = null;
            float? at = null;
            foreach (var kv in global::Timeline.Timeline.GetSelectedKeyframes())
            {
                if (kv.Value == null || kv.Value.parent == null) continue;
                track = kv.Value.parent;
                at = kv.Key;
                break;
            }
            if (track == null) return "Select the key at the deepest point in Timeline first.";
            if (Samples(track).Count < 2) return "'" + Named(track) + "' is not a movement with two or more keys (a position, or a number).";
            s.Owner = track.owner ?? ""; s.Id = track.id ?? ""; s.Param = ParamOf(track); s.Alias = Named(track);
            s.Oci = Place.KeyOf(track.oci);
            s.Time = at.Value;
            ok = true;
            return "Movement: " + s.Alias + ", deepest at " + s.Time.ToString("F2") + " s.";
        }

        /// <summary>The track it stands for, in the scene as it is now; null when it is gone.</summary>
        public static global::Timeline.Interpolable Find(StrokeSetup s)
        {
            global::Timeline.Interpolable near = null;
            foreach (var i in global::Timeline.Timeline.GetAllInterpolables(false))
            {
                if (i == null || (i.owner ?? "") != s.Owner || (i.id ?? "") != s.Id || Place.KeyOf(i.oci) != s.Oci || ParamOf(i) != s.Param) continue;
                // two bones may be called the same: then the one named as it was
                if (Named(i) == s.Alias) return i;
                if (near == null) near = i;
            }
            return near;
        }

        public static List<Sample> Samples(global::Timeline.Interpolable t)
        {
            var l = new List<Sample>();
            if (t == null || t.keyframes == null) return l;
            foreach (var kv in t.keyframes)
            {
                object v = kv.Value?.value;
                if (v is Vector3) l.Add(new Sample { Time = kv.Key, Value = (Vector3)v });
                else if (v is float) l.Add(new Sample { Time = kv.Key, Value = new Vector3((float)v, 0f, 0f) });
            }
            return l;
        }

        private static float Part(Vector3 v, int axis) => axis == 0 ? v.x : axis == 1 ? v.y : v.z;

        /// <summary>The axis it moves along most.</summary>
        internal static int Axis(List<Sample> l)
        {
            Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
            foreach (var s in l) { lo = Vector3.Min(lo, s.Value); hi = Vector3.Max(hi, s.Value); }
            Vector3 r = hi - lo;
            return r.x >= r.y && r.x >= r.z ? 0 : r.y >= r.z ? 1 : 2;
        }

        /// <summary>
        /// When each stroke comes in: it must cover PushIn of the way it last went out, and go back out PullOut of it
        /// before the next counts (from Plap Generator's PlapDetector).
        /// </summary>
        internal static List<float> Strokes(List<Sample> l, int axis, float deepest, StrokeSetup s)
        {
            var times = new List<float>();
            if (l.Count < 2) return times;
            float mean = 0f;
            foreach (var x in l) mean += Part(x.Value, axis);
            mean /= l.Count;
            float sign = mean < deepest ? -1f : 1f;
            if (s.Invert) sign = -sign;
            float stroke = 0f, last = 0f;
            bool armed = true;
            foreach (var x in l)
            {
                float d = Mathf.Max(0f, (Part(x.Value, axis) - deepest) * sign);
                if (d > stroke) stroke = d;
                if (armed)
                {
                    if (stroke > 0f && d <= (1f - s.PushIn) * stroke + 1e-6f * stroke)
                    {
                        if (x.Time >= s.From - 1e-4f && (s.To <= 0f || x.Time <= s.To + 1e-4f)) times.Add(x.Time + s.Offset);
                        armed = false;
                        last = stroke;
                        stroke = 0f;
                    }
                }
                else if (d >= s.PullOut * last && d > 0f) armed = true;
            }
            return times;
        }

        /// <summary>Writes a burst at each stroke into the source's Fade burst track. Says what it did.</summary>
        public static string Write(StrokeSetup s, Emitter e, out int count)
        {
            count = 0;
            try
            {
                var t = Find(s);
                if (t == null) return "That movement is not in Timeline any more: select its deepest key and press Use Timeline selection.";
                var l = Samples(t);
                if (l.Count < 2) return "That movement has too few keys.";
                int axis = Axis(l);
                // the key that was picked, or the nearest one left
                var deep = l.OrderBy(x => Mathf.Abs(x.Time - s.Time)).First();
                var times = Strokes(l, axis, Part(deep.Value, axis), s);
                string way = axis == 0 ? "X" : axis == 1 ? "Y" : "Z";
                if (times.Count == 0) return "No strokes found along " + way + ": is the picked key at the deepest point? A lower Min push in finds shallower ones.";
                count = TimelineKeys.Pulses("g_fburst", e.Id, times, s.Replace);
                if (count < 0) { count = 0; return "Timeline has no Fade burst track."; }
                return times.Count + " strokes along " + way + ": " + count + " fade bursts keyed.";
            }
            catch (System.Exception x)
            {
                GooPlugin.Log.LogError("Could not key the strokes: " + x);
                return "Could not key the strokes: " + x.Message;
            }
        }
    }
}
