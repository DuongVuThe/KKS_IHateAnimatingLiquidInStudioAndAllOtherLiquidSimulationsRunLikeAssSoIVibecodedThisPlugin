// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System;
using System.Reflection;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// BubbleBody reshapes a character's skin (dents, jiggle, openings) by writing the vertices of its own copy of the
    /// mesh every frame, in a camera's culling. Goo that lies on that skin reads those vertices again whenever
    /// BubbleBody has written them, and is put onto the skin right after BubbleBody's solve.
    ///
    /// Reflection, so the plugin runs the same without BubbleBody (and in KK, where there is none).
    /// </summary>
    internal static class BubbleBridge
    {
        private static bool _searched;
        private static float _next;
        private static FieldInfo _stamp;
        private static PropertyInfo _will;
        private static MethodInfo _reshapes, _restOf;
        private static readonly object[] _arg = new object[1];

        /// <summary>Called after each BubbleBody solve (also a late one for a picture or export).</summary>
        public static event Action<Camera> Solved;

        public static bool Available { get { Resolve(); return _stamp != null; } }

        private static void Resolve()
        {
            if (_searched) return;
            // plugins load one after the other: looked for again during the first half minute
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 2f;
            Type api = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { api = a.GetType("BubbleBody.Api", false); } catch { api = null; }
                if (api != null) break;
            }
            if (api == null) { if (Time.realtimeSinceStartup > 30f) _searched = true; return; }
            _searched = true;
            const BindingFlags f = BindingFlags.Public | BindingFlags.Static;
            _stamp = api.GetField("MeshStamp", f);
            _will = api.GetProperty("WillSolve", f);
            _reshapes = api.GetMethod("Reshapes", f, null, new[] { typeof(Mesh) }, null);
            var ev = api.GetEvent("Solved", f);
            // newer than the rest (2026-12-22): without it goo is put onto a swapped mesh by where it is, as before
            _restOf = api.GetMethod("RestOf", f, null, new[] { typeof(Mesh) }, null);
            if (_stamp == null || _will == null || _reshapes == null || ev == null)
            {
                // an older BubbleBody: goo lies on its skin as on any other
                _stamp = null;
                GooPlugin.Log.LogInfo("BubbleBody found, but too old to share its skin: goo follows the bones only.");
                return;
            }
            try
            {
                Action<Camera> h = OnSolved;
                ev.AddEventHandler(null, h);
                GooPlugin.Log.LogInfo("BubbleBody found: goo follows its dents and jiggle.");
            }
            catch (Exception e)
            {
                _stamp = null;
                GooPlugin.Log.LogWarning("BubbleBody found, but its skin cannot be followed: " + e.Message);
            }
        }

        private static void OnSolved(Camera cam)
        {
            var h = Solved;
            if (h != null) h(cam);
        }

        /// <summary>Goes up each time BubbleBody wrote its meshes; 0 without BubbleBody.</summary>
        public static int Stamp
        {
            get
            {
                Resolve();
                if (_stamp == null) return 0;
                try { return (int)_stamp.GetValue(null); } catch { return 0; }
            }
        }

        /// <summary>BubbleBody has bodies and has not solved this frame yet.</summary>
        public static bool WillSolve
        {
            get
            {
                Resolve();
                if (_will == null || _stamp == null) return false;
                try { return (bool)_will.GetValue(null, null); } catch { return false; }
            }
        }

        /// <summary>Whether BubbleBody writes this mesh every frame.</summary>
        public static bool Reshapes(Mesh m)
        {
            Resolve();
            if (_reshapes == null || _stamp == null || m == null) return false;
            try { _arg[0] = m; return (bool)_reshapes.Invoke(null, _arg); }
            catch { return false; }
            finally { _arg[0] = null; }
        }

        /// <summary>The points of a mesh BubbleBody writes as they were made, without its dents; null when that cannot be told. Only to be read.</summary>
        public static Vector3[] RestOf(Mesh m)
        {
            Resolve();
            if (_restOf == null || _stamp == null || m == null) return null;
            try { _arg[0] = m; return (Vector3[])_restOf.Invoke(null, _arg); }
            catch { return null; }
            finally { _arg[0] = null; }
        }
    }
}
