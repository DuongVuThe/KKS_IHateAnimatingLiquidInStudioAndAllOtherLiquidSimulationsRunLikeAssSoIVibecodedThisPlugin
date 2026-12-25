// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Writes keys into Timeline. Everything here names Timeline's types, so nothing here is called without Timeline.
    ///
    /// A new track is made by Timeline's own AddInterpolable: its window is drawn from a tree that only that fills.
    /// </summary>
    internal static class TimelineKeys
    {
        private static readonly FieldInfo Models = AccessTools.Field(typeof(global::Timeline.Timeline), "_interpolableModelsDictionary");
        private static readonly MethodInfo Add = AccessTools.Method(typeof(global::Timeline.Timeline), "AddInterpolable", new[] { typeof(global::Timeline.InterpolableModel) });
        private static readonly MethodInfo View = AccessTools.Method(typeof(global::Timeline.Timeline), "UpdateInterpolablesView");

        private static global::Timeline.Timeline Instance()
        {
            BepInEx.PluginInfo info;
            return Chainloader.PluginInfos.TryGetValue(TimelineClock.TimelineGuid, out info) ? info?.Instance as global::Timeline.Timeline : null;
        }

        /// <summary>Redraws the list of tracks: Timeline itself only does that when another object is selected.</summary>
        public static void Refresh()
        {
            try { global::Timeline.Timeline.RefreshInterpolablesList(); }
            catch { }
        }

        /// <summary>The track of this goo, or of all goo (em = -1); made when there is none yet.</summary>
        private static global::Timeline.Interpolable Track(string id, int em, bool make)
        {
            foreach (var i in global::Timeline.Timeline.GetAllInterpolables(false))
                if (i != null && i.owner == GooInterpolables.Owner && i.id == id && (em < 0 || (i.parameter is int && (int)i.parameter == em))) return i;
            if (!make) return null;
            var t = Instance();
            var dic = t != null && Models != null ? Models.GetValue(t) as IDictionary : null;
            if (dic == null || Add == null) return null;
            global::Timeline.InterpolableModel model = null;
            foreach (DictionaryEntry e in dic)
            {
                if (!(e.Value is IEnumerable)) continue;
                foreach (var m in (IEnumerable)e.Value)
                {
                    var q = m as global::Timeline.InterpolableModel;
                    if (q != null && q.owner == GooInterpolables.Owner && q.id == id) model = q;
                }
            }
            if (model == null) return null;
            // a slider that is not picked is offered while its track is made
            GooInterpolables.Making = id;
            try { Add.Invoke(t, new object[] { model }); }
            finally { GooInterpolables.Making = null; }
            return Track(id, em, false);
        }

        /// <summary>
        /// Keys a slow picture jumped over: 1 and back to 0 between two pictures. Timeline shows only what holds at the
        /// picture itself, so on screen such a squirt would be missing while an export has it.
        /// </summary>
        public static void Skipped(GooSystem s, float was, float now, bool wrapped, string only = null)
        {
            foreach (var i in global::Timeline.Timeline.GetAllInterpolables(false))
            {
                if (i == null || i.owner != GooInterpolables.Owner || !i.enabled || (only != null && i.id != only)) continue;
                Trigger t;
                if (i.id == "clearall") t = s.ClearAll;
                else
                {
                    if (!(i.parameter is int)) continue;
                    if (i.id != "g_squirt" && i.id != "g_burst" && i.id != "g_fburst" && i.id != "g_calm" && i.id != "g_between" && i.id != "g_clear" && i.id != "g_foam") continue;
                    var e = s.ById((int)i.parameter);
                    if (e == null) continue;
                    t = i.id == "g_squirt" ? e.Squirt : i.id == "g_burst" ? e.Burst : i.id == "g_fburst" ? e.FadeBurst : i.id == "g_calm" ? e.Calm : i.id == "g_between" ? e.Between : i.id == "g_foam" ? e.Foam : e.Clear;
                }
                if (wrapped ? Pulse(i, was, float.MaxValue) || Pulse(i, -1f, now) : Pulse(i, was, now)) t.Press();
            }
        }

        private static bool Pulse(global::Timeline.Interpolable t, float after, float until)
        {
            bool before = false, up = false;
            foreach (var k in t.keyframes)
            {
                if (k.Key > until) return false;
                bool on = k.Value.value is float && (float)k.Value.value > 0.5f;
                if (k.Key > after)
                {
                    if (on && !before) up = true;
                    else if (!on && up) return true;
                }
                before = on;
            }
            // to the end of the loop: nothing follows that would show it
            return up && until == float.MaxValue;
        }

        /// <summary>
        /// Keys a trigger at each of these times (1, and back to 0 before the next), wrapped into Timeline's length.
        /// `replace`: the track's other keys go first. How many were keyed; -1 = there is no such track.
        /// </summary>
        public static int Pulses(string id, int em, System.Collections.Generic.List<float> times, bool replace)
        {
            var t = Track(id, em, true);
            if (t == null) return -1;
            float dur = Mathf.Max(0.02f, global::Timeline.Timeline.duration);
            var at = new System.Collections.Generic.List<float>();
            foreach (float x in times) at.Add(x >= 0f && x < dur ? x : Mathf.Repeat(x, dur));
            at.Sort();
            for (int i = at.Count - 1; i > 0; i--) if (at[i] - at[i - 1] < 0.01f) at.RemoveAt(i);
            if (replace) t.keyframes.Clear();
            for (int i = 0; i < at.Count; i++)
            {
                float next = i + 1 < at.Count ? at[i + 1] : dur, off = at[i] + Mathf.Min(0.1f, 0.5f * (next - at[i]));
                foreach (float k in new System.Collections.Generic.List<float>(t.keyframes.Keys))
                    if (k > at[i] - 0.005f && k < off + 0.005f && !(i > 0 && k <= at[i - 1] + 0.1f)) t.keyframes.Remove(k);
                if (i == 0 && at[0] > 0.005f && (t.keyframes.Count == 0 || t.keyframes.Keys[0] > at[0])) Set(t, 0f, 0f);
                Set(t, at[i], 1f);
                Set(t, off, 0f);
            }
            View?.Invoke(Instance(), null);
            Refresh();
            return at.Count;
        }

        private static void Set(global::Timeline.Interpolable t, float time, float value)
        {
            t.keyframes[time] = new global::Timeline.Keyframe(value, t, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        }

        /// <summary>
        /// Keys a trigger (1 at the cursor, 0 a moment later) or, with `state`, a switch as it is now; with `slider`, that
        /// value, gliding to and from the keys beside it. Says what it did.
        /// </summary>
        public static string Key(string id, int em, string name, float? state, bool slider = false)
        {
            try
            {
                float at = global::Timeline.Timeline.playbackTime % Mathf.Max(0.01f, global::Timeline.Timeline.duration);
                // a key that is a hair away would be one too many
                var t = Track(id, em, true);
                if (t == null) return "Timeline has no track for " + name + ".";
                foreach (float k in new System.Collections.Generic.List<float>(t.keyframes.Keys))
                    if (Mathf.Abs(k - at) < 0.005f || (state == null && k > at && k < at + 0.095f)) t.keyframes.Remove(k);
                bool first = t.keyframes.Count == 0 || t.keyframes.Keys[0] > at;
                // a switch is off before its first key; a slider simply holds its first value
                if (first && at > 0.005f && !slider) Set(t, 0f, 0f);
                Set(t, at, state ?? 1f);
                if (state == null) Set(t, at + 0.1f, 0f);
                View?.Invoke(Instance(), null);
                Refresh();
                return name + " keyed at " + at.ToString("F2") + " s" + (slider ? " (" + state.Value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + ")" : state != null ? (state.Value > 0.5f ? " (on)" : " (off)") : "") + ".";
            }
            catch (System.Exception e)
            {
                GooPlugin.Log.LogError("Could not key " + name + ": " + e);
                return "Could not key " + name + ": " + e.Message;
            }
        }
    }
}
