// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 1.0.4: how a balloon (BALLOON SKIN) hangs and swings: a soft body held at its opening. Its own weight and that of the
    /// goo pull it down, each push of goo straightens and lengthens it for a moment, and it is thrown about with its item.
    ///
    /// The swing is in the scene, not in the picture: going round it with the camera changes nothing. What is seen of it in
    /// the shape's plane goes into the shape: it tips over at its neck (FillLine), and Length and widths change. With all its sliders at 0 nothing is changed.
    /// </summary>
    internal sealed class FillSway
    {
        /// <summary>How it is bent: round which axis in the scene, and how far, rad; from its opening to its far end.</summary>
        public Vector3 A, AV;
        /// <summary>How much longer it is, as a part of its length.</summary>
        public float L, LV;
        /// <summary>How much longer the weight has drawn its neck, as a part of its length.</summary>
        public float D, DV;
        /// <summary>How many times bigger it has swollen.</summary>
        public float Big = 1f;
        /// <summary>How hard goo comes in now, 0..1.</summary>
        public float Jet;
        /// <summary>How far the far end hangs lower than the opening, times what the goo weighs.</summary>
        public float Heavy;

        private bool _has;
        private Vector3 _y, _acc;
        private float _jet, _bob;

        /// <summary>What it is set to, in one frame.</summary>
        public struct Set { public float Sag, Weight, Push, Bounce, Speed, Firm, Follow, Swells, Bob, Neck, Draw, Press, Turns, Less, Backs, Rests; public Vector3 Y, X, Side, Down; public float Pull; }

        public static bool Moves(Emitter e) => e[Pm.BsSag] != 0f || e[Pm.BsWeight] != 0f || e[Pm.BsPush] != 0f || e[Pm.BsFollow] != 0f || e[Pm.BsBob] != 0f || e[Pm.BsHit] > 0.5f;

        /// <summary>It is as if it had always hung there.</summary>
        public void Forget() { _has = false; }

        public void Write(System.IO.BinaryWriter w) { W(w, A); W(w, AV); w.Write(L); w.Write(LV); w.Write(Big); w.Write(_jet); w.Write(Heavy); w.Write(_bob); w.Write(D); w.Write(DV); }
        private static void W(System.IO.BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        public void Read(System.IO.BinaryReader r, Vector3 y)
        {
            A = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); AV = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            L = r.ReadSingle(); LV = r.ReadSingle(); Big = r.ReadSingle(); _jet = r.ReadSingle(); Heavy = r.ReadSingle(); _bob = r.ReadSingle(); D = r.ReadSingle(); DV = r.ReadSingle();
            _y = y; _has = true;
        }

        /// <summary>Once per frame: its item was turned, so that its aim is `y` now, and was sped up by `acc`, m/s2.</summary>
        public void Moved(Vector3 y, Vector3 acc, float follow)
        {
            _acc = Vector3.ClampMagnitude(acc * (follow / 9.81f), 5f);
            if (_has && (y - _y).sqrMagnitude > 1e-12f)
            {
                Quaternion q = Quaternion.FromToRotation(_y, y);
                A = q * A; AV = q * AV;
                // the far end stays behind
                Vector3 ax = Vector3.Cross(_y, y);
                float s = ax.magnitude;
                if (s > 1e-6f) A -= ax * (Mathf.Min(1.2f, Mathf.Atan2(s, Vector3.Dot(_y, y))) * follow / s);
                A = Vector3.ClampMagnitude(A - y * Vector3.Dot(A, y), Most);
            }
            _y = y;
        }

        private const float Most = 3.1f;

        /// <summary>`full`: how full it is, 0..1.</summary>
        public void Step(ref Set s, float full, float dt)
        {
            float big = 1f + (s.Swells - 1f) * full;
            if (!_has)
            {
                // it has hung there for long
                _has = true; _y = s.Y; A = AV = Vector3.zero; L = LV = D = DV = 0f; _jet = 0f; _bob = 0f; Big = big; _acc = Vector3.zero;
                float bounce = s.Bounce, bob = s.Bob, press = s.Press; s.Bounce = 0f; s.Bob = 0f; s.Press = 0f;
                for (int i = 0; i < 240; i++) Swing(ref s, full, 1f / 120f);
                s.Bounce = bounce; s.Bob = bob; s.Press = press; AV = Vector3.zero; LV = DV = 0f;
                return;
            }
            Big += (big - Big) * (1f - Mathf.Exp(-dt * 9f));
            if (Mathf.Abs(big - Big) < 1e-4f) Big = big;
            // a push is felt at once, and is gone a little later
            _jet = Jet > _jet ? Mathf.Lerp(_jet, Jet, 1f - Mathf.Exp(-dt * 60f)) : Mathf.Lerp(_jet, Jet, 1f - Mathf.Exp(-dt * 14f));
            if (_jet < 1e-3f) _jet = 0f;
            const int Sub = 4;
            _b0 = Vector3.Dot(A, Vector3.Cross(s.Y, s.X));
            for (int i = 0; i < Sub; i++) Swing(ref s, full, dt / Sub);
            // it lies still: the goo in it may rest too
            if (Jet == 0f && AV.sqrMagnitude < 1e-6f && LV * LV < 1e-7f && DV * DV < 1e-7f && _acc.sqrMagnitude < 1e-6f) { if (++_calm > 30) { AV = Vector3.zero; LV = DV = 0f; } }
            else _calm = 0;
        }

        private int _calm;
        private float _b0;

        private void Swing(ref Set s, float full, float h)
        {
            float ang = A.magnitude;
            // the way its body points: what bends is its neck
            Vector3 dir = ang > 1e-5f ? Quaternion.AngleAxis((1f - 0.5f * s.Neck) * ang * Mathf.Rad2Deg, A / ang) * s.Y : s.Y;
            float heavy = 3f * s.Weight * full, w = 12.6f * s.Speed / Mathf.Sqrt(1f + 0.7f * heavy);
            Vector3 g = s.Down * ((3f * s.Sag + heavy) * s.Pull) - _acc;
            Vector3 turn = Vector3.Cross(dir, g);
            // stood on end it would not know where to fall
            float up = -Vector3.Dot(dir, s.Down) * Mathf.Sign(s.Pull);
            if (up > 0.95f) turn += s.Side * (0.08f * (up - 0.95f) / 0.05f * (3f * s.Sag + heavy));
            // the limper, the less it stands up by itself
            float push = s.Push * _jet, firm = Mathf.Max(0.04f, (1f - 0.95f * s.Sag) * (1f - 0.95f * s.Weight * full)) + 4f * s.Firm * full * full + 5f * push;
            float damp = Mathf.Lerp(1f, 0.07f, s.Bounce);
            // by itself, as fast as it likes to swing
            if (s.Bob > 0f)
            {
                float own = w * Mathf.Sqrt(firm);
                _bob = Mathf.Repeat(_bob + own * h, 2f * Mathf.PI);
                turn += s.Side * (0.9f * s.Bob * (1f - full) * 2f * damp * Mathf.Sqrt(firm) * Mathf.Sin(_bob));
            }
            // what it lies on, or what is pressed into it, holds against it
            Vector3 axis = Vector3.Cross(s.Y, s.X);
            float lean = 0f;
            if (s.Press > 0f && s.Less > 0f)
            {
                lean = s.Turns - s.Less * (Vector3.Dot(A, axis) - _b0);
                if (lean * s.Turns < 0f) lean = 0f;
                turn += axis * (s.Press * lean);
                AV -= axis * (Vector3.Dot(AV, axis) * (1f - Mathf.Exp(-h * w * 0.8f * Mathf.Sqrt(s.Press * s.Less))));
            }
            Vector3 acc = (turn - A * firm) * (w * w) - AV * (2f * damp * w * Mathf.Sqrt(firm));
            AV += acc * h;
            if (s.Press > 0f && s.Less > 0f)
            {
                // squeezed out from under something it slides out; it is not shot out faster than its skin could follow
                float v = Vector3.Dot(AV, axis), top = 4f;
                if (Mathf.Abs(v) > top) AV -= axis * (v - Mathf.Sign(v) * top);
            }
            A += AV * h;
            A -= s.Y * Vector3.Dot(A, s.Y); AV -= s.Y * Vector3.Dot(AV, s.Y);
            if (A.sqrMagnitude > Most * Most) { A = Vector3.ClampMagnitude(A, Most); AV *= 0.5f; }
            // longer while it is pushed, and by its own weight when it hangs
            float want = 0.45f * push + 0.05f * Vector3.Dot(g, dir) / Mathf.Max(0.5f, firm) + Mathf.Clamp(0.5f * s.Press * s.Backs, -0.35f, 0.2f), wl = 1.7f * w, dl = Mathf.Lerp(1f, 0.22f, s.Bounce);
            LV += ((want - L) * wl * wl - 2f * dl * wl * LV) * h;
            L = Mathf.Clamp(L + LV * h, -0.35f, 1.2f);
            // what hangs on its neck draws it out, and less when it lies on something
            float hangs = heavy * s.Pull * Vector3.Dot(dir, s.Down) * (1f - s.Rests) + 0.25f * push;
            want = s.Draw * (hangs > 0f ? 1.1f * hangs / (1f + 0.45f * hangs) : 0f);
            DV += ((want - D) * wl * wl - 2f * dl * wl * DV) * h;
            D = Mathf.Clamp(D + DV * h, 0f, 4f);
            Heavy = heavy * s.Pull * Vector3.Dot(dir, s.Down);
        }

        /// <summary>What it does to the shape in its plane.</summary>
        public struct Seen { public float Bend, Long, Drawn, W1, W2, W3, W4; public static Seen None => new Seen { Long = 1f, W1 = 1f, W2 = 1f, W3 = 1f, W4 = 1f }; }

        /// <summary>What is seen of it in the plane of `x` (sideways) and `y`.</summary>
        public Seen From(Vector3 x, Vector3 y)
        {
            float thin = 1f / Mathf.Sqrt(1f + L), low = Mathf.Clamp(Heavy, -1.5f, 1.5f);
            // goo gathers where it is lowest
            return new Seen { Bend = Vector3.Dot(A, Vector3.Cross(y, x)) * Mathf.Rad2Deg, Long = 1f + L, Drawn = D < 1e-4f ? 0f : D, W1 = thin * (1f - 0.12f * low), W2 = thin, W3 = thin * (1f + 0.07f * low), W4 = thin * (1f + 0.16f * low) };
        }

        /// <summary>The shape with it; `big`: the opening stays as wide as it is while all else swells.</summary>
        public static void Put(ref FillCfg c, ref Seen s, float big)
        {
            c.Tip = Mathf.Abs(s.Bend) < 0.02f ? 0f : Mathf.Clamp(s.Bend, -180f, 180f);
            c.Drawn = s.Drawn;
            c.Length *= s.Long * (1f + s.Drawn);
            c.W0 /= big; c.W1 *= s.W1; c.W2 *= s.W2; c.W3 *= s.W3; c.W4 *= s.W4;
        }
    }
}
