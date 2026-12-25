// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Keeps the camera from taking mouse drags, the wheel and its keys while the cursor is over one of our windows.
    ///
    /// The game yields mouse input to its own uGUI but has no idea IMGUI exists. The camera controller stays on:
    /// turning it off also stopped it from applying its data, so Timeline's camera keys froze. Instead its own
    /// conditions (drag, wheel, keys) are wrapped once, and every plugin with this class shares that one wrapper
    /// through the AppDomain, so twenty plugins calling it every frame never stack wrappers.
    ///
    /// Other mods wrap the same conditions, and some wrap again each frame their own is not on top. Ours is put in
    /// again only when it is gone from the chain, not merely covered, or the two would wrap each other every frame
    /// without end.
    /// </summary>
    internal static class CameraGuard
    {
        private const string Slot = "hidrone.CameraGuard.2";
        private static readonly string Me = typeof(CameraGuard).Assembly.GetName().Name;
        private static CameraControl_Ver2 _game;

        // [0] who is over a window (Dictionary<string, bool>), [1..3] Studio camera wrappers, [4..6] game camera wrappers,
        // [7..12] another mod's wrapper last found on top of [1..6] with ours inside it
        private static object[] Shared()
        {
            var s = System.AppDomain.CurrentDomain.GetData(Slot) as object[];
            if (s == null || s.Length < 13)
            {
                s = new object[13];
                s[0] = new System.Collections.Generic.Dictionary<string, bool>();
                System.AppDomain.CurrentDomain.SetData(Slot, s);
            }
            return s;
        }

        private static bool AnyOver(System.Collections.Generic.Dictionary<string, bool> owners)
        {
            foreach (var v in owners.Values) if (v) return true;
            return false;
        }

        /// <summary>Our wrapper i is in the gate whose top is `top`: on top, or inside another mod's wrapper.</summary>
        private static bool Holds(object[] s, int i, System.Delegate top)
        {
            if (top == null || s[i] == null) return false;
            if (ReferenceEquals(top, s[i]) || ReferenceEquals(top, s[i + 6])) return true;
            _visits = 0;
            if (!Within(top, s[i], 0)) return false;
            s[i + 6] = top;
            return true;
        }

        private static int _visits;
        private const System.Reflection.BindingFlags Inst = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        // what a wrapper keeps: the gate it wrapped, held by its closure (or by a closure that closure points to)
        private static bool Within(System.Delegate d, object mine, int depth)
        {
            if (d == null) return false;
            if (ReferenceEquals(d, mine)) return true;
            return d.Target != null && Fields(d.Target, mine, depth);
        }

        private static bool Fields(object o, object mine, int depth)
        {
            if (depth > 24 || ++_visits > 400) return false;
            foreach (var f in o.GetType().GetFields(Inst))
            {
                if (typeof(System.Delegate).IsAssignableFrom(f.FieldType))
                {
                    if (Within(f.GetValue(o) as System.Delegate, mine, depth + 1)) return true;
                }
                else if (f.FieldType.Name.StartsWith("<>"))
                {
                    var v = f.GetValue(o);
                    if (v != null && Fields(v, mine, depth + 1)) return true;
                }
            }
            return false;
        }

        public static void SetSuspended(bool suspend)
        {
            var s = Shared();
            var owners = (System.Collections.Generic.Dictionary<string, bool>)s[0];
            bool was;
            owners.TryGetValue(Me, out was);
            if (suspend || was) owners[Me] = suspend;

            var studio = Singleton<Studio.Studio>.Instance;
            var sc = studio != null ? studio.cameraCtrl : null;
            if (sc != null)
            {
                if (!Holds(s, 1, sc.noCtrlCondition))
                {
                    var prev = sc.noCtrlCondition;
                    Studio.CameraControl.NoCtrlFunc w = () => AnyOver(owners) || (prev != null && prev());
                    sc.noCtrlCondition = w; s[1] = w; s[7] = null;
                }
                if (!Holds(s, 2, sc.zoomCondition))
                {
                    var prev = sc.zoomCondition;
                    Studio.CameraControl.NoCtrlFunc w = () => !AnyOver(owners) && (prev == null || prev());
                    sc.zoomCondition = w; s[2] = w; s[8] = null;
                }
                if (!Holds(s, 3, sc.keyCondition))
                {
                    var prev = sc.keyCondition;
                    Studio.CameraControl.NoCtrlFunc w = () => !AnyOver(owners) && (prev == null || prev());
                    sc.keyCondition = w; s[3] = w; s[9] = null;
                }
                return;
            }
            // outside Studio: the game's own camera
            if (_game == null)
            {
                if (!suspend) return;
                _game = UnityEngine.Object.FindObjectOfType<CameraControl_Ver2>();
                if (_game == null) return;
            }
            if (!Holds(s, 4, _game.NoCtrlCondition))
            {
                var prev = _game.NoCtrlCondition;
                BaseCameraControl_Ver2.NoCtrlFunc w = () => AnyOver(owners) || (prev != null && prev());
                _game.NoCtrlCondition = w; s[4] = w; s[10] = null;
            }
            if (!Holds(s, 5, _game.ZoomCondition))
            {
                var prev = _game.ZoomCondition;
                BaseCameraControl_Ver2.NoCtrlFunc w = () => !AnyOver(owners) && (prev == null || prev());
                _game.ZoomCondition = w; s[5] = w; s[11] = null;
            }
            if (!Holds(s, 6, _game.KeyCondition))
            {
                var prev = _game.KeyCondition;
                BaseCameraControl_Ver2.NoCtrlFunc w = () => !AnyOver(owners) && (prev == null || prev());
                _game.KeyCondition = w; s[6] = w; s[12] = null;
            }
        }
    }
}
