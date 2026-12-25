// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>A point with a direction that follows a Studio item or folder.</summary>
    internal class Place
    {
        public int Key = -1;              // Studio object
        public int Axis = 3;              // 0 +X 1 -X 2 +Y 3 -Y 4 +Z 5 -Z
        public Vector3 Offset;            // in the object's frame
        public float Pitch, Yaw;

        // where it is this frame
        [NonSerialized] public bool Ok;
        [NonSerialized] public Vector3 Pos, Dir, Up, Vel;      // Dir: the way goo leaves it
        [NonSerialized] public Vector3 Was;                    // where it was the frame before
        [NonSerialized] private Vector3 _last;
        [NonSerialized] private bool _hasLast;

        public bool IsSet => Key >= 0;

        public static ObjectCtrlInfo Lookup(int key)
        {
            var dic = Singleton<Studio.Studio>.Instance?.dicObjectCtrl;
            return dic != null && key >= 0 && dic.TryGetValue(key, out var oci) ? oci : null;
        }

        public static int KeyOf(ObjectCtrlInfo oci) => oci?.objectInfo != null ? oci.objectInfo.dicKey : -1;

        /// <summary>Items and folders only.</summary>
        public static bool Usable(ObjectCtrlInfo oci) => oci is OCIItem || oci is OCIFolder;

        public static Transform RootOf(ObjectCtrlInfo oci) => Usable(oci) ? oci.guideObject?.transformTarget : null;

        public static string NameOf(int key)
        {
            var oci = Lookup(key);
            return oci == null ? "(missing)" : oci.treeNodeObject != null ? oci.treeNodeObject.textName : "#" + key;
        }

        public string Label => IsSet ? NameOf(Key) : "none";

        /// <summary>Works out where it is. Once per frame, after everything has moved.</summary>
        public void Evaluate(float dt)
        {
            var t = RootOf(Lookup(Key));
            Ok = t != null;
            if (!Ok) { _hasLast = false; return; }
            Vector3 l = Axis == 0 ? Vector3.right : Axis == 1 ? Vector3.left : Axis == 2 ? Vector3.up : Axis == 3 ? Vector3.down : Axis == 4 ? Vector3.forward : Vector3.back;
            var q = t.rotation;
            Dir = (q * (Quaternion.Euler(Pitch, Yaw, 0f) * l)).normalized;
            Up = q * (Axis == 2 || Axis == 3 ? Vector3.forward : Vector3.up);
            if (Time.realtimeSinceStartup > _tieLook || !ReferenceEquals(t.parent, _parent)) { _parent = t.parent; _tieLook = Time.realtimeSinceStartup + 1f; _tie = TiedTo.Of(t); _onBody = t.GetComponentInParent<ChaControl>() != null; }
            Vector3 pos = t.position + q * Offset;
            if (_tie.Is)
            {
                Vector3 d = _tie.Behind;
                // a constraint that was just made, or is being eased in
                if (d.sqrMagnitude < 0.15f * 0.15f) pos += d;
            }
            // 0.16.0: what moved it at the end of the last frame (Squish, Jiggle) will move it again
            _raw = pos;
            if (_offFrame == Time.frameCount - 1) pos += _off;
            _rawFrame = Time.frameCount;
            Vector3 raw = _hasLast && dt > 1e-5f && (pos - _last).sqrMagnitude < 0.25f * 0.25f ? Vector3.ClampMagnitude((pos - _last) / dt, 6f) : Vector3.zero;
            // over a moment, so a shake is not a speed
            Vel = _hasLast ? Vector3.Lerp(Vel, raw, 1f - Mathf.Exp(-dt / 0.05f)) : Vector3.zero;
            Was = _hasLast ? _last : pos;
            // a jump (a loop starting over, a scrub) is not a path to lay goo along
            if ((pos - Was).sqrMagnitude > 0.25f * 0.25f) Was = pos;
            _last = pos;
            _hasLast = true;
            Pos = pos;
        }

        private TiedTo.Tie _tie;
        private float _tieLook;
        /// <summary>It goes with a bone (tied by a constraint, or hung on a character), so it may be moved late.</summary>
        public bool Tied => _tie.Is || _onBody;
        private bool _onBody;
        private Transform _parent;       // hung on something else: looked at at once
        private Vector3 _raw, _off;
        private int _rawFrame = -10, _offFrame = -10;

        /// <summary>The bone it is tied to was moved after this frame's goo was worked out: the source goes along.</summary>
        public void Late()
        {
            if (!Ok || !Tied) return;
            var t = RootOf(Lookup(Key));
            if (t == null) return;
            Vector3 d = _tie.Is ? _tie.Behind : Vector3.zero;
            if (d.sqrMagnitude >= 0.15f * 0.15f) { if (!_onBody) return; d = Vector3.zero; }
            Pos = t.position + t.rotation * Offset + d;
            if (_rawFrame == Time.frameCount) { _off = Pos - _raw; _offFrame = Time.frameCount; }
        }

        public void Set(ObjectCtrlInfo oci)
        {
            Key = Usable(oci) ? KeyOf(oci) : -1;
            Forget();
        }

        public void Forget() { _hasLast = false; Ok = false; _tieLook = 0f; _tie = new TiedTo.Tie(); _onBody = false; _offFrame = -10; }

        public void CopyTo(Place to)
        {
            to.Key = Key; to.Axis = Axis; to.Offset = Offset; to.Pitch = Pitch; to.Yaw = Yaw;
            to.Forget();
        }

        /// <summary>Sideways directions of it, for outlets.</summary>
        public void Frame(out Vector3 right, out Vector3 fwd)
        {
            right = Vector3.Cross(Up, Dir);
            if (right.sqrMagnitude < 1e-5f) right = Vector3.Cross(Vector3.right, Dir);
            if (right.sqrMagnitude < 1e-5f) right = Vector3.Cross(Vector3.forward, Dir);
            right.Normalize();
            fwd = Vector3.Cross(Dir, right).normalized;
        }

        public static string PathFrom(Transform root, Transform t)
        {
            string s = "";
            for (var at = t; at != null && at != root; at = at.parent) s = s == "" ? at.name : at.name + "/" + s;
            return s;
        }
    }
}
