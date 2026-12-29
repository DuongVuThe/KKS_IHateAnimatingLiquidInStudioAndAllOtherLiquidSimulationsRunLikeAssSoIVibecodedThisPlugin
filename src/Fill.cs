// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.23.0: FILL of one source: goo pumped into a flat, unseen shape whose opening is at the source. This is where the
    /// shape's plane lies in the scene, what is being pumped, and what comes out again; the goo itself is FillSim.
    /// </summary>
    internal sealed class Fill
    {
        public readonly Emitter E;
        public FillSim Sim;                  // made when it is first used
        public FillDraw Drawn;

        public Fill(Emitter e) { E = e; }

        public bool Any => Sim != null && (Sim.Count > 0 || (Sim.Given && Sim.AirN > 0));
        public bool Busy => _shots.Count > 0;
        public int Fired;
        /// <summary>For the tests: time and number of its steps.</summary>
        public long Ticks, DrawTicks; public int Stepped, Built;

        // ------------------------------------------------------------------ the plane

        public Vector3 At, X = Vector3.right, Y = Vector3.up;      // the opening, sideways, inwards; as drawn
        private Vector3 _fx, _fy, _vel;
        private float _spin;
        private bool _has;
        private Vector2 _push;
        private float _turn;                 // rad/s2
        private FillCfg _was, _is;

        private FillShape _guide;
        /// <summary>The outline as it is now, for the guide line: with no goo in it, as it is set.</summary>
        public FillShape Outline()
        {
            if (Any) return Sim.Shape;
            if (_guide == null) _guide = new FillShape();
            var c = Cfg();
            _guide.Make(ref c, 0f, 0f);
            return _guide;
        }

        /// <summary>1.0.0: how big all of it stands in the scene. The shape and its goo know nothing of it, so they lie as they lay.</summary>
        public float Size => Mathf.Clamp(E[Pm.FsSize], 0.001f, 1000f);

        public Vector3 World(Vector2 p) { float s = Size; return At + X * (p.x * s) + Y * (p.y * s); }

        /// <summary>Where the plane is now. The flat side turns round the source's aim to face the camera.</summary>
        public void Face(Camera cam)
        {
            At = E.Src.Pos; Y = E.Src.Dir;
            Vector3 x, f;
            E.Src.Frame(out x, out f);
            if (E[Pm.FsFace] > 0.5f && cam != null)
            {
                Vector3 to = cam.transform.position - At;
                Vector3 side = Vector3.Cross(to, Y);
                float far = to.magnitude;
                // looked at along its aim there is no way to turn: it stays as it was
                if (far > 1e-4f && side.magnitude > 0.03f * far) x = side.normalized;
                else if (_has) { x = X - Y * Vector3.Dot(X, Y); x = x.sqrMagnitude > 1e-6f ? x.normalized : side.normalized; }
            }
            X = x;
        }

        /// <summary>The settings as they are now.</summary>
        public FillCfg Cfg()
        {
            var e = E;
            return new FillCfg
            {
                Length = 0.01f * e[Pm.FsLength], W0 = 0.01f * e[Pm.FsW0], W1 = 0.01f * e[Pm.FsW1], W2 = 0.01f * e[Pm.FsW2], W3 = 0.01f * e[Pm.FsW3], W4 = 0.01f * e[Pm.FsW4],
                Bend = Mathf.Clamp(e[Pm.FsBend], -300f, 300f), Hang = e[Pm.FsHang], Round = e[Pm.FsRound], Open = e[Pm.FsOpen], Stretch = e[Pm.FsStretch], Wobble = e[Pm.FsWobble],
                Speed = e[Pm.FlSpeed], First = e[Pm.FlFirst], Cling = e[Pm.FlCling], Thick = e[Pm.FlThick], Gravity = e[Pm.FlGravity],
                Depth = e[Pm.FsDepth], Aim = e[Pm.FlAim], Layer = e[Pm.FlLayer], Surges = Mathf.Clamp01(e[Pm.FlSurge]), Ragged = e[Pm.FlRag], Splash = e[Pm.FlSplash], Threads = e[Pm.FlThreads],
            };
        }

        /// <summary>Once per frame, before its steps: `dt` seconds of goo go by in it.</summary>
        public void Frame(float dt, Camera cam)
        {
            if (!E.Src.Ok || Sim == null) { _has = false; return; }
            Face(cam);
            if (!_has) { _fy = Y; _vel = E.Src.Vel; _spin = 0f; _was = Cfg(); }
            _push = Vector2.zero; _turn = 0f;
            float slosh = E[Pm.FsSlosh];
            if (dt > 1e-4f)
            {
                // the goo stays behind when the source sets off, and runs on when it stops
                Vector3 dv = Vector3.ClampMagnitude((E.Src.Vel - _vel) / dt / Size, 60f);
                _push = new Vector2(Vector3.Dot(dv, X), Vector3.Dot(dv, Y)) * -slosh;
                // turned within the plane (not by the camera going round it)
                float w = Mathf.Clamp(Mathf.Atan2(-Vector3.Dot(_fy, X), Mathf.Max(1e-4f, Vector3.Dot(_fy, Y))) / dt, -25f, 25f);
                _turn = Mathf.Clamp((w - _spin) / dt, -400f, 400f) * -slosh;
                _spin = w;
                _vel = E.Src.Vel;
            }
            _fx = X; _fy = Y;
            _has = true;
            _is = Cfg();
        }

        /// <summary>The frame's steps are done.</summary>
        public void FrameDone() { _was = _is; }

        // ------------------------------------------------------------------ pumping

        private readonly List<FillShot> _shots = new List<FillShot>();

        private void Need()
        {
            if (Sim == null) Sim = new FillSim();
            var c = Cfg();
            Sim.Detail(ref c, E[Pm.FlDetail]);
        }

        public void Start()
        {
            Fired++;
            Need();
            var c = Cfg();
            float each = Sim.Each, area = 0.01f * E[Pm.FlAmount] * Mathf.Max(Sim.Shape.Bare, 100f * each);
            if (area <= 0f || _shots.Count >= 20) return;
            int n = Mathf.Clamp(Mathf.RoundToInt(E[Pm.FlPulses]), 1, 50);
            float every = Mathf.Max(0.05f, E[Pm.FlTime]) / n, on = every * (n > 1 ? 0.6f : 1f), v = Mathf.Max(0.05f, c.Speed);
            float wide = area / n / (v * on), least = Mathf.Max(0.8f * Sim.S, 0.001f * E[Pm.FlJet]);
            // too little for a jet that long: it is shorter, not thinner
            if (wide < least) { on = area / n / (v * least); wide = least; }
            _shots.Add(new FillShot
            {
                Left = area, Rate = area / n / on, Wide = Mathf.Min(wide, Mathf.Max(least, 0.9f * c.W0)), On = on, Every = every,
                Deep = Sim.Depth > 0f, Surges = Mathf.Clamp01(E[Pm.FlSurge]), Area = area / n, Seed = Sim.Depth > 0f ? (int)(Sim.Rand & 0xFFFF) + Sim.In : 0
            });
        }

        public void Stop() { _shots.Clear(); _rope = -1; _out = 0f; }

        // ------------------------------------------------------------------ a step

        /// <summary>`from`, `to`: this step's part of the frame, 0..1.</summary>
        public void Step(float dt, float from, float to)
        {
            if (Sim == null || !_has) return;
            if (Sim.Count == 0 && _shots.Count == 0) { Idle(dt); return; }
            var c = FillCfg.Mix(ref _was, ref _is, to);
            Vector3 down = Vector3.down;
            c.Down = E[Pm.FlGravOwn] > 0.5f ? new Vector2(0f, 1f) : new Vector2(Vector3.Dot(down, X), Vector3.Dot(down, Y));
            float turn = E[Pm.FlGravTurn] * Mathf.Deg2Rad;
            if (turn != 0f) { float co = Mathf.Cos(turn), si = Mathf.Sin(turn); c.Down = new Vector2(c.Down.x * co - c.Down.y * si, c.Down.x * si + c.Down.y * co); }
            c.Push = _push; c.Turn = _turn;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Sim.Step(ref c, dt);
            Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Stepped++;
            for (int i = 0; i < _shots.Count; i++)
            {
                var s = _shots[i];
                float q = s.Step(dt, Mathf.Max(0.05f, c.Speed));
                if (q > 0f) { Sim.Fast = s.Fast; Sim.Head = s.Head; Sim.Surge = s.Seed + s.No; Sim.Pump(ref c, q, s.Now, dt); }
                if (s.Left <= 1e-10f || s.T > 600f) _shots.RemoveAt(i--); else _shots[i] = s;
            }
            if (Sim.LeftN > 0 || _rope >= 0 || _out > 0f) Out(dt);
        }

        private void Idle(float dt) { _rope = -1; _out = 0f; _idle = 9f; }

        // ------------------------------------------------------------------ what comes out of the opening

        private int _rope = -1, _ropeUid;
        private float _out, _idle = 9f;
        private Vector2 _exit, _pace;
        /// <summary>Goo that left it so far, m3.</summary>
        public float Spilled;

        /// <summary>
        /// It goes on as ordinary goo of the source. A drop hangs in the opening and grows with what comes; full, it is let go
        /// but stays tied to the next one: a thread for as long as goo comes, that thins out and tears when little does.
        /// </summary>
        private void Out(float dt)
        {
            var S = E.Sys.Strands;
            float th = Mathf.Max(0.001f, E[Pm.Thickness]);
            // the shape is flat: it counts as deep as a string is thick
            float size = Size, each = Sim.Each * size * size * 2f * th, one = 4.18879f * th * th * th * 0.4f;
            if (Sim.LeftN > 0)
            {
                Vector2 p = Vector2.zero, v = Vector2.zero;
                for (int i = 0; i < Sim.LeftN; i++) { p += Sim.Left[i].P; v += Sim.Left[i].V; }
                p /= Sim.LeftN; v /= Sim.LeftN;
                // the thread does not jump about with every blob
                float s = _idle > 0.3f ? 1f : 0.15f;
                _exit += (new Vector2(Mathf.Clamp(p.x, -Sim.Shape.Gap, Sim.Shape.Gap), 0f) - _exit) * s;
                _pace += (v - _pace) * s;
                _idle = 0f;
                _out += each * Sim.LeftN;
                Spilled += each * Sim.LeftN;
            }
            else if ((_idle += dt) > 0.6f) { _rope = -1; if (_out < 0.3f * one) _out = 0f; if (_out <= 0f) return; }
            Vector3 vel = X * (_pace.x * size) + Y * (_pace.y * size) + E.Src.Vel * 0.6f;
            for (int made = 0; made < 7; made++)
            {
                bool hangs = _rope >= 0 && _rope < S.NCount && S.N[_rope].St == Ns.Free && S.N[_rope].Uid == _ropeUid;
                Vector3 at = World(_exit) + vel * (dt * made / 7f);
                if (!hangs)
                {
                    if (_out < 0.15f * one) { _rope = -1; return; }
                    _rope = S.NewNode(at, vel, 0.15f * one, E.Index, E[Pm.Lifetime]);
                    if (_rope < 0) { _out = 0f; return; }
                    _out -= 0.15f * one;
                    _ropeUid = S.N[_rope].Uid;
                }
                ref var n = ref S.N[_rope];
                float take = Mathf.Min(_out, one - n.Vol);
                n.Vol += take; _out -= take;
                n.P = n.O = at; n.V = vel; n.Ignore = 0.03f;
                if (n.Vol < 0.999f * one || _out < 0.15f * one) return;
                // let go: the next one is tied to it
                int was = _rope;
                int next = S.NewNode(at, vel, 0.15f * one, E.Index, E[Pm.Lifetime]);
                if (next < 0) { _out = 0f; _rope = -1; return; }
                _out -= 0.15f * one;
                S.N[next].Ignore = 0.03f;
                int l = S.NewLink(was, next, Mathf.Max(0.5f * th, Vector3.Distance(S.N[was].P, at)));
                if (l >= 0) S.L[l].Jet = true;
                _rope = next; _ropeUid = S.N[next].Uid;
            }
        }

        // ------------------------------------------------------------------ saving

        /// <summary>All of it, for scenes and undo.</summary>
        public void Write(System.IO.BinaryWriter w)
        {
            bool deep = Sim.Depth > 0f;
            w.Write((byte)(deep ? 2 : 1));
            if (deep) Sim.WriteDeep(w); else Sim.Write(w);
            w.Write(_shots.Count);
            foreach (var s in _shots) { w.Write(s.Left); w.Write(s.Rate); w.Write(s.Wide); w.Write(s.On); w.Write(s.Every); w.Write(s.T); if (deep) { w.Write(s.Surges); w.Write(s.Area); w.Write(s.Seed); w.Write(s.Deep); } }
        }

        public void Read(System.IO.BinaryReader r)
        {
            int version = r.ReadByte();
            if (version != 1 && version != 2) return;
            Stop();
            if (Sim == null) Sim = new FillSim();
            var c = Cfg();
            if (version == 2) Sim.ReadDeep(r, ref c); else Sim.Read(r, ref c);
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var s = new FillShot { Left = r.ReadSingle(), Rate = r.ReadSingle(), Wide = r.ReadSingle(), On = r.ReadSingle(), Every = r.ReadSingle(), T = r.ReadSingle() };
                if (version == 2) { s.Surges = r.ReadSingle(); s.Area = r.ReadSingle(); s.Seed = r.ReadInt32(); s.Deep = r.ReadBoolean(); }
                _shots.Add(s);
            }
            _has = false;
        }

        // ------------------------------------------------------------------ clearing

        public void Clear(float fade)
        {
            Stop();
            if (Sim == null) return;
            if (fade > 0.01f && Sim.Count > 0) Sim.Vanish(1f / fade); else Sim.Clear();
        }

        public void Dispose()
        {
            if (Drawn != null) Drawn.Dispose();
            Drawn = null;
        }
    }
}
