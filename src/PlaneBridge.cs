// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Picks up plane colliders from the DynamicBone Plane Collider plugin.
    ///
    /// Reflection rather than an assembly reference, so the fluid loads and runs whether or not
    /// that plugin is installed. Plane state is snapshotted once per step into plain structs -
    /// calling across reflection per particle would cost far more than the collision maths.
    ///
    /// The scene is only rescanned periodically. FindObjectsOfType walks every object in the
    /// scene, which is far too expensive to do sixty times a second for something that changes
    /// when a user adds an item.
    /// </summary>
    internal static class PlaneBridge
    {
        private const string TypeName = "PlaneCollider.DynamicBonePlane";
        private const float RescanInterval = 5f;

        private static Type _type;
        private static bool _searched;

        private static FieldInfo _enabled, _face, _infinite, _twoSided, _surfaceOffset, _strength;
        private static PropertyInfo _normal;

        private static readonly List<Component> _found = new List<Component>();
        private static float _nextScan;
        private static int _seen = -1;

        public static bool Available
        {
            get
            {
                Resolve();
                return _type != null;
            }
        }

        public static int Count => _found.Count;

        private static void Resolve()
        {
            if (_searched) return;
            _searched = true;

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                _type = assembly.GetType(TypeName, false);
                if (_type != null) break;
            }
            if (_type == null) return;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            _enabled = _type.GetField("Enabled", flags);
            _face = _type.GetField("Face", flags);
            _infinite = _type.GetField("Infinite", flags);
            _twoSided = _type.GetField("TwoSided", flags);
            _surfaceOffset = _type.GetField("SurfaceOffset", flags);
            _strength = _type.GetField("Strength", flags);
            _normal = _type.GetProperty("Normal", flags);

            GooPlugin.Log.LogInfo("Plane Collider found — its planes will affect the fluid.");
        }

        /// <summary>Appends every active plane in the scene, in world space.</summary>
        public static void Collect(List<GooPlane> into)
        {
            Resolve();
            if (_type == null) return;

            if (Time.realtimeSinceStartup >= _nextScan || _seen != GooSystem.ObjectsVersion)
            {
                _nextScan = Time.realtimeSinceStartup + RescanInterval;
                _seen = GooSystem.ObjectsVersion;
                _found.Clear();
                foreach (var component in UnityEngine.Object.FindObjectsOfType(_type))
                    if (component is Component c) _found.Add(c);
            }

            for (int i = _found.Count - 1; i >= 0; i--)
            {
                var plane = _found[i];
                if (plane == null) { _found.RemoveAt(i); continue; }
                if (!plane.gameObject.activeInHierarchy) continue;

                if (_enabled != null && !(bool)_enabled.GetValue(plane)) continue;

                var normal = _normal != null
                    ? (Vector3)_normal.GetValue(plane, null)
                    : plane.transform.up;

                float offset = _surfaceOffset != null ? (float)_surfaceOffset.GetValue(plane) : 0f;
                float strength = _strength != null ? (float)_strength.GetValue(plane) : 1f;
                bool infinite = _infinite == null || (bool)_infinite.GetValue(plane);
                bool twoSided = _twoSided != null && (bool)_twoSided.GetValue(plane);

                Tangents(plane.transform, FaceOf(plane),
                    out var axisA, out var axisB, out float halfA, out float halfB);

                into.Add(new GooPlane
                {
                    Point = plane.transform.position + normal * offset,
                    Normal = normal,
                    Strength = Mathf.Clamp01(strength),
                    Infinite = infinite,
                    TwoSided = twoSided,
                    AxisA = axisA,
                    AxisB = axisB,
                    HalfA = halfA,
                    HalfB = halfB,
                });
            }
        }

        private static int FaceOf(Component plane)
            => _face != null ? Convert.ToInt32(_face.GetValue(plane)) : 0;

        /// <summary>
        /// The two in-surface axes and their half extents, mirroring how the plane plugin derives
        /// them from the host object's scale. A finite plane that ignored these would behave like
        /// an infinite one and stop the fluid nowhere near where the surface is drawn.
        /// </summary>
        private static void Tangents(Transform t, int face,
            out Vector3 a, out Vector3 b, out float halfA, out float halfB)
        {
            var s = t.lossyScale;
            switch (face)
            {
                case 2:     // Forward
                case 3:     // Back
                    a = t.right; b = t.up;
                    halfA = s.x * 0.5f; halfB = s.y * 0.5f;
                    break;
                case 4:     // Right
                case 5:     // Left
                    a = t.up; b = t.forward;
                    halfA = s.y * 0.5f; halfB = s.z * 0.5f;
                    break;
                default:    // Up / Down
                    a = t.right; b = t.forward;
                    halfA = s.x * 0.5f; halfB = s.z * 0.5f;
                    break;
            }
        }
    }
}
