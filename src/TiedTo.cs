// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// What NodesConstraints has tied an object to.
    ///
    /// A constraint is worked out in Update and in the middle of LateUpdate; bones that something moves later leave the
    /// object behind for that frame. The place it belongs is read from the bone itself.
    /// </summary>
    internal static class TiedTo
    {
        private const string Guid = "com.joan6694.illusionplugins.nodesconstraints";
        private static bool _looked;
        private static object _plugin;
        private static FieldInfo _list, _enabled, _position, _parent, _child, _offset, _locks, _damp, _mirror, _factor;

        private static bool Find()
        {
            if (_looked) return _list != null;
            _looked = true;
            BepInEx.PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue(Guid, out info) || info == null || info.Instance == null) return false;
            _plugin = info.Instance;
            var f = AccessTools.Field(_plugin.GetType(), "_constraints");
            var t = AccessTools.Inner(_plugin.GetType(), "Constraint");
            if (f == null || t == null) return false;
            _enabled = AccessTools.Field(t, "enabled"); _position = AccessTools.Field(t, "position");
            _parent = AccessTools.Field(t, "parentTransform"); _child = AccessTools.Field(t, "childTransform"); _offset = AccessTools.Field(t, "positionOffset");
            _locks = AccessTools.Field(t, "positionLocks"); _damp = AccessTools.Field(t, "positionDamp"); _mirror = AccessTools.Field(t, "mirrorPosition"); _factor = AccessTools.Field(t, "positionChangeFactor");
            if (_enabled == null || _position == null || _parent == null || _child == null || _offset == null) return false;
            _list = f;
            return true;
        }

        internal struct Tie
        {
            public Transform Parent, Child;
            public Vector3 Offset;
            public bool Is => Parent != null && Child != null;
            /// <summary>How far the object is from where it belongs.</summary>
            public Vector3 Behind => Parent.TransformPoint(Offset) - Child.position;
        }

        /// <summary>The plain position constraint this object, or one it is parented under, hangs on.</summary>
        public static Tie Of(Transform t)
        {
            var none = new Tie();
            try
            {
                if (t == null || !Find()) return none;
                var l = _list.GetValue(_plugin) as IEnumerable;
                if (l == null) return none;
                foreach (var c in l)
                {
                    if (c == null || !(bool)_enabled.GetValue(c) || !(bool)_position.GetValue(c)) continue;
                    var child = _child.GetValue(c) as Transform;
                    var parent = _parent.GetValue(c) as Transform;
                    if (child == null || parent == null || !(t == child || t.IsChildOf(child))) continue;
                    // anything but a plain one is left as the plugin does it
                    if (_damp != null && System.Convert.ToSingle(_damp.GetValue(c)) > 0f) continue;
                    if (_mirror != null && (bool)_mirror.GetValue(c)) continue;
                    if (_factor != null && Mathf.Abs(System.Convert.ToSingle(_factor.GetValue(c)) - 1f) > 1e-4f) continue;
                    if (_locks != null && !AllOn(_locks.GetValue(c))) continue;
                    return new Tie { Parent = parent, Child = child, Offset = (Vector3)_offset.GetValue(c) };
                }
            }
            catch (System.Exception e)
            {
                GooPlugin.Log.LogWarning("Constraints cannot be read: " + e.Message);
                _list = null;
            }
            return none;
        }

        private static bool AllOn(object locks)
        {
            if (locks == null) return true;
            foreach (var n in new[] { "x", "y", "z" })
            {
                var f = AccessTools.Field(locks.GetType(), n);
                if (f != null && f.FieldType == typeof(bool) && !(bool)f.GetValue(locks)) return false;
            }
            return true;
        }
    }
}
