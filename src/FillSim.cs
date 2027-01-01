// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>One blob of the goo in a fill, in the shape's plane.</summary>
    internal struct Dot
    {
        public Vector2 P, O, V;
        public float Age, Seed;
        public byte Jet;             // 1: on its way in, straight on till it meets something
        public bool Held;            // part of the coat that stays where it is on the wall
        public short Hint;           // the piece of wall it is nearest to
        public float D;              // how far from the wall (at least)
        public float Safe;           // it may move this far before that is looked up again
        public Vector2 N;            // and which way that is
        public float Fade;           // 1 = there
        public float Vanish;         // how fast it goes away, a second
        public float Crowd;          // 0 on its own to 1 in the thick of it; eased, for drawing
        // 0.24.0, in a shape with depth (FillBowl.cs)
        public float Z, VZ;          // in the air: how far behind the front it is, and how fast it goes back
        public float Tone;           // light and dark strands, 0..1; goes along with the goo
        public float Ease;           // how easily it runs, 0..1
        public Vector2 Dir;          // which way it was drawn out last; shorter than 1 when hardly
        public float Born;           // when it came in, s: what is newer lies on top
        public float Front;          // 1: at the head of an arm
        public byte Loose;           // in the air on its own: a drop
    }

    /// <summary>
    /// 0.23.0: goo pumped into a flat shape (FILL): a small liquid of its own, in two dimensions.
    ///
    /// Blobs push each other apart to keep their area and pull together a little, which makes thick round ends. A jet flies
    /// straight on till it meets the far wall or goo, and turns to both sides there. Goo on the wall holds on to it, runs
    /// out in a sheet and is drawn to where the wall is still dry.
    /// </summary>
    internal sealed partial class FillSim
    {
        public const int Most = 6000, Subs = 4;
        /// <summary>For the tests: where the time goes.</summary>
        public static readonly long[] T = new long[8];
        public Dot[] A = new Dot[256];
        public int Count;
        /// <summary>The area of one blob, m2; how far apart they lie.</summary>
        public float Each, S = 0.003f;
        public readonly FillShape Shape = new FillShape();
        public FillCfg Now;
        public uint Rand = 1;
        public int In, Gone;                 // blobs pumped in and out so far

        /// <summary>What left through the opening in this step: where and how fast, in the plane.</summary>
        public struct Leaver { public Vector2 P, V; }
        public Leaver[] Left = new Leaver[64];
        public int LeftN;

        public float Goo => Count * Each;
        public float Full => Shape.Area > 1e-9f ? Goo / Shape.Area : 0f;

        private float _h, _rho0, _dt;
        private float[] _rho = new float[0], _near = new float[0];
        private Vector2[] _move = new Vector2[0];
        private Dot[] _sorted = new Dot[0];
        private int[] _cell = new int[0], _start = new int[0];
        private int[] _nb = new int[0], _nbn = new int[0];
        private const int Nb = 40;
        // the same places as in A, close together in memory; for each pair how near they are (0..1) and which way
        private float[] _px = new float[0], _py = new float[0], _wx = new float[0], _wy = new float[0], _nq = new float[0], _nx = new float[0], _ny = new float[0];
        private int _gx, _gy;
        private Vector2 _g0;

        public float Rnd()
        {
            unchecked
            {
                Rand ^= Rand << 13; Rand ^= Rand >> 17; Rand ^= Rand << 5;
                if (Rand == 0) Rand = 0x9E3779B9;
                return (Rand & 0xFFFFFF) / 16777216f;
            }
        }

        public void Clear() { Count = 0; ThN = AirN = 0; Given = _pulled = false; _stir = 0f; _whN = 0; _zeal = _stirs = 0f; Shape.Rest(); _side = false; LeftN = 0; _pump = _row = 0f; _calm = 0; _gx = 0; _still = 0; Resting = false; Seen++; }

        /// <summary>How fine the goo is: `detail` blobs would fill the shape as it is set now. Only while it is empty.</summary>
        public void Detail(ref FillCfg c, float detail)
        {
            if (Count > 0 && Each > 0f) return;
            Shape.Make(ref c, 0f, 0f);
            Depth = Mathf.Clamp(c.Depth, 0f, 2f); if (Depth < 0.05f) Depth = 0f;
            Sized(Shape.Bare / Mathf.Clamp(detail, 60f, Most));
        }

        public void Sized(float each)
        {
            Each = Mathf.Max(1e-9f, each);
            S = Mathf.Sqrt(Each / 0.8660254f);
            _h = (Depth > 0f ? Reach : 2.2f) * S;
            // what a blob has round it when they lie as close as they should
            float r = 0f;
            for (int y = -5; y <= 5; y++)
                for (int x = -6; x <= 6; x++)
                {
                    if (x == 0 && y == 0) continue;
                    float d = new Vector2((x + 0.5f * (y & 1)) * S, y * 0.8660254f * S).magnitude;
                    if (d < _h) { float q = 1f - d / _h; r += q * q; }
                }
            _rho0 = r;
        }

        // ------------------------------------------------------------------ 1.0.4: a balloon

        /// <summary>It was moved from the shape `a` to `b` by swinging: what lies in it goes along, what flies does not.</summary>
        public void Carry(ref FillCfg a, ref FillCfg b)
        {
            if (!Shape.Moves(ref a, ref b)) return;
            Shape.MoveWall();
            MoveWhirls();
            for (int i = 0; i < Count; i++)
            {
                if (A[i].Jet == 1) continue;
                A[i].P = Shape.Moved(A[i].P);
                A[i].Safe = 0f;
                // a strong swing may leave it a little outside
                Inside(i, 0.3f * S);
            }
            for (int i = 0; i < ThN; i++) { Th[i].A = Shape.Moved(Th[i].A); Th[i].B = Shape.Moved(Th[i].B); }
        }

        private void Inside(int i, float least)
        {
            float d; Vector2 n, at;
            int k = Shape.Nearest(A[i].P, -1, out d, out n, out at);
            if (d < least && k != FillShape.N - 1) { A[i].P = at + n * (0.5f * S); A[i].Hint = (short)k; A[i].Safe = 0f; }
        }

        private void AllInside(int from, int to) { for (int i = from; i < to; i++) if (A[i].Jet != 1) Inside(i, 0f); }
        private System.Action<int, int> _inside;

        private FillCfg _hollow;

        /// <summary>Nothing in it, but its skin is to be seen.</summary>
        public void Hollow(ref FillCfg c, float detail, float dt)
        {
            Count = AirN = ThN = 0; Given = false; Blocked = false;
            Detail(ref c, detail);
            Shape.Give(ref c, dt, 0f);
            Shape.Press(dt, c.Bounce, c.Load);
            Shape.Make(ref c, dt, 0f);
            if (Depth > 0f) Map(ref c);
            Now = c;
            if (Seen == 0 || !c.Near(ref _hollow) || Shape.Fast > 1e-4f) { _hollow = c; Seen++; }
        }

        // ------------------------------------------------------------------ pumping

        private bool _side;
        private float _pump, _row;
        private int _calm;
        public bool Blocked;

        /// <summary>Pumps `area` in within this step, through a jet this wide.</summary>
        public void Pump(ref FillCfg c, float area, float wide, float dt)
        {
            Blocked = false;
            _still = 0; Resting = false; Seen++;
            _since = 0f; _quiet = 0;
            _pump += area / Each;
            int n = (int)_pump;
            _pump -= n;
            if (n <= 0) return;
            if (c.Stretch <= 0.001f && c.Open < 0.02f && Goo > 0.98f * Mathf.Min(Shape.Area, Shape.Bare * (1f + Shape.Swell) * (1f + Shape.Swell))) { Blocked = true; return; }
            float speed = Mathf.Max(0.05f, c.Speed);
            if (Depth > 0f) { PumpDeep(ref c, n, area, wide, dt); return; }
            for (int k = 0; k < n; k++)
            {
                if (Count >= Most) { Blocked = true; return; }
                if (Count >= A.Length) System.Array.Resize(ref A, A.Length * 2);
                // evenly, one after the other, over the jet's width in turns
                float back = Mathf.Clamp01((_pump + k) * Each / Mathf.Max(1e-12f, area));
                _row = Mathf.Repeat(_row + 0.6180340f, 1f);
                float x = (_row - 0.5f) * Mathf.Max(0f, wide - 0.8f * S);
                A[Count++] = new Dot
                {
                    P = new Vector2(x, 0.3f * S + back * speed * dt), V = new Vector2(0f, speed), Jet = 1, Hint = -1, Seed = Rnd(), Fade = 1f
                };
                In++;
            }
        }

        /// <summary>Goes up whenever there is something new to be seen.</summary>
        public int Seen;

        /// <summary>All of it as it is: flat ones as in 0.23.0 (the ones with depth: FillSave.cs).</summary>
        public void Write(System.IO.BinaryWriter w)
        {
            w.Write(Each); w.Write(Shape.Swell); w.Write(FillShape.N);
            for (int i = 0; i < FillShape.N; i++) { w.Write(Shape.Out[i]); w.Write(Shape.OutV[i]); }
            w.Write(Count);
            for (int i = 0; i < Count; i++)
            {
                w.Write(A[i].P.x); w.Write(A[i].P.y); w.Write(A[i].V.x); w.Write(A[i].V.y);
                w.Write(A[i].Seed); w.Write(A[i].Jet); w.Write(A[i].Fade); w.Write(A[i].Vanish); w.Write(A[i].Crowd);
            }
        }

        public void Read(System.IO.BinaryReader r, ref FillCfg c)
        {
            Clear();
            Depth = 0f;
            Sized(r.ReadSingle());
            Shape.Swell = r.ReadSingle();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) { float o = r.ReadSingle(), v = r.ReadSingle(); if (i < FillShape.N) { Shape.Out[i] = o; Shape.OutV[i] = v; } }
            n = r.ReadInt32();
            if (A.Length < n) A = new Dot[n];
            for (int i = 0; i < n; i++)
            {
                A[i] = new Dot { P = new Vector2(r.ReadSingle(), r.ReadSingle()), V = new Vector2(r.ReadSingle(), r.ReadSingle()), Seed = r.ReadSingle(), Jet = r.ReadByte(), Fade = r.ReadSingle(), Vanish = r.ReadSingle(), Crowd = r.ReadSingle(), Hint = -1 };
                A[i].O = A[i].P;
            }
            Count = n;
            Shape.Make(ref c, 0f, Goo);
        }

        /// <summary>Only what is to be seen, small, for recordings: places in the outline's box in 16 bits.</summary>
        public void WriteFrame(System.IO.BinaryWriter w)
        {
            w.Write(Each); w.Write(Shape.Gap);
            for (int i = 0; i < FillShape.N; i++) { w.Write(Mathf.FloatToHalf(Shape.P[i].x)); w.Write(Mathf.FloatToHalf(Shape.P[i].y)); }
            Vector2 lo = Shape.Min - Vector2.one * (4f * S), d = Shape.Max + Vector2.one * (4f * S) - lo;
            w.Write(lo.x); w.Write(lo.y); w.Write(d.x); w.Write(d.y);
            w.Write((ushort)Count);
            for (int i = 0; i < Count; i++)
            {
                w.Write((ushort)(65535f * Mathf.Clamp01((A[i].P.x - lo.x) / d.x))); w.Write((ushort)(65535f * Mathf.Clamp01((A[i].P.y - lo.y) / d.y)));
                // faster than 2 m/s it is drawn no longer than at that
                w.Write((sbyte)(127f * Mathf.Clamp(0.5f * A[i].V.x, -1f, 1f))); w.Write((sbyte)(127f * Mathf.Clamp(0.5f * A[i].V.y, -1f, 1f)));
                w.Write((byte)(255f * Mathf.Clamp01(A[i].Crowd))); w.Write((byte)(255f * Mathf.Clamp01(A[i].Fade)));
            }
        }

        public void ReadFrame(System.IO.BinaryReader r)
        {
            float each = r.ReadSingle();
            if (Mathf.Abs(each - Each) > 1e-12f || Depth > 0f) { Depth = 0f; Sized(each); }
            Given = false; AirN = ThN = 0;
            Shape.Gap = r.ReadSingle();
            for (int i = 0; i < FillShape.N; i++) Shape.P[i] = new Vector2(Mathf.HalfToFloat(r.ReadUInt16()), Mathf.HalfToFloat(r.ReadUInt16()));
            Shape.Given();
            Vector2 lo = new Vector2(r.ReadSingle(), r.ReadSingle()), d = new Vector2(r.ReadSingle(), r.ReadSingle());
            int n = r.ReadUInt16();
            if (A.Length < n) A = new Dot[n];
            for (int i = 0; i < n; i++)
            {
                A[i] = new Dot { P = new Vector2(lo.x + d.x * (r.ReadUInt16() / 65535f), lo.y + d.y * (r.ReadUInt16() / 65535f)), V = new Vector2(r.ReadSByte() / 63.5f, r.ReadSByte() / 63.5f), Crowd = r.ReadByte() / 255f, Fade = r.ReadByte() / 255f, Hint = -1 };
                A[i].O = A[i].P;
            }
            Count = n;
            _still = 0; Resting = false; _gx = 0;
            Seen++;
        }

        /// <summary>What is there now goes away; what comes later does not.</summary>
        public void Vanish(float perSecond) { for (int i = 0; i < Count; i++) A[i].Vanish = Mathf.Max(A[i].Vanish, perSecond); }

        private void Fading(float dt)
        {
            int k = 0;
            for (int i = 0; i < Count; i++)
            {
                if (A[i].Vanish > 0f && (A[i].Fade -= A[i].Vanish * dt) <= 0f) continue;
                if (k != i) A[k] = A[i];
                k++;
            }
            Count = k;
        }

        // ------------------------------------------------------------------ a step

        public void Step(ref FillCfg c, float dt)
        {
            LeftN = 0;
            // goo of a recording goes on by itself
            if (Given) { Given = false; AirN = 0; }
            Fading(dt);
            if (Rests(ref c)) return;
            Seen++;
            Now = c;
            // how long nothing was changed: by keys, by hand, by moving it
            if (c.Near(ref _then)) _quiet++; else { _quiet = 0; _then = c; }
            _dt = dt;
            _since += dt;
            Shape.Give(ref c, dt, Goo);
            Shape.Press(dt, c.Bounce, c.Load);
            Shape.Make(ref c, dt, Goo);
            // something is pressed in faster than the goo gives way
            if (Shape.Dented && Shape.Moving && Shape.Fast > 0.2f) ParallelFor.Run(Count, _inside ?? (_inside = AllInside), 64);
            Wetness();
            // how many still move: a few that quiver do not count
            int fast = 0, slow = 0;
            bool jet = false;
            for (int i = 0; i < Count; i++)
            {
                float v = A[i].V.sqrMagnitude;
                if (v > 0.005f * 0.005f) { slow++; if (v > 0.25f * 0.25f) fast++; }
                jet |= A[i].Jet != 0;
            }
            bool wall = Shape.Fast < 0.002f;
            // nothing moves any more: it rests until something is changed
            _still = !jet && wall && _quiet > 60 && slow <= Count / 100 ? _still + 1 : 0;
            _calm = !jet && Shape.Fast < 0.02f && fast <= Count / 100 && Now.Push.sqrMagnitude < 0.25f ? _calm + 1 : 0;
            // what only quivers and creeps comes to rest after some seconds
            _tired = wall && _calm > 0 ? 0.25f * Mathf.Clamp01((_quiet - 360) / 240f) : 0f;
            // heavy goo that is slow needs fewer bits of a step, and pushes harder in each to stand as high as before
            bool half = _calm > 10 && Now.Thick > 0.5f;
            int subs = half ? Subs / 2 : Subs;
            _firm = half ? 4f : 1f;
            float h = dt / subs;
            if (Depth > 0f) { Deep(ref c, dt); return; }
            for (int s = 0; s < subs; s++) Sub(h);
        }

        private int _still, _quiet;
        private FillCfg _then;
        private float _since = 9f;           // seconds since something was pumped in
        // the opening is closed: it is wall like the rest
        private bool Shut => Shape.Gap < 1e-4f;
        /// <summary>It lies still, and nothing has to be worked out or drawn anew.</summary>
        public bool Resting { get; private set; }

        private bool Rests(ref FillCfg c)
        {
            bool was = Resting;
            Resting = false;
            if (Shape.Stirs()) { _still = 0; return false; }
            if (_still < 40 || _since < 4f || !c.Near(ref Now)) { if (was) _still = 0; return false; }
            for (int i = 0; i < Count; i++) if (A[i].Vanish > 0f || A[i].Jet != 0) { _still = 0; return false; }
            Resting = true;
            return true;
        }

        private void Sub(float h)
        {
            if (Count == 0) return;
            _dt = h;
            if (_rho.Length < Count) { int n = A.Length; _rho = new float[n]; _near = new float[n]; _move = new Vector2[n]; _sorted = new Dot[n]; _cell = new int[n]; _nb = new int[n * Nb]; _nbn = new int[n]; _px = new float[n]; _py = new float[n]; _wx = new float[n]; _wy = new float[n]; _nq = new float[n * Nb]; _nx = new float[n * Nb]; _ny = new float[n * Nb]; }
            Leave();
            ParallelFor.Run(Count, _fly ?? (_fly = Fly), 256);
            Turn();
            Grid();
            ParallelFor.Run(Count, _look ?? (_look = Look), 128);
            _no++;
            _wallWay = 0.5f * Shape.Fast * h;
            for (int it = 0; it < 2; it++)
            {
                _it = it;
                ParallelFor.Run(Count, _press ?? (_press = Press), 192);
                ParallelFor.Run(Count, _apart ?? (_apart = Apart), 192);
                ParallelFor.Run(Count, _put ?? (_put = Put), 256);
            }
            for (int i = 0; i < Count; i++) { _wx[i] = A[i].P.x - A[i].O.x; _wy[i] = A[i].P.y - A[i].O.y; }
            ParallelFor.Run(Count, _slow ?? (_slow = Slow), 192);
            for (int i = 0; i < Count; i++) A[i].V = _move[i];
            // heavy goo: the drag goes on through the whole of it, not only to the next blob
            float more = GF * Mathf.Clamp01((Now.Thick - 0.3f) / 0.7f);
            more *= more / GF;
            _creep = 0f;
            _stop = 0.004f * Now.Thick; _stop *= _stop;
            _stick = GS * Now.Thick * Now.Cling; _stick *= _stick;
            for (; more > 0.01f; more -= 1f)
            {
                if (more <= 1f) _creep = GI * Now.Thick * Now.Thick * h;     // in the last round
                _drag = 0.94f * Mathf.Min(1f, more);
                for (int i = 0; i < Count; i++) { _wx[i] = A[i].V.x; _wy[i] = A[i].V.y; }
                ParallelFor.Run(Count, _honey ?? (_honey = Honey), 192);
                for (int i = 0; i < Count; i++) A[i].V = _move[i];
            }
        }

        private float _drag, _creep, _stop, _stick, _tired, _firm = 1f;
        private System.Action<int, int> _honey;

        /// <summary>One more round of drag: every blob takes on the speed of those round it, and the wall that of what lies on it.</summary>
        private unsafe void Honey(int from, int to)
        {
            float hold = Mathf.Exp(-GG * Now.Cling * Now.Thick * _drag * _dt);
            for (int i = from; i < to; i++)
            {
                Vector2 v = A[i].V;
                if (A[i].Jet != 1)
                {
                    float wx = 0f, wy = 0f, w = 0f;
                    fixed (float* ox = _wx, oy = _wy, nq = _nq)
                    fixed (int* nb = _nb)
                        for (int e = i * Nb, end = e + _nbn[i]; e < end; e++)
                        {
                            int j = nb[e];
                            float q = nq[e];
                            wx += ox[j] * q; wy += oy[j] * q; w += q;
                        }
                    // thin while it shoots about, heavy as it slows down
                    float sp = v.sqrMagnitude, slow = 1f / (1f + sp * GJ);
                    if (w > 0f) { float s = _drag * slow * w / (w + 0.4f); v.x += (wx / w - v.x) * s; v.y += (wy / w - v.y) * s; }
                    int k = A[i].Hint;
                    if (k >= 0 && (k < FillShape.N - 1 || Shut) && A[i].D < 0.85f * S)
                    {
                        Vector2 wall = Shape.V[k], rel = v - wall, n = A[i].N;
                        float vn = Vector2.Dot(rel, n);
                        float held = 1f - (1f - hold) * slow;
                        v = wall + (rel - n * vn) * held + n * (Mathf.Max(0f, vn) * (A[i].Seed < GD * Now.Cling ? held * held * held * held : held));
                    }
                    if (_creep > 0f) v *= Mathf.Exp(-_creep * slow * (1f + GK / (1f + sp * 1100f)));      // a heap sinks slowly
                    // and stops for good in the end
                    if (_creep > 0f)
                    {
                        // a coat holds on to the wall, the more the better it clings
                        bool coat = k >= 0 && k < FillShape.N - 1 && A[i].D < 0.85f * S && A[i].Seed < GD * Now.Cling;
                        float vv = v.sqrMagnitude;
                        A[i].Held = coat && _since > 0.5f && vv < _stick;
                        if (vv < _stop || A[i].Held) v = Vector2.zero;
                    }
                }
                _move[i] = v;
            }
        }

        private int _it, _no;
        private float _wallWay;
        private System.Action<int, int> _fly, _look, _press, _apart, _put, _slow;

        /// <summary>Falls and moves on; a jet flies straight and stops where it meets something.</summary>
        private void Fly(int from, int to)
        {
            float h = _dt;
            Vector2 g = Now.Down * (9.81f * Now.Gravity) + Now.Push;
            float wall = 2.2f * S, cling = Now.Cling, first = Now.First * Mathf.Clamp01(2f - _since), turn = Now.Turn;
            for (int i = from; i < to; i++)
            {
                ref Dot a = ref A[i];
                a.Age += h;
                a.O = a.P;
                if (a.Jet == 1)
                {
                    a.V += g * (0.25f * h);
                    Vector2 go = a.V * h;
                    float len = go.magnitude;
                    int bits = Mathf.Clamp(Mathf.CeilToInt(len / (0.8f * S)), 1, 40);
                    for (int b = 1; b <= bits; b++)
                    {
                        Vector2 p = a.O + go * ((float)b / bits);
                        float d; Vector2 n, at;
                        // everywhere: on its way across it comes near other walls than the one it was nearest to
                        int k = Shape.Nearest(p, a.Hint, out d, out n, out at, true);
                        a.Hint = (short)k;
                        // only what is in front of it counts: it starts at the opening
                        bool mouth = k == FillShape.N - 1;
                        if (!mouth && d < 0.6f * S && Vector2.Dot(a.V, n) < 0f) { a.P = p + n * (0.6f * S - d); a.Jet = 2; a.N = n; a.D = d; break; }
                        a.P = p;
                        // a layer on the wall does not stop it before it is nearly through
                        if ((d > 6f * S || d < 1.8f * S || mouth) && Thick(p, 1.1f * S)) { a.Jet = 3; a.N = n; a.D = d; break; }
                    }
                    continue;
                }
                if (a.Held) { if (turn == 0f && Now.Push.sqrMagnitude < 4f) { a.V = Vector2.zero; continue; } a.Held = false; }
                a.V += g * h;
                if (a.D < wall && a.Hint >= 0 && a.Hint < FillShape.N - 1)
                {
                    // it holds on to the wall, and is drawn along it to where that is dry
                    a.V -= a.N * (cling * (a.D < 0.9f * S ? 14f : 9f) * h);
                    if (first > 0f)
                    {
                        float w = Pull(a.Hint);
                        if (w != 0f) a.V += new Vector2(a.N.y, -a.N.x) * (w * first * 16f * h);
                    }
                }
                if (turn != 0f) { a.V.x -= turn * a.P.y * h; a.V.y += turn * a.P.x * h; }
                float v = a.V.sqrMagnitude, most = 14f;
                if (v > most * most) a.V *= most / Mathf.Sqrt(v);
                Vector2 way = a.V * h;
                // fast ones are looked after on their whole way: none goes through the wall
                float l = way.magnitude;
                if (l > 1.2f * S)
                {
                    int bits = Mathf.Min(30, Mathf.CeilToInt(l / S));
                    a.Safe = 0f;
                    for (int b = 1; b <= bits; b++)
                    {
                        float d; Vector2 n, at;
                        Vector2 p = a.P + way * (1f / bits);
                        a.Hint = (short)Shape.Nearest(p, a.Hint, out d, out n, out at);
                        if (d < 0.5f * S)
                        {
                            p += n * (0.5f * S - d);
                            float vn = Vector2.Dot(way, n);
                            if (vn < 0f) { way -= n * vn; a.V -= n * Vector2.Dot(a.V, n); }
                        }
                        a.P = p;
                    }
                    a.O = a.P - a.V * h;
                }
                else a.P += way;
            }
        }

        // of the last grid: is there goo of its own here?
        private bool Thick(Vector2 p, float r)
        {
            if (_gx == 0) return false;
            int cx = (int)((p.x - _g0.x) / _h), cy = (int)((p.y - _g0.y) / _h), n = 0;
            for (int y = cy - 1; y <= cy + 1; y++)
            {
                if (y < 0 || y >= _gy) continue;
                for (int x = cx - 1; x <= cx + 1; x++)
                {
                    if (x < 0 || x >= _gx) continue;
                    int k = y * _gx + x;
                    for (int j = _start[k]; j < _start[k + 1]; j++)
                        if (_sorted[j].Jet == 0 && (_sorted[j].P - p).sqrMagnitude < r * r && ++n >= 3) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A jet that met something runs on to both sides, as fast as it came: what comes behind pushes it there. In order, for
        /// the sides take turns.
        /// </summary>
        private void Turn()
        {
            for (int i = 0; i < Count; i++)
            {
                ref Dot a = ref A[i];
                if (a.Jet < 2) continue;
                a.Safe = 0f;
                bool wall = a.Jet == 2 || a.D < 5f * S;
                a.Jet = 0;
                float v = a.V.magnitude;
                if (a.Hint >= 0) Shape.Hit[a.Hint] += wall ? 2.2f * v : 0f;
                if (!wall) { a.V *= 0.8f; continue; }        // into deep goo: it drives in
                Vector2 t = new Vector2(a.N.y, -a.N.x);
                float vt = Vector2.Dot(a.V, t), side;
                if (Mathf.Abs(vt) > 0.45f * v) side = Mathf.Sign(vt);
                else
                {
                    // to the side of the jet it is on
                    float off = Vector2.Dot(new Vector2(a.P.x, 0f), t);
                    if (Mathf.Abs(off) > 0.25f * S) side = Mathf.Sign(off); else { side = _side ? 1f : -1f; _side = !_side; }
                }
                float keep = 0.7f + 0.2f * Rnd();
                a.V = t * (side * Mathf.Max(keep * v, Mathf.Abs(vt))) + a.N * (0.05f * v * Rnd());
                a.O = a.P - a.V * _dt;
            }
        }

        /// <summary>Which blobs are near which.</summary>
        private void Grid()
        {
            float inv = 1f / _h;
            Vector2 lo = Shape.Min - new Vector2(_h, _h), hi = Shape.Max + new Vector2(_h, _h);
            _g0 = lo;
            _gx = Mathf.Clamp((int)((hi.x - lo.x) * inv) + 1, 1, 400);
            _gy = Mathf.Clamp((int)((hi.y - lo.y) * inv) + 1, 1, 400);
            int cells = _gx * _gy;
            if (_start.Length < cells + 1) _start = new int[cells + 64];
            System.Array.Clear(_start, 0, _start.Length);
            for (int i = 0; i < Count; i++)
            {
                int x = Mathf.Clamp((int)((A[i].P.x - lo.x) * inv), 0, _gx - 1), y = Mathf.Clamp((int)((A[i].P.y - lo.y) * inv), 0, _gy - 1);
                _cell[i] = y * _gx + x;
                _start[_cell[i] + 1]++;
            }
            for (int k = 0; k < cells; k++) _start[k + 1] += _start[k];
            // put in order of their cells: what is near is near in memory too
            if (_at.Length < cells) _at = new int[cells + 64];
            System.Array.Copy(_start, _at, cells);
            for (int i = 0; i < Count; i++) _sorted[_at[_cell[i]]++] = A[i];
            System.Array.Copy(_sorted, A, Count);
            for (int i = 0; i < Count; i++) { _px[i] = A[i].P.x; _py[i] = A[i].P.y; }
        }

        private int[] _at = new int[0];

        private unsafe void Look(int from, int to)
        {
            float h2 = _h * _h, inv = 1f / _h, g0x = _g0.x, g0y = _g0.y;
            fixed (float* px = _px, py = _py)
            fixed (int* start = _start, nb = _nb)
                for (int i = from; i < to; i++)
                {
                    _nbn[i] = 0;
                    if (A[i].Jet == 1) continue;
                    float x = px[i], y = py[i];
                    int cx = (int)((x - g0x) * inv), cy = (int)((y - g0y) * inv), n = 0, o = i * Nb;
                    // one that was thrown out of the grid looks from its edge
                    cx = cx < 0 ? 0 : cx < _gx ? cx : _gx - 1; cy = cy < 0 ? 0 : cy < _gy ? cy : _gy - 1;
                    int x0 = cx > 0 ? cx - 1 : 0, x1 = cx + 1 < _gx ? cx + 1 : _gx - 1, y1 = cy + 1 < _gy ? cy + 1 : _gy - 1;
                    for (int r = cy > 0 ? cy - 1 : 0; r <= y1; r++)
                    {
                        // cells beside each other lie after each other
                        int end = start[r * _gx + x1 + 1];
                        for (int j = start[r * _gx + x0]; j < end; j++)
                        {
                            float dx = px[j] - x, dy = py[j] - y;
                            if (dx * dx + dy * dy < h2 && j != i && n < Nb && A[j].Jet != 1) nb[o + n++] = j;
                        }
                    }
                    _nbn[i] = n;
                }
        }

        internal static float GA = 5f, GB = 0.4f, GC = 3f, GD = 1.2f, GE = 400f, GF = 5f, GG = 60f, GH = 0.7f, GI = 100f, GJ = 6f, GK = 3f, GS = 0.05f;
        internal static float K = 0.045f, Kn = 0.10f, KT = 0.1f;

        private unsafe void Press(int from, int to)
        {
            float inv = 1f / _h, let = Mathf.Lerp(0.25f, GH, Now.Thick * Now.Thick), k0 = Mathf.Lerp(K, KT, Now.Thick) * _firm, kn = Kn * Mathf.Sqrt(_firm);
            fixed (float* px = _px, py = _py, nq = _nq, nx = _nx, ny = _ny)
            fixed (int* nb = _nb)
                for (int i = from; i < to; i++)
                {
                    float r = 0f, rn = 0f, x = px[i], y = py[i];
                    for (int e = i * Nb, end = e + _nbn[i]; e < end; e++)
                    {
                        int j = nb[e];
                        float dx = x - px[j], dy = y - py[j], l = (float)System.Math.Sqrt(dx * dx + dy * dy), q = 1f - l * inv;
                        if (q <= 0f) { nq[e] = 0f; continue; }
                        if (l < 1e-6f) { dx = i < j ? 1e-5f : -1e-5f; dy = 0f; l = 1e-5f; }
                        float o = 1f / l, qq = q * q;
                        nq[e] = q; nx[e] = dx * o; ny[e] = dy * o;
                        r += qq; rn += qq * q;
                    }
                    r = k0 * (r - _rho0);
                    // a little is let go: blobs in a thin sheet have few round them, and would bunch up
                    _rho[i] = r < 0f ? r * let : r;
                    _near[i] = kn * rn;
                }
        }

        private unsafe void Apart(int from, int to)
        {
            float most = 0.35f * S, half = 0.5f * _h;
            fixed (float* rho = _rho, near = _near, nq = _nq, nx = _nx, ny = _ny)
            fixed (int* nb = _nb)
                for (int i = from; i < to; i++)
                {
                    float mx = 0f, my = 0f, ri = rho[i], ni = near[i];
                    for (int e = i * Nb, end = e + _nbn[i]; e < end; e++)
                    {
                        float q = nq[e];
                        if (q <= 0f) continue;
                        int j = nb[e];
                        float f = half * q * (ri + rho[j] + (ni + near[j]) * q);
                        mx += nx[e] * f; my += ny[e] * f;
                    }
                    float ml = mx * mx + my * my;
                    if (ml > most * most) { ml = most / (float)System.Math.Sqrt(ml); mx *= ml; my *= ml; }
                    _move[i].x = mx; _move[i].y = my;
                }
        }

        /// <summary>Moves them there, and back inside the wall.</summary>
        private void Put(int from, int to)
        {
            float r = 0.5f * S, stay = Mathf.Clamp01(1.6f * Now.Thick - 0.4f), coat = GD * Now.Cling;
            for (int i = from; i < to; i++)
            {
                ref Dot a = ref A[i];
                // heavy goo that comes off a wall tears, and leaves some of it there
                if (a.Jet == 0 && a.D < 0.85f * S && a.Seed < coat && a.Hint >= 0 && a.Hint < FillShape.N - 1)
                {
                    float off = Vector2.Dot(_move[i], a.N);
                    if (off > 0f) _move[i] -= a.N * (off * stay);
                }
                a.P.x += _move[i].x; a.P.y += _move[i].y;
                _px[i] = a.P.x; _py[i] = a.P.y;
                if (a.Jet == 1) continue;
                // deep inside the wall need not be looked for until it may have come near
                float went = _it == 0 ? Mathf.Abs(a.P.x - a.O.x) + Mathf.Abs(a.P.y - a.O.y) : Mathf.Abs(_move[i].x) + Mathf.Abs(_move[i].y);
                a.Safe -= went + _wallWay;
                if (a.Safe > 0f) continue;
                Vector2 at;
                int k = Shape.Nearest(a.P, a.Hint, out a.D, out a.N, out at, a.D > 2.4f * S || (_no + i & 31) == 0 || a.Age < 0.02f);
                a.Safe = a.D - 2.5f * S;
                a.Hint = (short)k;
                if (k == FillShape.N - 1 && Mathf.Abs(at.x) < Shape.Gap - 0.3f * S) continue;     // the opening
                if (a.D < r)
                {
                    Vector2 back = a.N * (r - a.D);
                    a.P += back; a.O += back;
                    _px[i] = a.P.x; _py[i] = a.P.y;
                    a.D = r;
                }
            }
        }

        /// <summary>How fast they are now: neighbours drag each other along, the wall holds.</summary>
        private unsafe void Slow(int from, int to)
        {
            float inv = 1f / _dt, ih = 1f / _h, h = _dt;
            float thick = Mathf.Clamp01(Now.Thick), share = 0.03f + 0.22f * thick * thick;
            for (int i = from; i < to; i++)
            {
                Vector2 v = (A[i].P - A[i].O) * inv;
                if (A[i].Jet != 1)
                {
                    float wx = 0f, wy = 0f, w = 0f, alone = Mathf.Clamp01(1f - _nbn[i] / 7f);
                    fixed (float* px = _px, py = _py, ox = _wx, oy = _wy, nq = _nq)
                    fixed (int* nb = _nb)
                    {
                        float x = px[i], y = py[i];
                        for (int e = i * Nb, end = e + _nbn[i]; e < end; e++)
                        {
                            int j = nb[e];
                            float dx = px[j] - x, dy = py[j] - y, q = 1f - (float)System.Math.Sqrt(dx * dx + dy * dy) * ih;
                            if (q <= 0f) { nq[e] = 0f; continue; }
                            wx += ox[j] * q; wy += oy[j] * q; w += q;
                            nq[e] = q * (2f - q);
                        }
                    }
                    if (w > 0f) { float s = share * w / (w + 0.5f); v.x += (wx / w * inv - v.x) * s; v.y += (wy / w * inv - v.y) * s; }
                    int k = A[i].Hint;
                    if (k >= 0 && (k < FillShape.N - 1 || Shut) && A[i].D < 1.6f * S)
                    {
                        Vector2 wall = Shape.V[k], rel = v - wall, n = A[i].N;
                        float vn = Vector2.Dot(rel, n);
                        if (A[i].D < 0.55f * S && vn < 0f) { rel -= n * vn; vn = 0f; }
                        Vector2 along = rel - n * vn;
                        float sp = along.magnitude;
                        // what touches the wall is held, what runs on top of it hardly: the front of a sheet rolls over.
                        // Goo that is slow is nearly stuck
                        bool touch = A[i].D < 0.85f * S;
                        float grip = Now.Cling * ((touch ? GA + 18f * alone : GB) + 260f * thick * 0.06f / (0.06f + sp * sp * GC) * (touch ? 1f : 0.35f));
                        // some of it stays behind as a coat, and creeps down slowly
                        if (touch && A[i].Seed < GD * Now.Cling) grip += GE * Now.Cling * (Shape.Wet[k] < 2.5f ? 1f : 0.2f) * (sp < 0.35f ? 1f : Mathf.Clamp01(Shape.Wet[k] - 0.7f));
                        rel = along * Mathf.Exp(-grip * h) + n * (vn > 0f ? vn * Mathf.Exp(-Now.Cling * 30f * h) : vn);
                        v = rel + wall;
                    }
                }
                if (_tired > 0f) v *= 1f - _tired;
                A[i].Crowd += (Mathf.Min(1f, _nbn[i] / 11f) - A[i].Crowd) * 0.15f;
                _move[i] = v;
            }
        }

        // ------------------------------------------------------------------ the wall

        private readonly float[] _wet = new float[FillShape.N], _pull = new float[FillShape.N];

        /// <summary>How thick the goo lies along the wall, and which way it is drier.</summary>
        private void Wetness()
        {
            var w = Shape.Wet;
            const int n = FillShape.N;
            System.Array.Clear(_wet, 0, n);
            for (int i = 0; i < Count; i++) if (A[i].Jet == 0 && A[i].Hint >= 0 && A[i].D < 2.4f * S) _wet[A[i].Hint]++;
            float len = 0f;
            for (int i = 0; i < n - 1; i++) len += (Shape.P[i + 1] - Shape.P[i]).magnitude;
            float per = Mathf.Max(1e-6f, len / (n - 1) / S);
            for (int i = 0; i < n; i++) { float a = _wet[Mathf.Max(0, i - 1)] + 2f * _wet[i] + _wet[Mathf.Min(n - 1, i + 1)]; w[i] = 0.25f * a / per; }
            for (int i = 0; i < n; i++)
            {
                _pull[i] = 0f;
                if (w[i] < 0.9f) continue;
                // the nearest dry places both ways
                int up = 0, down = 0;
                for (int k = 1; k < n; k++) { if (i + k >= n - 1) { up = 999; break; } if (w[i + k] < 0.6f) { up = k; break; } }
                for (int k = 1; k < n; k++) { if (i - k < 1) { down = 999; break; } if (w[i - k] < 0.6f) { down = k; break; } }
                if (up == 0) up = 999; if (down == 0) down = 999;
                if (up == 999 && down == 999) continue;
                int near = Mathf.Min(up, down);
                float s = Mathf.Clamp01((w[i] - 0.9f) / 1.2f) / (1f + 0.06f * near);
                _pull[i] = up < down ? s : -s;
            }
        }

        // along the points (up) is the way (N.y, -N.x)
        private float Pull(int k) => _pull[k];

        private void Leave()
        {
            int k = 0;
            for (int i = 0; i < Count; i++)
            {
                if (A[i].Jet != 1 && A[i].P.y < -0.2f * S && Shape.Gap > 0f && Mathf.Abs(A[i].P.x) < Shape.Gap + S && A[i].Hint == FillShape.N - 1)
                {
                    if (LeftN >= Left.Length) System.Array.Resize(ref Left, LeftN * 2);
                    Left[LeftN++] = new Leaver { P = A[i].P, V = A[i].V };
                    Gone++;
                    continue;
                }
                A[k++] = A[i];
            }
            Count = k;
        }
    }
}
