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

        // 1.0.4: a skin round it, that swings and swells
        public readonly FillSway Sway = new FillSway();
        private FillSway.Seen _seen = FillSway.Seen.None;
        private Vector2 _mid;
        public bool Skin => E[Pm.BsOn] > 0.5f;
        private bool Soft => FillSway.Moves(E) || E[Pm.BsSwells] != 1f;
        /// <summary>There is something to be drawn.</summary>
        public bool Shown => Any || (Skin && Sim != null);
        /// <summary>It was in the frame of a recording that is shown.</summary>
        public bool InFrame;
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
            if (Any || (Skin && Sim != null)) return Sim.Shape;
            if (_guide == null) _guide = new FillShape();
            var c = Cfg();
            _guide.Make(ref c, 0f, 0f);
            return _guide;
        }

        /// <summary>1.0.0: how big all of it stands in the scene. The shape and its goo know nothing of it, so they lie as they lay.</summary>
        public float Size => Mathf.Clamp(E[Pm.FsSize], 0.001f, 1000f);

        /// <summary>The same, and how far it has swollen.</summary>
        public float Scale => Size * Sway.Big;

        public Vector3 World(Vector2 p) { float s = Scale; return At + X * (p.x * s) + Y * (p.y * s); }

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

        /// <summary>
        /// 1.0.2: how it is turned round the source's aim to face a mirror's or an item's camera instead: a quarter turn at
        /// most, so that what is bent still leans to its side; from behind it is seen from behind.
        /// </summary>
        public Matrix4x4 TurnedTo(Camera cam)
        {
            if (E[Pm.FsFace] <= 0.5f) return Matrix4x4.identity;
            // a mirror moves what its camera sees, not the camera
            Vector3 to = (Vector3)cam.cameraToWorldMatrix.GetColumn(3) - At, side = Vector3.Cross(to, Y);
            if (to.magnitude < 1e-4f || side.magnitude <= 0.03f * to.magnitude) return Matrix4x4.identity;
            side = side.normalized;
            if (Vector3.Dot(side, X) < 0f) side = -side;
            Quaternion q = Quaternion.AngleAxis(Mathf.Atan2(Vector3.Dot(Vector3.Cross(X, side), Y), Vector3.Dot(X, side)) * Mathf.Rad2Deg, Y);
            return Matrix4x4.TRS(At - q * At, q, Vector3.one);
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
                Neck = e[Pm.BsNeck], Bounce = e[Pm.BsBounce],
                Swirl = Mathf.Max(0f, e[Pm.FlSwirl]), Whirl = e[Pm.FlWhirl], Keep = e[Pm.FlKeep],
            };
        }

        /// <summary>Once per frame, before its steps: `dt` seconds of goo go by in it.</summary>
        public void Frame(float dt, Camera cam)
        {
            if (!E.Src.Ok || (Sim == null && !Skin)) { _has = false; return; }
            if (Sim == null) Need();
            Face(cam);
            Vector3 acc = Vector3.zero;
            if (!_has) { _fy = Y; _vel = E.Src.Vel; _spin = 0f; _was = Cfg(); }
            else if (dt > 1e-4f) acc = (E.Src.Vel - _vel) / dt;
            if (Soft) Sway.Moved(Y, acc, E[Pm.BsFollow]); else if (Sway.Big != 1f || _seen.Bend != 0f || _seen.Long != 1f || _seen.Drawn != 0f) Loose();
            _push = Vector2.zero; _turn = 0f;
            float slosh = E[Pm.FsSlosh];
            if (dt > 1e-4f)
            {
                // the goo stays behind when the source sets off, and runs on when it stops
                Vector3 dv = Vector3.ClampMagnitude((E.Src.Vel - _vel) / dt / Scale, 60f);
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
            if (Feels) Sim.Shape.Feel(this, E.Sys.Strands.Skin, E.Index);
            else if (Sim.Shape.Touching) Sim.Shape.Numb();
        }

        /// <summary>1.0.4: things dent it.</summary>
        public bool Feels => E[Pm.BsHit] > 0.5f && (Skin || Any || Busy) && Sim != null && Sim.Shape.Drawn;

        /// <summary>Surfaces as near as this have to be where they are.</summary>
        public void Extent(ref Vector3 min, ref Vector3 max)
        {
            float far = 0.022f * E[Pm.FsLength] * Scale + 0.03f;
            min = Vector3.Min(min, E.Src.Pos - Vector3.one * far); max = Vector3.Max(max, E.Src.Pos + Vector3.one * far);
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
            bool empty = Sim.Count == 0 && _shots.Count == 0;
            if (empty) { Idle(dt); if (!Skin) return; }
            var c = FillCfg.Mix(ref _was, ref _is, to);
            Vector3 down = Vector3.down;
            c.Down = E[Pm.FlGravOwn] > 0.5f ? new Vector2(0f, 1f) : new Vector2(Vector3.Dot(down, X), Vector3.Dot(down, Y));
            float turn = E[Pm.FlGravTurn] * Mathf.Deg2Rad;
            if (turn != 0f) { float co = Mathf.Cos(turn), si = Mathf.Sin(turn); c.Down = new Vector2(c.Down.x * co - c.Down.y * si, c.Down.x * si + c.Down.y * co); }
            c.Push = _push; c.Turn = _turn;
            if (Soft) Swing(ref c, dt);
            if (empty) { Sim.Hollow(ref c, E[Pm.FlDetail], dt); return; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Sim.Step(ref c, dt);
            Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Stepped++;
            Sway.Jet = 0f;
            for (int i = 0; i < _shots.Count; i++)
            {
                var s = _shots[i];
                float q = s.Step(dt, Mathf.Max(0.05f, c.Speed));
                if (q > 0f) Sway.Jet = Mathf.Max(Sway.Jet, Mathf.Clamp01((s.Fast - 0.5f) / 0.85f));
                if (q > 0f) { Sim.Fast = s.Fast; Sim.Head = s.Head; Sim.Surge = s.Seed + s.No; Sim.Pump(ref c, q, s.Now, dt); }
                if (s.Left <= 1e-10f || s.T > 600f) _shots.RemoveAt(i--); else _shots[i] = s;
            }
            if (Sim.LeftN > 0 || _rope >= 0 || _out > 0f) Out(dt);
        }

        /// <summary>The balloon swings on for `dt`, and what lies in it goes along.</summary>
        private void Swing(ref FillCfg c, float dt)
        {
            Vector3 x, f;
            E.Src.Frame(out x, out f);
            bool own = E[Pm.FlGravOwn] > 0.5f || E[Pm.FlGravTurn] != 0f;
            var s = new FillSway.Set
            {
                Sag = E[Pm.BsSag], Weight = E[Pm.BsWeight], Push = E[Pm.BsPush], Bounce = Mathf.Clamp01(E[Pm.BsBounce]), Speed = E[Pm.BsSpeed], Firm = E[Pm.BsFirm], Bob = E[Pm.BsBob], Swells = E[Pm.BsSwells], Neck = Mathf.Clamp(E[Pm.BsNeck], 0.08f, 1f), Draw = E[Pm.BsDraw],
                X = X, Y = Y, Side = f, Down = own ? (X * c.Down.x + Y * c.Down.y).normalized : Vector3.down, Pull = Mathf.Clamp(c.Gravity * 2f, -1f, 1f)
            };
            float bare = Sim.Shape.Bare, now0 = bare > 1e-9f ? Mathf.Clamp01(Sim.Goo / bare) : 0f;
            var sh = Sim.Shape;
            if (sh.Touching)
            {
                // the fuller, the harder it is to press in
                s.Press = 90f * Mathf.Pow(0.01f, Mathf.Clamp01(E[Pm.BsSoft])) * (0.5f + now0);
                // and what goes deep takes all of it along, however soft it is
                float far = Mathf.Max(0f, sh.Deepest - 0.45f);
                s.Press *= 1f + 60f * far * far;
                // goo that weighs a lot is not lifted by what it lies on: it spreads out there
                s.Press /= 1f + 2.5f * 3f * s.Weight * now0 * sh.Lies;
                s.Rests = sh.Lies;
                s.Turns = sh.Turns; s.Less = sh.Less; s.Backs = sh.Backs;
            }
            Sway.Step(ref s, now0, dt);
            Vector2 pull = new Vector2(Vector3.Dot(s.Down, X), Vector3.Dot(s.Down, Y));
            c.Load = pull * (3f * s.Weight * now0 * s.Pull);
            if (_shots.Count == 0) Sway.Jet = 0f;
            var before = c;
            var now = Sway.From(X, Y);
            FillSway.Put(ref before, ref _seen, Sway.Big);
            FillSway.Put(ref c, ref now, Sway.Big);
            _seen = now;
            if (Sim.Count == 0 || c.Near(ref before)) { _mid = Vector2.zero; return; }
            Sim.Carry(ref before, ref c);
            // and it is slow to follow, or runs on
            Vector2 at = new Vector2(0f, 0.55f * before.Length), v = (Sim.Shape.Moved(at) - at) / dt;
            c.Push -= Vector2.ClampMagnitude((v - _mid) / dt, 25f) * (0.3f * E[Pm.FsSlosh]);
            _mid = v;
        }

        /// <summary>It neither swings nor swells any more.</summary>
        private void Loose() { Sway.Forget(); Sway.Big = 1f; _seen = FillSway.Seen.None; _mid = Vector2.zero; }

        /// <summary>A recording is shown that has nothing of it: the empty balloon as it hangs.</summary>
        public void Alone(Camera cam)
        {
            if (!E.Src.Ok) return;
            if (Sim == null) Need();
            Face(cam);
            var c = Cfg();
            Vector3 down = Vector3.down;
            c.Down = E[Pm.FlGravOwn] > 0.5f ? new Vector2(0f, 1f) : new Vector2(Vector3.Dot(down, X), Vector3.Dot(down, Y));
            Loose();
            if (Soft) Swing(ref c, 1f / 60f);
            Sim.Hollow(ref c, E[Pm.FlDetail], 0f);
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
            float size = Scale, each = Sim.Each * size * size * 2f * th, one = 4.18879f * th * th * th * 0.4f;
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
            bool deep = Sim.Depth > 0f, whirls = Sim.Whirls > 0;
            if (whirls) w.Write((byte)4);         // 1.0.4: at the end there is how it is stirred
            if (Soft)
            {
                // 1.0.4: how it hangs; older versions leave such goo out
                w.Write((byte)3);
                Sway.Write(w);
                w.Write(_seen.Bend); w.Write(_seen.Long); w.Write(_seen.Drawn); w.Write(_seen.W1); w.Write(_seen.W2); w.Write(_seen.W3); w.Write(_seen.W4);
            }
            w.Write((byte)(deep ? 2 : 1));
            if (deep) Sim.WriteDeep(w); else Sim.Write(w);
            w.Write(_shots.Count);
            foreach (var s in _shots) { w.Write(s.Left); w.Write(s.Rate); w.Write(s.Wide); w.Write(s.On); w.Write(s.Every); w.Write(s.T); if (deep) { w.Write(s.Surges); w.Write(s.Area); w.Write(s.Seed); w.Write(s.Deep); } }
            if (Soft) Sim.Shape.WriteDents(w);
            if (whirls) Sim.WriteWhirls(w);
        }

        public void Read(System.IO.BinaryReader r)
        {
            int version = r.ReadByte();
            bool whirls = version == 4;
            if (whirls) version = r.ReadByte();
            bool soft = version == 3;
            Loose();
            var c = Cfg();
            if (version == 3)
            {
                Sway.Read(r, E.Src.Ok ? E.Src.Dir : Vector3.up);
                _seen = new FillSway.Seen { Bend = r.ReadSingle(), Long = r.ReadSingle(), Drawn = r.ReadSingle(), W1 = r.ReadSingle(), W2 = r.ReadSingle(), W3 = r.ReadSingle(), W4 = r.ReadSingle() };
                FillSway.Put(ref c, ref _seen, Sway.Big);
                version = r.ReadByte();
            }
            if (version != 1 && version != 2) return;
            Stop();
            if (Sim == null) Sim = new FillSim();
            if (version == 2) Sim.ReadDeep(r, ref c); else Sim.Read(r, ref c);
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var s = new FillShot { Left = r.ReadSingle(), Rate = r.ReadSingle(), Wide = r.ReadSingle(), On = r.ReadSingle(), Every = r.ReadSingle(), T = r.ReadSingle() };
                if (version == 2) { s.Surges = r.ReadSingle(); s.Area = r.ReadSingle(); s.Seed = r.ReadInt32(); s.Deep = r.ReadBoolean(); }
                _shots.Add(s);
            }
            if (soft) Sim.Shape.ReadDents(r);
            if (whirls) Sim.ReadWhirls(r);
            _has = false;
        }

        // ------------------------------------------------------------------ clearing

        /// <summary>`swings`: the balloon goes on from how it is, and shrinks; else it is as at the start.</summary>
        public void Clear(float fade, bool swings = false)
        {
            Stop();
            Sway.Jet = 0f;
            if (!swings) Loose();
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
