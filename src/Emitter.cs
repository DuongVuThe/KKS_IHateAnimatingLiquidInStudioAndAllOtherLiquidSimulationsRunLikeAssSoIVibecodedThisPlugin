// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>A button that can be keyed: fires once each time its value rises, and again in every loop.</summary>
    internal class Trigger
    {
        public float Value;
        private float _was;
        private bool _pressed;

        public void Press() { _pressed = true; }
        public void Forget() { _pressed = false; _was = 0f; Value = 0f; }
        public void NewLoop() { _was = 0f; }

        /// <summary>Once per frame. Keys only count while Timeline plays, so setting the value to key it does not fire it.</summary>
        public bool Fires(bool playing)
        {
            bool f = _pressed || (playing && Value > 0.5f && _was <= 0.5f);
            _pressed = false;
            _was = Value;
            return f;
        }
    }

    /// <summary>A point strings are tied to, on one of an emitter's two ends.</summary>
    internal struct HeldPt
    {
        public Emitter Em;
        public int Which;            // 0 source, 1 other end
        public Vector3 Off;          // right, forward, out
        public bool Used;
        // a string's end flying from the source to the other end: -1 = not flying, else how far, 0..1
        public float Fly;
        public Vector3 Off2;         // where it holds on at the other end
        public Vector3 Bend;         // the way bends this much to the side (right, forward), times its length
    }

    /// <summary>One place goo comes from: an item or folder it pours or squirts out of, and a second one strings can run to.</summary>
    internal class Emitter
    {
        public int Id;
        public string Name = "Goo";
        public float[] P = Params.Defaults();
        public readonly Place Src = new Place(), Second = new Place();
        public readonly ShaderSource Shader = new ShaderSource();
        /// <summary>0.13.0: the movement its fade bursts are keyed from.</summary>
        public StrokeSetup Strokes = new StrokeSetup();
        /// <summary>0.20.0: a puddle's shape painted by hand (used while Painted is its shape).</summary>
        public readonly PuddleShape Shape = new PuddleShape();
        public readonly Trigger Squirt = new Trigger(), Burst = new Trigger(), Between = new Trigger(), Clear = new Trigger();
        /// <summary>A burst like BURST whose goo vanishes soon and may pass through everything (0.9.0).</summary>
        public readonly Trigger FadeBurst = new Trigger();
        /// <summary>0.14.0: a batch of bubbles.</summary>
        public readonly Trigger Foam = new Trigger();
        /// <summary>0.23.0: goo is pumped into its flat, unseen shape.</summary>
        public readonly Trigger Filling = new Trigger();
        private Fill _fill;
        public Fill Fill => _fill ?? (_fill = new Fill(this));
        /// <summary>0.10.0: a puddle's ripples die down at once.</summary>
        public readonly Trigger Calm = new Trigger();
        /// <summary>0 goo, 1 rain, 2 puddle (0.10.0).</summary>
        public int Kind => Mathf.Clamp(Mathf.RoundToInt(this[Pm.Kind]), 0, 2);
        public bool IsGoo => Kind == 0;
        public bool IsRain => Kind == 1;
        public bool IsPuddle => Kind == 2;
        /// <summary>0.20.0: a puddle whose shape is painted.</summary>
        public bool IsPainted => Kind == 2 && this[Pm.PudPaint] > 0.5f;

        public float this[Pm k] => P[(int)k];
        public Vector4 Colour => new Vector4(this[Pm.ColR], this[Pm.ColG], this[Pm.ColB], this[Pm.Clear]);

        // what each source has for itself since 0.5.0 (scene-wide before)
        /// <summary>How its goo is drawn built-in.</summary>
        public GooLook Look = new GooLook();
        public bool ClearAtLoop;
        /// <summary>The goo of its pile stays this much, m3 (what is poured on is taken from inside it); 0 = off.</summary>
        public float Keep;
        /// <summary>Seconds a clear of its goo takes to fade it out.</summary>
        public float ClearFade;
        /// <summary>Most blobs of its own; the oldest make room for new ones.</summary>
        public int MaxBlobs = 1200;
        public bool FloorOn = true, UsePlanes = true;
        /// <summary>Studio items and characters its goo lands on.</summary>
        public readonly List<int> Surfaces = new List<int>();
        /// <summary>Of an item, only these meshes (paths); an item that is not here collides with all of it.</summary>
        public readonly Dictionary<int, HashSet<string>> Picked = new Dictionary<int, HashSet<string>>();

        /// <summary>0.22.0: of these (by Studio key) only the outside: goo from inside flies out through the wall.</summary>
        public readonly HashSet<int> Outside = new HashSet<int>();

        /// <summary>What lands where, from another source (or the scene's list).</summary>
        public void TakeSurfaces(List<int> keys, Dictionary<int, HashSet<string>> picked, HashSet<int> outside)
        {
            if (keys == Surfaces) return;
            Outside.Clear();
            if (outside != null) Outside.UnionWith(outside);
            Surfaces.Clear(); Surfaces.AddRange(keys);
            Picked.Clear();
            foreach (var kv in picked) Picked[kv.Key] = new HashSet<string>(kv.Value);
        }

        public int Index;                     // in GooSystem.Emitters: what blobs carry
        public GooSystem Sys;
        public int Fired, Bursts;             // squirts and bursts so far, for the tests

        private float _shotT = -1f, _pulseEnd, _pulseS, _carry, _clock;
        private int _pulse = -1;
        private int _rope = -1;               // last blob of the rope coming out
        private readonly int[] _out = { -1, -1, -1, -1 };     // drops swelling at the outlet
        private Vector3 _aim;

        private StrandSolver S => Sys.Strands;

        /// <summary>Is this blob still swelling at the outlet?</summary>
        public bool Owns(int i)
        {
            if (i == _rope) return true;
            for (int k = 0; k < _out.Length; k++) if (_out[k] == i) return true;
            return false;
        }

        /// <summary>Waves start over with the loop, so each loop is the same.</summary>
        public void LoopStart() { _clock = 0f; }

        /// <summary>Seconds since the loop started (a puddle's idle waves).</summary>
        public float Clock => _clock;

        /// <summary>Forgets what is flowing; what is out stays.</summary>
        public void Reset()
        {
            _shotT = -1f; _pulse = -1; _rope = -1; _carry = 0f; _clock = 0f;
            _units.Clear(); _order.Clear(); _unitAt = 0; _roots.Clear(); _jets.Clear();
            _foams.Clear(); _foamCarry = 0f;
            Fill.Stop();
            for (int i = 0; i < _out.Length; i++) _out[i] = -1;
            // strings still on their way fly on loose, so none stops in the air
            foreach (var s in _shots) if (Alive(s.Tip) && S.N[s.Tip].St == Ns.Held && S.N[s.Tip].Holder == s.Slot) LetGo(s.Tip);
            _shots.Clear();
        }

        public void Evaluate(float dt) { Src.Evaluate(dt); Second.Evaluate(dt); }

        public void Triggers(bool playing)
        {
            bool goo = IsGoo;
            // a rain or a puddle has none of these: a key fires into nothing
            if (Squirt.Fires(playing) && goo) StartSquirt();
            if (Burst.Fires(playing) && goo) StartBurst();
            if (FadeBurst.Fires(playing) && goo) StartBurst(true);
            if (Filling.Fires(playing) && goo) Fill.Start();
            if (Between.Fires(playing) && goo) MakeBetween();
            if (Calm.Fires(playing) && IsPuddle) Calmed = true;
            FoamTrigger(playing);
        }

        // ------------------------------------------------------------------ bubbles (0.14.0)

        private struct Batch { public int Left; public float Every, T; }
        private readonly List<Batch> _foams = new List<Batch>();
        private float _foamCarry;
        public int Foams;                     // batches so far, for the tests

        /// <summary>BUBBLES was pressed or keyed: a batch starts. On its own, as it also works while a recording is shown.</summary>
        public void FoamTrigger(bool playing)
        {
            // while all is frozen keys must not pile up: one batch waits
            if (Foam.Fires(playing) && IsGoo && (!Sys.Frozen || _foams.Count == 0)) StartFoam();
        }

        public void StartFoam()
        {
            Foams++;
            int n = Mathf.Clamp(Mathf.RoundToInt(this[Pm.BbCount]), 1, BubbleSet.Most);
            _foams.Add(new Batch { Left = n, Every = Mathf.Max(0f, this[Pm.BbOver]) / n });
        }

        /// <summary>Bubbles are coming, or will.</summary>
        public bool Foaming => IsGoo && (_foams.Count > 0 || this[Pm.BbSteady] > 0f);

        /// <summary>The bubbles that start in this step.</summary>
        public void FoamStep(float dt, float from, float to)
        {
            if (!IsGoo || !Src.Ok) return;
            float steady = this[Pm.BbSteady];
            if (_foams.Count == 0 && steady <= 0f) { _foamCarry = 0f; return; }
            Vector3 a = Vector3.Lerp(Src.Was, Src.Pos, from), b = Vector3.Lerp(Src.Was, Src.Pos, to);
            for (int i = 0; i < _foams.Count; i++)
            {
                var f = _foams[i];
                f.T += dt;
                while (f.Left > 0 && f.T >= 0f) { Sys.Foam.Add(this, b); f.Left--; f.T -= f.Every; }
                if (f.Left <= 0) _foams.RemoveAt(i--); else _foams[i] = f;
            }
            if (steady <= 0f) { _foamCarry = 0f; return; }
            _foamCarry += steady * dt;
            int n = Mathf.Min(BubbleSet.Most, (int)_foamCarry);
            _foamCarry -= n;
            for (int k = 0; k < n; k++) Sys.Foam.Add(this, Vector3.Lerp(a, b, Sys.Foam.Rnd()));
        }

        /// <summary>CALM was pressed or keyed: the puddle takes it (Puddles).</summary>
        public bool Calmed;

        /// <summary>The last blob of the rope coming out, -1 = nothing is flowing.</summary>
        /// <summary>Goo is leaving it now or this frame (a pour, a squirt, a burst or strings on their way).</summary>
        public bool Busy => (this[Pm.Emitting] > 0.5f && !IsPuddle) || _shotT >= 0f || _unitAt < _units.Count || _jets.Count > 0 || _shots.Count > 0 || _roots.Count > 0 || Foaming || Fill.Busy;

        public int RopeEnd => Alive(_rope) && (_shotT >= 0f || this[Pm.Emitting] > 0.5f) ? _rope : -1;

        private Vector3 _from, _to;           // the way the source made in this step

        /// <summary>
        /// Lays out the goo of one step, after that step was simulated: goo that is laid first and then moved would
        /// be a whole step away from the source when it is drawn, 13 cm at 8 m/s. `from`, `to`: this step's part of
        /// the frame, 0..1.
        /// </summary>
        public void Step(float dt, float from, float to)
        {
            _clock += dt;
            _from = Vector3.Lerp(Src.Was, Src.Pos, from);
            _to = Vector3.Lerp(Src.Was, Src.Pos, to);
            if (_shots.Count > 0) Shots(dt);
            if (!Src.Ok) { _rope = -1; return; }
            if (!IsGoo)
            {
                EndRope();
                if (IsRain) Raining(dt);
                return;
            }
            FoamStep(dt, from, to);
            Fill.Step(dt, from, to);
            if (_roots.Count > 0) Roots(dt);
            if (_unitAt < _units.Count) Bursting(dt);
            if (_jets.Count > 0) Juicing(dt);
            if (_shotT >= 0f) Squirting(dt);
            else if (this[Pm.Emitting] > 0.5f) Pour(dt);
            else EndRope();
        }

        private bool Alive(int i) => i >= 0 && i < S.NCount && S.N[i].St != Ns.Dead && S.N[i].Em == Index;

        // ------------------------------------------------------------------ squirting

        public void StartSquirt()
        {
            Fired++;
            EndRope();
            _shotT = 0f;
            _pulse = -1;
        }

        private void Squirting(float dt)
        {
            int n = Mathf.Max(1, (int)this[Pm.Pulses]);
            float iv = Mathf.Max(0.05f, this[Pm.Interval]);
            int k = Mathf.FloorToInt(_shotT / iv + 1e-4f);
            if (k < n && k != _pulse)
            {
                EndRope();
                _pulse = k;
                float r = Mathf.Repeat(Mathf.Sin(k * 12.9898f + Id * 78.233f) * 43758.5453f, 1f);
                _pulseS = Mathf.Max(0.1f, (1f - this[Pm.Fade] * k / Mathf.Max(1f, n - 1f)) * (1f + this[Pm.Vary] * (r - 0.5f)));
                _pulseEnd = k * iv + Mathf.Min(0.95f * iv, this[Pm.RopeTime]);
                _carry = 0f;
            }
            if (_shotT < _pulseEnd) Rope(dt, Mathf.Max(0.8f, this[Pm.Speed]) * (0.4f + 0.6f * _pulseS), _pulseS);
            else EndRope();
            _shotT += dt;
            if (_shotT > n * iv) { _shotT = -1f; _pulse = -1; EndRope(); }
        }

        /// <summary>A rope leaving the source; blobs are laid along the way it covers in this step.</summary>
        private void Rope(float dt, float speed, float strength)
        {
            float gap = Mathf.Max(0.006f, 1.7f * this[Pm.Thickness]);
            // fast goo is laid wider apart (but never so wide that it is divided at once), or it would use up every blob there is
            gap = Mathf.Max(gap, Mathf.Min(0.003f * speed, 0.9f * Mathf.Max(0.012f, 3.2f * this[Pm.Thickness])));
            Vector3 right, fwd;
            Src.Frame(out right, out fwd);
            _carry += speed * dt;
            int guard = 0;
            while (_carry >= gap && guard++ < 64)
            {
                _carry -= gap;
                float at = _carry, w = this[Pm.Wobble], t = _clock - at / Mathf.Max(0.1f, speed);
                if (!Alive(_rope))
                {
                    _rope = -1;
                    _aim = (right * (S.Rnd() - 0.5f) + fwd * (S.Rnd() - 0.5f)) * (2f * this[Pm.Spread] * Mathf.Deg2Rad);
                }
                Vector3 d = Src.Dir + _aim
                    + right * (0.035f * w * Mathf.Sin(t * 47f + Id) + 0.02f * w * Mathf.Sin(t * 103f + 1.7f))
                    + fwd * (0.035f * w * Mathf.Sin(t * 39f + 2.1f + Id) + 0.02f * w * Mathf.Sin(t * 91f));
                d.Normalize();
                float th = this[Pm.Thickness] * (0.85f + 0.2f * Mathf.Sin(t * 71f + Id * 1.3f) + 0.12f * Mathf.Sin(t * 163f + 0.7f)) * Mathf.Sqrt(Mathf.Max(0.1f, strength));
                if (_rope < 0) th *= 1.3f;
                float vol = 3.14159f * th * th * gap * this[Pm.Rate];
                Vector3 src = Vector3.Lerp(_to, _from, Mathf.Clamp01(at / Mathf.Max(1e-4f, speed * dt)));
                // it left the source a part of a step ago, and has slowed down and fallen since then as the ones before it did
                float flown = at / Mathf.Max(0.1f, speed), air = this[Pm.AirDrag], fall = this[Pm.Gravity], slow = Mathf.Exp(-air * flown);
                Vector3 vel = (d * speed + Src.Vel * 0.6f) * slow + Vector3.down * (fall * flown);
                Vector3 pos = src + d * (at * 0.5f * (1f + slow)) + Vector3.down * (0.5f * fall * flown * (flown + 0.5f * dt));
                int i = S.NewNode(pos, vel, vol, Index, this[Pm.Lifetime]);
                if (i < 0) return;
                S.N[i].Ignore = 0.03f;
                S.N[i].R = th;
                // it pays out freely: a link of another length than the gap would yank each new blob after the last, or push it aside
                if (_rope >= 0)
                {
                    int l = S.NewLink(_rope, i, Vector3.Distance(S.N[_rope].P, S.N[i].P));
                    if (l >= 0) S.L[l].Jet = true;
                }
                _rope = i;
                if (S.Rnd() < this[Pm.Scatter] * 0.22f)
                {
                    int j = S.NewNode(src + d * at, (d + S.RndDir() * 0.16f).normalized * speed * (0.8f + 0.35f * S.Rnd()), vol * (0.06f + 0.2f * S.Rnd()), Index, this[Pm.Lifetime]);
                    if (j >= 0) { S.N[j].Ignore = 0.04f; S.N[j].Webbed = true; }
                }
            }
        }

        /// <summary>The end of a rope stays on the source and is drawn out into a thread.</summary>
        private void EndRope()
        {
            if (_rope >= 0 && Alive(_rope) && this[Pm.StayOn] > 0.5f && Src.Ok)
            {
                float r = 0.5f * this[Pm.Thickness];
                int h = Hold(0, Vector3.zero, 3.14159f * r * r * 0.03f);
                if (h >= 0)
                {
                    S.NewLink(_rope, h, Vector3.Distance(S.N[h].P, S.N[_rope].P), true);
                }
            }
            _rope = -1;
        }

        // ------------------------------------------------------------------ burst

        private readonly List<KeyValuePair<int, int>> _pairs = new List<KeyValuePair<int, int>>();

        /// <summary>
        /// Which fingers are beside each other: the edges of the hull of their directions, which divides the part of the
        /// sphere they are on into triangles. No crossings, no gaps.
        /// </summary>
        private void Pairs(int n)
        {
            _pairs.Clear();
            if (n < 2) return;
            if (n < 4)
            {
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) _pairs.Add(new KeyValuePair<int, int>(i, j));
                return;
            }
            var have = new HashSet<int>();
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    for (int k = j + 1; k < n; k++)
                    {
                        Vector3 a = _units[i].Dir, c = Vector3.Cross((_units[j].Dir - a) * 10f, (_units[k].Dir - a) * 10f);
                        if (c.sqrMagnitude < 1e-12f) continue;
                        c.Normalize();
                        bool over = false, under = false;
                        for (int m = 0; m < n && !(over && under); m++)
                        {
                            if (m == i || m == j || m == k) continue;
                            float d = Vector3.Dot(_units[m].Dir - a, c);
                            if (d > 1e-6f) over = true; else if (d < -1e-6f) under = true;
                        }
                        if (over && under) continue;
                        // outwards; the face that closes the open side of a narrow burst is not between neighbours
                        if (over) c = -c;
                        if (Vector3.Dot(c, a) < 0.1f) continue;
                        Pair(have, i, j, n); Pair(have, j, k, n); Pair(have, i, k, n);
                    }
            // all in one direction: one after the other
            if (_pairs.Count == 0) for (int i = 0; i + 1 < n; i++) _pairs.Add(new KeyValuePair<int, int>(i, i + 1));
        }

        private void Pair(HashSet<int> have, int a, int b, int n)
        {
            if (have.Add(a * n + b)) _pairs.Add(new KeyValuePair<int, int>(a, b));
        }

        private struct Finger { public float T, Speed, Vol; public Vector3 Dir; public int[] Near; public int[] Blobs; public bool Drop; public int Root; }
        private readonly List<Finger> _units = new List<Finger>();
        private readonly List<int> _order = new List<int>();
        private int _unitAt, _rows;
        private float _burstT;
        private readonly List<KeyValuePair<int, float>> _roots = new List<KeyValuePair<int, float>>();
        private int[] _rootOf = new int[0];

        /// <summary>
        /// One mass of goo: fingers of blobs from the source outwards, tied to the fingers beside them.
        ///
        /// The speed grows from nothing at the root to Strength at the tip, so it reaches from the source to the tips
        /// from the first moment. While the ties hold it is one mass; as they part it tears into strings.
        /// </summary>
        public void StartBurst(bool fade = false)
        {
            Bursts++;
            if (fade && this[Pm.FbKeep] > 0.5f) { StartJuice(); return; }
            _burstFade = fade;
            _units.Clear(); _order.Clear();
            _unitAt = 0;
            _burstT = 0f;
            float total = this[Pm.BurstMl] * 1e-6f * this[Pm.Rate], drops = total * this[Pm.BurstDrops], mass = total - drops;
            int f = mass > 1e-9f ? Mathf.Max(1, (int)this[Pm.BurstFingers]) : 0;
            // faster = further apart: more blobs along a finger instead of longer gaps
            _rows = Mathf.Clamp(5 + Mathf.RoundToInt(this[Pm.BurstSpeed] * 0.6f), 5, 12);
            float dr = 0.004f * this[Pm.BurstDrop], dv = 4.18879f * dr * dr * dr;
            int nd = drops > 1e-9f ? Mathf.Max(1, Mathf.RoundToInt(drops / dv)) : 0;
            int most = Mathf.Max(60, MaxBlobs / 4);
            while (f * _rows + nd > most && (f > 5 || _rows > 5 || nd > 10))
            {
                if (nd > 10 && nd > most / 4) nd = Mathf.Max(10, (int)(nd * 0.8f));
                else if (_rows > 5) _rows--;
                else if (f > 5) f--;
                else nd = Mathf.Max(10, nd - 5);
            }
            MakeFingers(f, mass, false);
            MakeFingers(nd, drops, true);
            for (int i = 0; i < _units.Count; i++) _order.Add(i);
            _order.Sort((x, y) => _units[x].T != _units[y].T ? _units[x].T.CompareTo(_units[y].T) : x.CompareTo(y));
            // which fingers are beside each other
            bool join = this[Pm.BurstJoin] > 0.001f;
            if (join) Pairs(f);
            // a fifth of the goo is in the sheet, the rest in the strings
            _filmVol = join && _pairs.Count > 0 ? 0.22f * mass / (_pairs.Count * Mathf.Max(1, Mathf.RoundToInt(0.68f * (_rows - 1)))) : 0f;
            _filmLeft = _filmVol > 0f ? 0.22f * mass : 0f;
            for (int i = 0; i < f; i++)
            {
                var u = _units[i];
                if (_filmVol > 0f) u.Vol *= 0.78f;
                u.Near = join ? Beside(i) : Nearest(i, f, 3);
                u.Blobs = new int[_rows];
                for (int k = 0; k < _rows; k++) u.Blobs[k] = -1;
                _units[i] = u;
            }
            // roots at the source: several fingers share one
            _rootOf = new int[Mathf.Max(1, Mathf.CeilToInt(f / 5f))];
            for (int i = 0; i < _rootOf.Length; i++) _rootOf[i] = -1;
        }

        // ------------------------------------------------------------------ a burst that keeps its shape (0.13.0)

        private struct Jet { public float T; public Vector3 Dir; public float Far; public bool Drop; public int Root; public float Speed; }
        private readonly List<Jet> _jets = new List<Jet>();
        private float _jetT;

        /// <summary>
        /// FADE BURST as juice: crooked strands and a few round drops. Where each blob will stop is worked out first,
        /// and it leaves as fast as that is far; all slow down alike. So a strand is a small copy of itself that grows,
        /// and no string physics touches it (Node.Keep).
        /// 0.17.0: on top of that they fly on (Node.Fly), and no two bursts are alike.
        /// </summary>
        private void StartJuice()
        {
            uint others = Dice();
            try { PlanJuice(); }
            finally { _dice = S.Rand; S.Rand = others; }
        }

        // 0.17.0: its own dice, which start over with Timeline's loop: every pass has the same bursts, and no other goo
        // is thrown differently because of them
        private uint _dice;

        /// <summary>Timeline's loop starts: the first burst in it is the same one each time.</summary>
        public void JuiceLoop() { _dice = 0; }

        private uint Dice()
        {
            uint others = S.Rand;
            S.Rand = _dice != 0 ? _dice : (uint)(Index + 1) * 2654435761u | 1u;    // not Id: that is a new one each time a scene opens
            return others;
        }

        private void PlanJuice()
        {
            if (_jets.Count == 0) _jetT = 0f;
            Vector3 right, fwd;
            Src.Frame(out right, out fwd);
            int n = Mathf.RoundToInt(this[Pm.FbStrands]), nd = Mathf.RoundToInt(this[Pm.FbDrops]);
            float wide = this[Pm.BurstSpread] * Mathf.Deg2Rad, uneven = this[Pm.BurstUneven], turn = S.Rnd() * 6.2831853f;
            // even over the ring between the open middle and the spread
            float c0 = Mathf.Cos(wide * this[Pm.FbMiddle]), c1 = Mathf.Cos(wide);
            float varied = Mathf.Clamp01(this[Pm.FbVaried]), size = Mathf.Exp(0.6f * varied * (S.Rnd() - 0.5f));
            if (n > 0) n = Mathf.Max(1, Mathf.RoundToInt(n * (1f + 0.9f * varied * (S.Rnd() - 0.5f))));
            nd = Mathf.RoundToInt(nd * (1f + 1.2f * varied * (S.Rnd() - 0.5f)));
            // it leans a little to one side
            float la = S.Rnd() * 6.2831853f, lean = 0.3f * varied * S.Rnd();
            Vector3 axis = (Src.Dir + (right * Mathf.Cos(la) + fwd * Mathf.Sin(la)) * lean).normalized;
            // one or two long streaks among shorter ones
            int long1 = (int)(S.Rnd() * n), long2 = S.Rnd() < 0.5f ? (int)(S.Rnd() * n) : -1;
            float fly = this[Pm.FbFly];
            int first = _jets.Count;
            for (int i = 0; i < n + nd; i++)
            {
                bool drop = i >= n;
                float a, c;
                if (drop && n > 0 && S.Rnd() < 0.6f)
                {
                    // past the tip of a strand, a little beside it
                    var j = _jets[first + (int)(S.Rnd() * n) % n];
                    _jets.Add(new Jet { T = j.T, Dir = (j.Dir + S.RndDir() * 0.12f).normalized, Far = j.Far * (1.12f + 0.3f * S.Rnd()), Drop = true, Root = -1, Speed = fly * (0.8f + 0.7f * S.Rnd()) });
                    continue;
                }
                if (drop) { a = S.Rnd() * 6.2831853f; c = Mathf.Lerp(c0, c1, S.Rnd()); }
                else { a = turn + (i + (0.6f + 0.9f * varied) * (S.Rnd() - 0.5f)) * 6.2831853f / n; c = Mathf.Lerp(c0, c1, 0.15f + 0.85f * S.Rnd()); }
                float s = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                float q = S.Rnd(), much = drop ? size : i == long1 || i == long2 ? size * (1f + 0.6f * varied) : size * Mathf.Lerp(1f, 0.4f + 0.75f * q, varied);
                _jets.Add(new Jet
                {
                    T = _jetT + this[Pm.BurstTime] * S.Rnd(),
                    Dir = (axis * c + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * s).normalized,
                    Far = this[Pm.FbReach] * much * Mathf.Lerp(1f, 0.45f + 0.75f * S.Rnd(), uneven) * (drop ? 0.7f + 0.6f * S.Rnd() : 1f),
                    Drop = drop,
                    Speed = fly * Mathf.Sqrt(much) * (0.85f + 0.3f * S.Rnd()) * (drop ? 0.9f + 0.5f * S.Rnd() : 1f),
                });
            }
        }

        private void Juicing(float dt)
        {
            bool was = S.Unlimited;
            S.Unlimited = true;
            uint others = Dice();
            try
            {
                for (int i = 0; i < _jets.Count; i++)
                {
                    if (_jets[i].T > _jetT) continue;
                    Shoot(_jets[i]);
                    _jets.RemoveAt(i--);
                }
            }
            finally { S.Unlimited = was; _dice = S.Rand; S.Rand = others; }
            _jetT += dt;
        }

        private const int PathMost = 64;
        private readonly Vector3[] _path = new Vector3[PathMost + 1], _head = new Vector3[PathMost + 1];
        private readonly float[] _fat = new float[PathMost + 1], _way = new float[PathMost + 1];
        private readonly bool[] _gap = new bool[PathMost + 1];

        /// <summary>
        /// 0.17.0: where a strand of n blobs tears: at its thin places, at uneven distances. Into _gap; the blobs beside a
        /// gap get thinner, so that the dashes have rounded ends.
        /// </summary>
        private void Gaps(int n, float far)
        {
            for (int k = 0; k <= n; k++) _gap[k] = false;
            float tears = Mathf.Clamp01(this[Pm.FbBreak]);
            if (tears <= 0f) return;
            float dash = Mathf.Lerp(0.8f, 0.16f, Mathf.Sqrt(tears)) * n;
            float at = dash * (0.3f + 0.7f * S.Rnd());
            while (at < n - 1.5f)
            {
                int best = Mathf.Clamp(Mathf.RoundToInt(at), 1, n - 2), c = best;
                for (int k = Mathf.Max(1, c - 2); k <= Mathf.Min(n - 2, c + 2); k++) if (_fat[k] < _fat[best]) best = k;
                _gap[best] = true;
                if (S.Rnd() < 0.35f + 0.4f * tears && best + 1 <= n - 2) _gap[best + 1] = true;
                at = best + Mathf.Max(3f, dash * (0.45f + 1.1f * S.Rnd()));
            }
            for (int k = 1; k < n; k++)
                if (_gap[k]) _fat[k] *= 0.7f;
                else if (_gap[k - 1] || _gap[k + 1]) _fat[k] *= 0.85f;
        }

        private void Shoot(Jet j)
        {
            float thick = this[Pm.FbThick], vary = this[Pm.FbVary];
            if (j.Drop)
            {
                // mostly small ones, now and then a big one
                float q = S.Rnd();
                Kept(j.Dir * j.Far, thick * (0.3f + 0.65f * q * q), 1f, j.Dir * j.Speed, false);
                return;
            }
            // no two strands alike
            thick *= 1f + 0.9f * vary * (S.Rnd() - 0.5f);
            int n = Steps(j.Far, thick, 6);
            Path(j.Dir, j.Dir, j.Far, n, thick, vary, 0.22f);
            Gaps(n, j.Far);
            Vector3 stretch = j.Dir * (0.25f * j.Speed), whole = j.Dir * (0.85f * j.Speed);
            int prev = Hold(0, Vector3.zero, 1e-9f);
            if (prev >= 0)
            {
                S.N[prev].Keep = true; S.N[prev].Width = S.N[prev].R = S.N[prev].Rd = _fat[0]; S.N[prev].Webbed = true;
                Flying(prev, 0f, whole, false);
                // it lets go while the strand is still shooting out
                _roots.Add(new KeyValuePair<int, float>(prev, 0.5f * this[Pm.FbOut]));
            }
            float seed = S.Rnd();
            int fork = n >= 8 && S.Rnd() < 0.35f ? n / 4 + (int)(S.Rnd() * (n / 2)) : -1, at = -1;
            for (int k = 1; k <= n; k++)
            {
                int i = Kept(_path[k], _fat[k], k / (float)n, whole + stretch * (k / (float)n), _gap[k]);
                if (i < 0) return;
                S.N[i].Seed = Mathf.Repeat(seed + 12f * _way[k], 1f);
                if (prev >= 0) S.NewLink(prev, i, 0.003f);
                prev = i;
                if (k == fork) at = i;
            }
            if (at < 0) return;
            // a side arm: it leaves along the strand and bends away from it
            Vector3 from = _path[fork], head = _head[fork], side = S.RndDir();
            side = (side - j.Dir * Vector3.Dot(side, j.Dir)).normalized;
            float left = Mathf.Max(0.02f, j.Far * (1f - fork / (float)n) * (0.5f + 0.4f * S.Rnd())), root = _fat[fork], s0 = _way[fork], thin = 0.7f * thick;
            int m = Steps(left, thin, 4);
            Path(head, (j.Dir + side * (0.4f + 0.5f * S.Rnd())).normalized, left, m, thin, vary, 0.6f);
            Gaps(m, left);
            prev = at;
            for (int k = 1; k <= m; k++)
            {
                // out of the strand it starts as thick as it, never thicker
                float w = Mathf.Lerp(Mathf.Min(_fat[k], 0.8f * root), _fat[k], Mathf.Clamp01((k - 1) / 3f));
                float f = Mathf.Lerp(fork / (float)n, 1f, k / (float)m);
                int i = Kept(from + _path[k], w, f, whole + stretch * f + _head[k] * (0.1f * j.Speed * k / m), _gap[k]);
                if (i < 0) return;
                S.N[i].Seed = Mathf.Repeat(seed + 12f * (s0 + _way[k]), 1f);
                S.NewLink(prev, i, 0.003f, true);
                prev = i;
            }
        }

        private static int Steps(float far, float thick, int least) => Mathf.Clamp(Mathf.RoundToInt(far / JuiceShape.Gap(thick)), least, PathMost);

        /// <summary>
        /// A crooked way from 0 along `dir`, `far` long, in n steps, and how thick it is at each: it leaves along `head`,
        /// swings slowly from side to side and never bends sharply (JuiceShape). Into _path, _head, _fat, _way.
        /// </summary>
        private void Path(Vector3 head, Vector3 dir, float far, int n, float thick, float vary, float fine)
        {
            float crook = this[Pm.FbCrook], step = far / n;
            Vector3 u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(dir, u), d = head, p = Vector3.zero;
            var sway = new JuiceSway();
            // 0.17.0: one or two slow bends, however long it is: it is quick
            sway.Start(S, 0.45f * far, 0.95f * far);
            var width = new JuiceWidth();
            width.Start(S, thick, vary);
            _path[0] = p; _head[0] = d; _way[0] = 0f;
            for (int k = 0; k <= n; k++)
            {
                float s = k * step, w = JuiceWidth.Tip(width.At(S, s), (far - s) / thick, vary);
                // fine at the root, thickest near the tip: `thick` is what it is there
                _fat[k] = Mathf.Max(0.0004f, Mathf.Min(thick, thick * w / 1.45f) * Mathf.Lerp(fine, 1f, Mathf.SmoothStep(0f, 1f, s / (0.7f * far))));
                _way[k] = s;
                if (k == 0) continue;
                Vector2 q = sway.At(S, s - 0.5f * step) * (0.7f * crook);
                d = JuiceShape.Turn(d, (dir + u * q.x + v * q.y).normalized, step, Mathf.Max(0.8f * thick, Mathf.Min(_fat[k - 1], _fat[k])));
                p += d * step;
                _path[k] = p; _head[k] = d;
            }
            // as far as it should reach, bends or not
            float longer = far / Mathf.Max(0.3f * far, p.magnitude);
            for (int k = 1; k <= n; k++) _path[k] *= longer;
        }

        /// <summary>A blob that shoots out to `way` from the source and flies on at `fly`; f: how far along its strand; gap: between two dashes.</summary>
        private int Kept(Vector3 way, float width, float f, Vector3 fly, bool gap)
        {
            float brake = 2.3f / Mathf.Max(0.02f, this[Pm.FbOut]);
            // what it covers in all, in the solver's steps
            float h = StrandSolver.Step / 2f, e = Mathf.Exp(-brake * h), speed = (1f - e) / (e * h);
            int i = S.NewNode(Src.Pos + way * 0.03f, way * speed, Mathf.Max(1e-10f, 4.18879f * width * width * width), Index, this[Pm.Lifetime]);
            if (i < 0) return -1;
            ref Node n = ref S.N[i];
            n.Keep = true; n.Width = n.R = n.Rd = width; n.Webbed = true;
            n.Brake = brake;
            n.Ignore = 0.05f;
            Flying(i, f, fly, gap);
            return i;
        }

        /// <summary>0.17.0: it flies on by itself at `fly` and what the source did just now, and vanishes from the root to the tip.</summary>
        private void Flying(int i, float f, Vector3 fly, bool gap)
        {
            Fading(i);
            ref Node n = ref S.N[i];
            n.Flies = true;
            n.Brake = 2.3f / Mathf.Max(0.02f, this[Pm.FbOut]);
            n.Shot = n.V;
            n.Fly = fly + Vector3.ClampMagnitude(Src.Vel, 1.5f) * Mathf.Clamp01(this[Pm.FbFly] / 0.3f);
            n.Sag = 1.5f * this[Pm.FbFall] * (0.8f + 0.4f * f);
            float after = this[Pm.FadeAfter], time = Mathf.Max(0.05f, this[Pm.FadeTime]), tears = Mathf.Clamp01(this[Pm.FbBreak]);
            // all of it is gone when Fades after and Fade time are over
            float late = 0.5f * tears * time;
            n.FadeAt = n.Age + Mathf.Max(0.001f, after + late * f);
            n.FadeFor = time - late;
            if (!gap) return;
            n.Thin = true;
            n.FadeAt = n.Age + Mathf.Max(0.001f, 0.8f * this[Pm.FbOut] + (after + late) * f * Mathf.Lerp(1f, 0.5f, tears));
            n.FadeFor = Mathf.Min(n.FadeFor, 0.12f);
        }

        /// <summary>A saved root of a burst that was on its way: it need not wait.</summary>
        public void LetRootGo(int i) => _roots.Add(new KeyValuePair<int, float>(i, 0f));

        private float _filmVol, _filmLeft;
        private bool _burstFade;

        /// <summary>A blob of a FADE BURST: vanishes after its time, and may land on nothing.</summary>
        private void Fading(int i)
        {
            if (i < 0 || (!_burstFade && !S.N[i].Keep)) return;
            S.N[i].FadeAt = S.N[i].Age + Mathf.Max(0.001f, this[Pm.FadeAfter]);
            S.N[i].Through = this[Pm.FadeThrough] > 0.5f;
        }
        private readonly float[] _lump = new float[16];

        private int[] Beside(int i)
        {
            var l = new List<int>();
            foreach (var p in _pairs) { if (p.Key == i) l.Add(p.Value); else if (p.Value == i) l.Add(p.Key); }
            return l.ToArray();
        }

        private int[] Nearest(int i, int n, int want)
        {
            var near = new List<int>();
            for (int k = 0; k < want; k++)
            {
                int best = -1;
                float bd = -2f;
                for (int j = 0; j < n; j++)
                {
                    if (j == i || near.Contains(j)) continue;
                    float d = Vector3.Dot(_units[i].Dir, _units[j].Dir);
                    if (d > bd) { bd = d; best = j; }
                }
                // only real neighbours: all round, the next one can be far off
                if (best < 0 || (k > 0 && bd < 0.3f)) break;
                near.Add(best);
            }
            return near.ToArray();
        }

        private void MakeFingers(int n, float vol, bool drop)
        {
            if (n <= 0) return;
            Vector3 right, fwd;
            Src.Frame(out right, out fwd);
            float uneven = this[Pm.BurstUneven], cap = Mathf.Cos(this[Pm.BurstSpread] * Mathf.Deg2Rad), sum = 0f;
            int from = _units.Count;
            for (int i = 0; i < n; i++)
            {
                // spread evenly over the cap, then shaken: pure chance leaves holes on one side
                float c = Mathf.Lerp(1f, cap, (i + 0.15f + 0.7f * S.Rnd()) / n), s = Mathf.Sqrt(Mathf.Max(0f, 1f - c * c));
                float a = i * 2.399963f + (S.Rnd() - 0.5f) * 0.9f, far = S.Rnd();
                float w = 1f + uneven * 1.2f * (S.Rnd() - 0.5f);
                sum += w;
                _units.Add(new Finger
                {
                    T = this[Pm.BurstTime] * S.Rnd(),
                    Dir = (Src.Dir * c + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * s).normalized,
                    Speed = Mathf.Min(12f, this[Pm.BurstSpeed] * (drop ? 0.55f + 0.7f * far : Mathf.Lerp(1f, 0.45f + 0.95f * far * far, uneven))),
                    Vol = w, Drop = drop, Root = _rootsN(i),
                });
            }
            for (int i = from; i < _units.Count; i++)
            {
                var u = _units[i];
                u.Vol *= vol / sum;
                _units[i] = u;
            }
        }

        private static int _rootsN(int i) => i / 5;

        private void Bursting(float dt)
        {
            // a FADE BURST is gone in a moment: it does not count against the source's limit, or the goo already lying
            // there would be merged and dropped to make room for it
            if (!_burstFade) { BurstingNow(dt); return; }
            bool was = S.Unlimited;
            S.Unlimited = true;
            try { BurstingNow(dt); }
            finally { S.Unlimited = was; }
        }

        private void BurstingNow(float dt)
        {
            float hold = this[Pm.BurstHold], draw = Mathf.Clamp((0.10f + 0.5f * hold) * 2.6f / Mathf.Max(2.6f, this[Pm.BurstSpeed]), 0.05f, 0.5f);
            while (_unitAt < _order.Count && _units[_order[_unitAt]].T <= _burstT)
            {
                int at = _order[_unitAt++];
                var u = _units[at];
                if (u.Drop)
                {
                    int d = S.NewNode(Src.Pos + u.Dir * 0.003f, u.Dir * u.Speed + Src.Vel * 0.5f, u.Vol, Index, this[Pm.Lifetime]);
                    if (d >= 0) { S.N[d].Ignore = 0.02f; S.N[d].Webbed = u.Vol < 0.6e-6f; Fading(d); }
                    continue;
                }
                float sum = 0f;
                // out of a sheet the strings are lumpy
                for (int k = 1; k < _rows; k++)
                {
                    _lump[k] = Share(k) * (this[Pm.BurstJoin] > 0.001f ? 0.7f + 0.6f * S.Rnd() : 1f);
                    sum += _lump[k];
                }
                int root = _rootOf[u.Root];
                float rootVol = 0.12f * u.Vol;
                if (!Alive(root))
                {
                    float a = u.Root * 2.4f, r = Mathf.Min(0.004f, 0.6f * this[Pm.Thickness]);
                    root = Hold(0, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f), rootVol);
                    if (root < 0) return;
                    S.N[root].Draw = draw;
                    Fading(root);
                    _rootOf[u.Root] = root;
                    if (this[Pm.BurstCling] < 0.995f) _roots.Add(new KeyValuePair<int, float>(root, 0.05f + this[Pm.BurstCling] * 1.5f));
                }
                else S.N[root].Vol += rootVol;
                int prev = root;
                u.Blobs[0] = root;
                float joined = this[Pm.BurstJoin];
                // out of a sheet it opens like a trumpet: together at the root, apart towards the tips
                float flare = joined > 0.001f ? Mathf.Clamp01((130f - this[Pm.BurstSpread]) / 60f) : 0f;
                for (int k = 1; k < _rows; k++)
                {
                    float f = k / (_rows - 1f);
                    Vector3 dir = flare > 0f ? Vector3.Slerp(Src.Dir, u.Dir, Mathf.Lerp(1f, Mathf.Pow(f, 0.8f), flare)) : u.Dir;
                    float stir = joined > 0.001f ? 0.03f : 0.02f;
                    int i = S.NewNode(Src.Pos + dir * (0.003f * f), (dir + S.RndDir() * (stir * f)).normalized * (u.Speed * f) + Src.Vel * 0.5f, 0.88f * u.Vol * _lump[k] / sum, Index, this[Pm.Lifetime]);
                    if (i < 0) break;
                    S.N[i].Ignore = 0.02f;
                    S.N[i].Draw = draw;
                    Fading(i);
                    if (joined > 0.001f) S.N[i].Brake = 2.5f;
                    S.N[i].Webbed = k % 3 != 0;
                    S.NewLink(prev, i, 0.003f);
                    u.Blobs[k] = i;
                    prev = i;
                }
                // ties to the fingers beside it that are already out
                float stay = this[Pm.BurstJoin];
                for (int m = 0; m < u.Near.Length; m++)
                {
                    var o = _units[u.Near[m]];
                    if (o.Blobs == null || !Out2(o) || Mathf.Abs(o.T - u.T) > 0.05f) continue;
                    if (stay > 0.001f)
                    {
                        // uneven: some gaps open long before others
                        float wide = 0.35f + 0.85f * S.Rnd();
                        // the ends of the strings stick out of the sheet
                        int last = Mathf.Max(1, Mathf.RoundToInt(0.68f * (_rows - 1)));
                        for (int k = 0; k < last; k++)
                        {
                            float fk = (k + 1f) / (_rows - 1f);
                            if (!Alive(u.Blobs[k]) || !Alive(o.Blobs[k]) || !Alive(u.Blobs[k + 1]) || !Alive(o.Blobs[k + 1])) continue;
                            int tie = k + 1 < last ? S.NewLink(u.Blobs[k + 1], o.Blobs[k + 1], 0.003f) : -1;
                            if (tie >= 0) { S.L[tie].Sheet = true; S.L[tie].Hold = 99f; }
                            _filmLeft -= _filmVol;
                            S.Films.Add(new Film
                            {
                                A0 = u.Blobs[k], A1 = u.Blobs[k + 1], B0 = o.Blobs[k], B1 = o.Blobs[k + 1], Em = (sbyte)Index, From = Src.Pos,
                                Tear = stay * wide * (0.75f + 0.5f * S.Rnd()) * (0.2f + 0.8f * fk), Grow = 4f + 5f * S.Rnd(), Vol = _filmVol, Front = k == last - 1, Link = tie, Wide = Mathf.Max(0.02f, 0.5f * stay) * (0.7f + 0.6f * S.Rnd()),
                            });
                        }
                        continue;
                    }
                    // the tips stay free: they are the fingers
                    for (int k = 1; k < _rows - 1; k++)
                    {
                        if (!Alive(u.Blobs[k]) || !Alive(o.Blobs[k])) continue;
                        int l = S.NewLink(u.Blobs[k], o.Blobs[k], 0.003f);
                        if (l < 0) continue;
                        S.L[l].Sheet = true;
                        S.L[l].Hold = hold * (0.6f + 0.8f * S.Rnd()) * (1.15f - 0.5f * k / _rows);
                    }
                }
            }
            _burstT += dt;
            if (_unitAt < _order.Count || _filmLeft <= 1e-9f) return;
            // cells that were not made (fingers that left too far apart in time): their goo goes into the strings
            int n = 0;
            for (int i = 0; i < _units.Count; i++) if (_units[i].Blobs != null) for (int k = 1; k < _rows; k++) if (Alive(_units[i].Blobs[k])) n++;
            for (int i = 0; i < _units.Count && n > 0; i++) if (_units[i].Blobs != null) for (int k = 1; k < _rows; k++) if (Alive(_units[i].Blobs[k])) S.N[_units[i].Blobs[k]].Vol += _filmLeft / n;
            _filmLeft = 0f;
        }

        private bool Out2(Finger o) => o.Blobs.Length > 1 && o.Blobs[1] >= 0;

        // along a finger: thin after the root, fat at the tip
        private float Share(int k)
        {
            float f = k / (_rows - 1f);
            // out of a sheet: thick at the root, thinner and thinner, a bead at the tip
            if (this[Pm.BurstJoin] > 0.001f) return Mathf.Lerp(0.8f, 1f, f) + (k == _rows - 1 ? 1.6f : 0f);
            return 0.75f + 0.25f * f + (k == _rows - 1 ? 0.7f : 0f);
        }

        /// <summary>Lets the roots go when their time is up.</summary>
        private void Roots(float dt)
        {
            for (int i = _roots.Count - 1; i >= 0; i--)
            {
                float left = _roots[i].Value - dt;
                int n = _roots[i].Key;
                if (left > 0f && Alive(n) && S.N[n].St == Ns.Held) { _roots[i] = new KeyValuePair<int, float>(n, left); continue; }
                _roots.RemoveAt(i);
                if (!Alive(n) || S.N[n].St != Ns.Held) continue;
                Sys.FreeHeld(S.N[n].Holder);
                S.N[n].St = Ns.Free;
                S.N[n].Holder = -1;
                S.N[n].V = Vector3.zero;
                S.N[n].Shot = Vector3.zero;
                if (S.N[n].Flies) Follow(n);
                S.N[n].O = S.N[n].P;
                S.N[n].Ignore = 0.02f;
            }
        }

        /// <summary>A root just let go: it goes on in line with its strand, as if it had never been held.</summary>
        private void Follow(int n)
        {
            int m = Next(n, -1);
            if (m < 0 || !S.N[m].Flies || S.N[m].St != Ns.Free) return;
            S.N[n].Shot = S.N[m].Shot; S.N[n].Fly = S.N[m].Fly; S.N[n].V = S.N[m].V;
            int o = Next(m, n);
            if (o < 0 || S.N[o].St != Ns.Free) return;
            S.N[n].P = 2f * S.N[m].P - S.N[o].P;
        }

        private int Next(int i, int not)
        {
            for (int k = 0; k < S.LCount; k++)
            {
                if (!S.L[k].Alive || S.L[k].Web) continue;
                int o = S.L[k].A == i ? S.L[k].B : S.L[k].B == i ? S.L[k].A : -1;
                if (o >= 0 && o != not && Alive(o)) return o;
            }
            return -1;
        }

        // ------------------------------------------------------------------ pouring

        private void Pour(float dt)
        {
            float pu = this[Pm.Pulse];
            float wave = Mathf.Max(0f, Mathf.Sin(_clock * 6.2831853f * this[Pm.PulseRate]));
            float flow = (1f - pu) + pu * 2.6f * wave * wave;
            if (this[Pm.Speed] > 0.6f)
            {
                if (flow > 0.25f) Rope(dt, this[Pm.Speed], 1f); else EndRope();
                return;
            }
            EndRope();
            // slow: drops swell along the outlet, hang and go, with a thread behind them
            float vol = (3.2e-6f + 1.2e-5f * this[Pm.Speed]) * this[Pm.Rate] * flow * dt;
            float len = this[Pm.OutletLength], wid = this[Pm.OutletWidth], a = this[Pm.OutletAngle] * Mathf.Deg2Rad;
            int n = len < 0.008f ? 1 : len < 0.02f ? 2 : len < 0.06f ? 3 : 4;
            float sum = 0f;
            for (int k = 0; k < n; k++) sum += Part(k);
            for (int k = 0; k < n; k++)
            {
                float u = n == 1 ? 0f : k / (n - 1f) - 0.5f, side = (k % 2 == 0 ? 1f : -1f) * wid * 0.5f;
                Well(k, new Vector3(side * Mathf.Cos(a) - u * len * Mathf.Sin(a), side * Mathf.Sin(a) + u * len * Mathf.Cos(a), 0f), vol * Part(k) / sum, 0.8f + 0.35f * Part(k));
            }
        }

        private float Part(int k) => 0.35f + Mathf.Max(0f, Mathf.Sin(_clock * (0.7f + 0.31f * k) + k * 2.4f + Id));

        /// <summary>Feeds the drop swelling at a point of the outlet; when it is heavy enough it goes.</summary>
        private void Well(int k, Vector3 off, float vol, float size)
        {
            float r0 = this[Pm.Thickness];
            if (!Alive(_out[k]) || S.N[_out[k]].St != Ns.Held)
            {
                _out[k] = Hold(0, off, Mathf.Max(vol, 0.38f * r0 * r0 * r0));
                if (_out[k] < 0) return;
            }
            S.N[_out[k]].Vol += vol;
            float big = 1.25f * r0 * size;
            if (S.N[_out[k]].Vol < 4.18879f * big * big * big) return;
            int old = _out[k];
            Sys.FreeHeld(S.N[old].Holder);
            S.N[old].St = Ns.Free;
            S.N[old].Holder = -1;
            S.N[old].Webbed = false;
            S.N[old].Ignore = 0.04f;
            S.N[old].V = Src.Dir * 0.06f + Src.Vel * 0.5f;
            S.N[old].P += Src.Dir * (0.35f * big);
            S.N[old].O = S.N[old].P;
            float keep = 0.95f * r0 * r0 * r0;
            _out[k] = Hold(0, off, keep);
            if (_out[k] < 0) return;
            S.N[old].Vol -= keep;
            S.NewLink(old, _out[k], 0.35f * big);
        }

        /// <summary>A blob tied to the source or the other end.</summary>
        private int Hold(int which, Vector3 off, float vol)
        {
            int slot = Sys.NewHeld(this, which, off);
            if (slot < 0) return -1;
            Vector3 at = Sys.HeldPoint(slot);
            int i = float.IsNaN(at.x) ? -1 : S.NewNode(at, Vector3.zero, vol, Index, this[Pm.Lifetime]);
            if (i < 0) { Sys.FreeHeld(slot); return -1; }
            S.N[i].St = Ns.Held;
            S.N[i].Holder = slot;
            S.N[i].Webbed = true;
            S.N[i].R = Mathf.Pow(vol * 0.2387f, 0.3333f);
            return i;
        }

        // ------------------------------------------------------------------ rain (0.10.0)

        private float _rainCarry;
        public int Rained, Splashed;          // for the tests

        /// <summary>
        /// Drops start at random over the area of the source item and fall along its axis. 0.11.0: they are rain's own
        /// particles (RainSet), not blobs, with rain's own random numbers.
        /// </summary>
        private void Raining(float dt)
        {
            if (this[Pm.Emitting] <= 0.5f) { _rainCarry = 0f; return; }
            _rainCarry += this[Pm.RainRate] * Mathf.Max(0f, this[Pm.RainDensity]) * dt;
            int n = Mathf.Min(400, (int)_rainCarry);
            _rainCarry -= n;
            if (n <= 0) return;
            var R = Sys.Rain;
            Vector3 right, fwd;
            Src.Frame(out right, out fwd);
            float ax = 0.5f * this[Pm.RainX], az = 0.5f * this[Pm.RainZ];
            bool round = this[Pm.RainRound] > 0.5f;
            float r0 = this[Pm.RainSize], vary = this[Pm.RainSizeVary], speed = this[Pm.RainSpeed] * Mathf.Max(0f, this[Pm.RainPower]);
            float spread = Mathf.Tan(Mathf.Clamp(this[Pm.RainSpread], 0f, 80f) * Mathf.Deg2Rad);
            Vector3 wind = new Vector3(this[Pm.WindX], 0f, this[Pm.WindZ]);
            float life = Mathf.Min(this[Pm.Lifetime], 6f);
            for (int k = 0; k < n; k++)
            {
                float u = R.Rnd() * 2f - 1f, v = R.Rnd() * 2f - 1f;
                if (round && u * u + v * v > 1f) { k--; continue; }
                // when in the step it left: drops of one step do not start in one sheet
                float t = R.Rnd();
                Vector3 at = Vector3.Lerp(_from, _to, t) + right * (u * ax) + fwd * (v * az);
                float a = R.Rnd() * 6.2831853f, off = spread * Mathf.Sqrt(R.Rnd());
                Vector3 go = (Src.Dir + (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * off).normalized * speed + wind;
                at += go * (t * dt);
                float r = r0 * Mathf.Max(0.2f, 1f + vary * (R.Rnd() * 2f - 1f));
                if (R.Add(at, go, r, Index, life) < 0) break;
                Rained++;
            }
        }

        /// <summary>For a recording shown: rain goes on live (only rain sources do anything here).</summary>
        public void RainStep(float dt, float from, float to)
        {
            if (!IsRain || !Src.Ok) return;
            _from = Vector3.Lerp(Src.Was, Src.Pos, from);
            _to = Vector3.Lerp(Src.Was, Src.Pos, to);
            Raining(dt);
        }

        /// <summary>
        /// A rain blob stuck where it landed in the last step. 0.11.0: only drops that stayed (Stays on surfaces) are
        /// blobs, made where they hit; a splash droplet of a 0.10 recording just goes.
        /// </summary>
        public void Landed(int i)
        {
            if (S.N[i].Rain == 1 || S.N[i].Rain == 2) S.KillNode(i);
        }

        // ------------------------------------------------------------------ strings between two things

        public void MakeBetween()
        {
            if (!Src.Ok || !Second.Ok) return;
            int n = Mathf.Max(1, (int)this[Pm.Strands]);
            float wide = Mathf.Max(0.012f, 0.5f * this[Pm.OutletLength]);
            bool shoot = this[Pm.ShotSpeed] > 0.001f;
            for (int j = 0; j < n; j++)
            {
                float a = j * 2.4f, r = wide * Mathf.Sqrt((j + 0.5f) / n);
                Vector3 o1 = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * r, o2 = new Vector3(Mathf.Cos(a + 0.6f), Mathf.Sin(a + 0.6f), 0f) * r;
                float th = this[Pm.Thickness] * (0.5f + 0.5f * S.Rnd()), most = this[Pm.MaxLength] * (0.75f + 0.5f * S.Rnd()), sag = this[Pm.Sag] * (0.5f + S.Rnd());
                if (shoot) Shoot(o1, o2, th, most, sag); else StringBetween(o1, o2, th, most, sag);
            }
        }

        // strings on their way from the source to the other end
        private struct Shot { public int Root, Tip, Slot, Link; public float Delay, Speed, T, Gap, Vol, Th, Rest; public Vector3 Was; }
        private readonly List<Shot> _shots = new List<Shot>();

        /// <summary>
        /// A string whose end is shot out of the source and holds on where it reaches the other end. The end is moved
        /// along its way (GooSystem.FlyPoint), so it always gets there; the goo behind it is laid as it goes and falls.
        /// </summary>
        private void Shoot(Vector3 o1, Vector3 o2, float th, float most, float sag)
        {
            float end = 7f * th * th * th;
            int a = Hold(0, o1, end * 2f);
            if (a < 0) return;
            int b = Hold(0, o1, end * 2f);
            if (b < 0) { S.KillNode(a); return; }
            int slot = S.N[b].Holder;
            Sys.Launch(slot, o2, new Vector3(S.Rnd() - 0.5f, S.Rnd() - 0.5f, 0f) * 0.25f);
            float len = Mathf.Max(0.004f, Sys.FlyLength(slot));
            float gap = Mathf.Max(0.012f, len / 40f);
            float rest = gap * (1f + 0.5f * sag);
            int l = S.NewLink(a, b, rest);
            if (l < 0) { S.KillNode(a); S.KillNode(b); return; }
            S.AddTie(a, b, most);
            _shots.Add(NewShot(a, b, slot, l, 0f, 0.06f * S.Rnd(), th, most, sag, len));
        }

        private Shot NewShot(int a, int b, int slot, int link, float t, float delay, float th, float most, float sag, float len)
        {
            float gap = Mathf.Max(0.012f, len / 40f);
            return new Shot
            {
                Root = a, Tip = b, Slot = slot, Link = link, Delay = delay, Speed = this[Pm.ShotSpeed] * (0.85f + 0.3f * S.Rnd()),
                T = t, Gap = gap, Th = th, Rest = gap * (1f + 0.5f * sag), Was = S.N[b].P,
                // all of its goo is there by the time it holds on: it thins as it is drawn out
                Vol = 3.14159f * th * th * gap * (1f + 0.2f * most / len),
            };
        }

        /// <summary>Before the goo is put back from a saved state: its blobs are numbered anew.</summary>
        public void ForgetShots() { _shots.Clear(); }

        /// <summary>After it was put back: strings that were on their way fly on.</summary>
        public void ResumeShots()
        {
            for (int k = 0; k < S.TieCount; k++)
            {
                int a, b; float most;
                S.GetTie(k, out a, out b, out most);
                HeldPt h;
                if (!Alive(a) || !Alive(b) || S.N[b].St != Ns.Held || !Sys.HeldInfo(S.N[b].Holder, out h) || h.Fly < 0f) continue;
                // set to 0 since: they are there at once
                if (this[Pm.ShotSpeed] <= 0.001f) { Sys.SetFly(S.N[b].Holder, 1f); continue; }
                _shots.Add(NewShot(a, b, S.N[b].Holder, -1, h.Fly, 0f, this[Pm.Thickness] * 0.75f, most, this[Pm.Sag], Mathf.Max(0.004f, Sys.FlyLength(S.N[b].Holder))));
            }
        }

        private void Shots(float dt)
        {
            for (int k = _shots.Count - 1; k >= 0; k--)
            {
                var s = _shots[k];
                if (!Alive(s.Root) || !Alive(s.Tip) || S.N[s.Tip].St != Ns.Held || S.N[s.Tip].Holder != s.Slot) { _shots.RemoveAt(k); continue; }
                // it snapped on the way: the end flies on by itself
                if (!S.HasTie(s.Root, s.Tip)) { LetGo(s.Tip); _shots.RemoveAt(k); continue; }
                if (s.Delay > 0f) { s.Delay -= dt; s.Was = S.N[s.Tip].P; _shots[k] = s; continue; }
                float way = Sys.FlyLength(s.Slot);
                s.T = way > 1e-4f ? Mathf.Min(1f, s.T + s.Speed * dt / way) : 1f;
                Sys.SetFly(s.Slot, s.T);
                Vector3 p = Sys.HeldPoint(s.Slot);
                if (float.IsNaN(p.x)) { _shots.RemoveAt(k); continue; }
                Vector3 v = (p - s.Was) / Mathf.Max(1e-4f, dt);
                S.N[s.Tip].P = p; S.N[s.Tip].O = p; S.N[s.Tip].V = v;
                s.Was = p;
                Lay(ref s, v);
                if (s.T >= 1f) { _shots.RemoveAt(k); continue; }
                _shots[k] = s;
            }
        }

        /// <summary>Goo behind the flying end: the link to it is divided wherever it is longer than the gap.</summary>
        private void Lay(ref Shot s, Vector3 v)
        {
            if (s.Link < 0 || s.Link >= S.LCount || !S.L[s.Link].Alive || (S.L[s.Link].A != s.Tip && S.L[s.Link].B != s.Tip))
            {
                // a blob next to it was taken out or divided by the solver: whichever link it has now
                s.Link = -1;
                for (int i = 0; i < S.LCount; i++) if (S.L[i].Alive && (S.L[i].A == s.Tip || S.L[i].B == s.Tip)) { s.Link = i; break; }
                if (s.Link < 0) return;
            }
            int last = S.L[s.Link].A == s.Tip ? S.L[s.Link].B : S.L[s.Link].A;
            Vector3 tip = S.N[s.Tip].P;
            for (int guard = 0; guard < 8; guard++)
            {
                Vector3 d = tip - S.N[last].P;
                float dist = d.magnitude;
                if (dist < 1.5f * s.Gap) break;
                float f = s.Gap / dist;
                int i = S.NewNode(S.N[last].P + d * f, Vector3.Lerp(S.N[last].V, 0.5f * v, f), s.Vol, Index, this[Pm.Lifetime]);
                if (i < 0) return;
                S.N[i].Webbed = true;
                S.N[i].R = s.Th;
                S.N[i].Ignore = 0.25f;
                S.KillLink(s.Link);
                S.NewLink(last, i, s.Rest);
                s.Link = S.NewLink(i, s.Tip, s.Rest);
                if (s.Link < 0) return;
                last = i;
            }
        }

        /// <summary>A held end comes loose and keeps the speed it had.</summary>
        private void LetGo(int i)
        {
            Sys.FreeHeld(S.N[i].Holder);
            S.N[i].St = Ns.Free;
            S.N[i].Holder = -1;
            S.N[i].O = S.N[i].P;
            S.N[i].Ignore = 0.1f;
        }

        private void StringBetween(Vector3 o1, Vector3 o2, float th, float most, float sag)
        {
            float end = 7f * th * th * th;
            int a = Hold(0, o1, end * 2f), b = Hold(1, o2, end * 2f);
            if (a < 0 || b < 0) return;
            Vector3 pa = S.N[a].P, pb = S.N[b].P;
            float len = Mathf.Max(0.004f, Vector3.Distance(pa, pb));
            int bits = Mathf.Clamp(Mathf.CeilToInt(len / 0.012f), 3, 40);
            int prev = a;
            // all of its goo is there from the start: it thins as it is drawn out
            float vol = 3.14159f * th * th * (len + 0.2f * most) / bits;
            for (int k = 1; k <= bits; k++)
            {
                float u = (float)k / bits;
                int i = b;
                if (k < bits)
                {
                    i = S.NewNode(Vector3.Lerp(pa, pb, u) + Vector3.down * (sag * len * 4f * u * (1f - u)), Vector3.zero, vol, Index, this[Pm.Lifetime]);
                    if (i < 0) return;
                    S.N[i].Webbed = true;
                    S.N[i].R = th;
                    S.N[i].Ignore = 0.25f;
                }
                S.NewLink(prev, i, len / bits * (1f + 0.5f * sag));
                prev = i;
            }
            S.AddTie(a, b, most);
        }
    }
}
