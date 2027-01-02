// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    internal enum Ns : byte { Dead, Free, Stuck, Held }

    /// <summary>One blob of a string.</summary>
    internal struct Node
    {
        public Vector3 P, O, V;
        public float Vol, Age, Life, Seed, R;      // R: drawn radius, worked out once a step
        public Ns St;
        public sbyte Em;                            // which emitter
        public bool Paint;                          // painted by hand
        public bool Webbed;                         // has put out its side arms
        public int Mate, MateOrder;                 // pool piece its neighbour melted into
        public float Draw;                          // seconds left in which its string is still being thrown out: nothing holds it back
        public float Ignore;                        // seconds during which surfaces are ignored
        public sbyte Side;                          // 0.22.0, of things that are outside only: 0 = not known, 1 = it is outside, 2 = on its way out
        public short Of;                            // outside of which mesh, when Side is 1
        public int Surf;                            // index of the item mesh it lies on, -1 = none or a plane
        public Anchor At;
        public Vector3 N;
        public float Lift;                          // height over the skin
        public bool Sinks;                          // onto the heap under it, which is lower (0.20.2)
        public float StuckT, Hang;
        public float Half;                          // half the lengths of its links
        public int Deg;
        public float Pull;                          // how far its links drag it this step
        public float Bub, BubMax, BubT;             // bubble in it: size now, full size, age
        public int Holder;                          // Held: which held point
        public float Brake;                         // while it is thrown out: how fast it slows down, per second (goo pulls back)
        public Vector3 Off;                         // where it is drawn, off from where it is: what a sudden move leaves, fading
        public Vector3 Nd;                          // its normal as drawn: follows N
        public float Lay;                           // 0 = in the air, 1 = lies on something; eased, so nothing pops
        public float Rd;                            // radius as drawn: follows R
        public float Level;                         // seconds it has lain on something level
        public float Back;                          // seconds in which a torn end draws in
        public Vector3 Hit;                         // how fast it came down
        public float Fade;                          // 1 = there, going to 0 while it vanishes
        public float Out;                           // a Clear with a fade caught it: how fast it vanishes, per second
        public bool OwnCol;                         // its emitter is gone (Em = -1): it keeps this colour
        public Vector4 Col;
        public bool Streak;                         // the thin film a running drop left behind: lies still, never linked
        public float Width;                         // Streak: its radius
        public float Trail;                         // how far it ran since it last left a streak
        public int Pair;                            // a blob of a two-point string: its strand's key (GooPair.Key), 0 = none
        public bool Pin;                            // one of a two-point string's two ends: stays where it is put
        public float FadeAt;                        // FADE BURST: the age at which it starts to vanish (0 = never)
        public bool Through;                        // FADE BURST: lands on nothing
        public byte Rain;                           // 0.10.0: 1 a rain drop, 2 a droplet of its splash, 3 a drop that stayed
        // 0.13.0, juice: it keeps the shape it was given. Never drawn out, beaded, snapped, divided, run down or pooled;
        // its radius is Width. In the air it only slows down by Brake and falls by Sag
        public bool Keep;
        public float Sag;                           // Keep, in the air: m/s2 it falls with

        // 0.17.0, a FADE BURST that flies on: its speed is Shot (shooting out, which Brake stops) + Fly (which goes on)
        public bool Flies;
        public Vector3 Shot, Fly;
        public float FadeFor;                       // seconds it takes to vanish, 0 = its source's Fade time
        public bool Thin;                           // between two dashes: gets thinner as it vanishes

        // 0.18.0: its radius as a ball, for the volume BallOf (a cube root is dear, and most blobs keep their volume)
        public float BallOf, Ball;

        // 0.19.0
        public int Uid;                             // its own number, never used again
        public int Stroke;                          // the brush stroke that painted it, 0 = none
        public bool Posed;                          // in a two-point string without physics: PairSet puts it where it is
        public bool Shaped;                         // Posed, and the string has come into its shape

        /// <summary>It vanishes by turning see-through, not by getting thinner.</summary>
        public bool Dissolves => Keep || FadeAt > 0f;
    }

    internal struct Link
    {
        public int A, B;
        public float Rest;
        public bool Alive, Web;
        public bool Sheet;                          // ties two fingers of a burst
        public bool Jet;                            // of a stream on its way through the air (0.20.2)
        public float Hold;                          // seconds it cannot snap yet
        public float Over;                          // lying: seconds it has been too long or too thin
        public float Long;                          // lying: seconds it has been long enough to be divided (1.0.5)
    }

    /// <summary>
    /// Strings of goo.
    ///
    /// Blobs joined by links that lengthen like honey, thin out as they do, and snap. Goo runs along the links
    /// into the lowest or front end, which is what makes a fat white head on a thin milky tail. Blobs stick
    /// where they touch; a light one stays, a heavy one creeps down and leaves a trail, and under an overhang
    /// it lets go and hangs from that trail.
    /// </summary>
    internal class StrandSolver
    {
        /// <summary>Most blobs of all sources together (5,000 before 0.5.0).</summary>
        public const int HardMax = 15000;
        public static volatile int Phase;           // where a step is, for the tests
        public readonly FilmSet Films;

        public StrandSolver() { Films = new FilmSet(this); }

        /// <summary>The limit of goo without a source of its own (and of every source when CapOf is not set).</summary>
        public int MaxNodes = 1200;
        /// <summary>Emitter index -> its own most blobs.</summary>
        public System.Func<int, int> CapOf;
        // blobs alive of each emitter (painted ones and streaks not counted): counted again each step, kept up between
        private int[] _aliveOf = new int[16];
        // streaks of each emitter (painted ones not counted)
        private int[] _streakOf = new int[16];
        /// <summary>A source may have this many streaks for each blob it may have.</summary>
        public const int StreaksPerBlob = 4;
        /// <summary>How far a streak lies over the skin.</summary>
        public const float StreakLift = 0.0003f;

        private int Cap(int em) => em >= 0 && CapOf != null ? CapOf(em) : MaxNodes;

        /// <summary>Blobs of this emitter now; of all goo for -1.</summary>
        public int AliveOf(int em) => em >= 0 && em < _aliveOf.Length ? _aliveOf[em] : em >= 0 ? 0 : Alive;

        /// <summary>How many more this emitter may have before its limit (negative: over it).</summary>
        private int Room(int em) => em >= 0 ? Cap(em) - AliveOf(em) : MaxNodes - Alive;

        /// <summary>Counts each emitter's blobs again (after emitters were removed, or goo put back).</summary>
        public void Recount()
        {
            System.Array.Clear(_aliveOf, 0, _aliveOf.Length);
            System.Array.Clear(_streakOf, 0, _streakOf.Length);
            for (int i = 0; i < NCount; i++)
            {
                int em = N[i].Em;
                // painted goo and a FADE BURST's (gone in a moment) are not counted against the source's limit
                if (N[i].St == Ns.Dead || N[i].Paint || N[i].FadeAt > 0f || em < 0) continue;
                if (N[i].Streak)
                {
                    if (em >= _streakOf.Length) System.Array.Resize(ref _streakOf, Mathf.Max(em + 1, _streakOf.Length * 2));
                    _streakOf[em]++;
                    continue;
                }
                if (em >= _aliveOf.Length) System.Array.Resize(ref _aliveOf, Mathf.Max(em + 1, _aliveOf.Length * 2));
                _aliveOf[em]++;
            }
        }
        public Node[] N = new Node[512];
        public Link[] L = new Link[512];
        public int NCount, LCount;                  // highest used + 1
        public int Alive, LinksAlive;
        private readonly Stack<int> _freeN = new Stack<int>(), _freeL = new Stack<int>();
        // freed places wait: those of blobs until no link points at them, those of links until no list runs over them
        private readonly List<int> _goneN = new List<int>(), _goneL = new List<int>();
        public readonly SkinSet Skin = new SkinSet();
        public System.Func<int, float[]> ParamsOf;  // emitter index -> its numbers
        public System.Func<int, Vector3> HeldPoint; // held point index -> where it is; NaN when gone
        public PoolSolver Pool;                     // heaps falling goo can land on
        public System.Action<int> OnLand;           // a blob just stuck on something level: the pool may take it
        public uint Rand = 1;
        public bool Lod;                            // on screen only: settled goo is looked at less often

        public float Rnd()
        {
            unchecked
            {
                Rand ^= Rand << 13; Rand ^= Rand >> 17; Rand ^= Rand << 5;
                if (Rand == 0) Rand = 0x9E3779B9;
                return (Rand & 0xFFFFFF) / 16777216f;
            }
        }

        public Vector3 RndDir()
        {
            float z = Rnd() * 2f - 1f, a = Rnd() * 6.2831853f, r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), z);
        }

        public int NewNode(Vector3 p, Vector3 v, float vol, int em, float life)
        {
            if (Alive >= HardMax) return -1;
            // each source has its own limit: at it, its own least missed or oldest blob makes room
            if (!Unlimited && !_reserve && Room(em) <= 0 && !Join(0.06f, em) && !DropOldest(em)) return -1;
            int i = Place();
            N[i] = new Node { P = p, O = p, V = v, Vol = vol, Em = (sbyte)em, Life = life, St = Ns.Free, Seed = Rnd(), Surf = -1, Holder = -1, Fade = 1f, Mate = -1, Uid = ++_uid, Stroke = StrokeNow };
            if (StrokeNow != 0) StrokeMade++;
            Alive++;
            if (em >= 0)
            {
                if (em >= _aliveOf.Length) System.Array.Resize(ref _aliveOf, Mathf.Max(em + 1, _aliveOf.Length * 2));
                _aliveOf[em]++;
            }
            return i;
        }

        /// <summary>0.19.0: the brush stroke new blobs belong to, 0 = none, and how many any stroke made so far.</summary>
        public int StrokeNow, StrokeMade;
        private int _uid;

        /// <summary>A free place for a blob. May make N longer: no ref into N lives across it.</summary>
        private int Place()
        {
            int i;
            if (_freeN.Count > 0) i = _freeN.Pop();
            else
            {
                if (NCount >= N.Length) System.Array.Resize(ref N, N.Length * 2);
                i = NCount++;
            }
            // no links yet, whoever had this place before
            if (i >= AdjHead.Length)
            {
                int had = AdjHead.Length;
                System.Array.Resize(ref AdjHead, N.Length);
                for (int k = had; k < AdjHead.Length; k++) AdjHead[k] = -1;
            }
            AdjHead[i] = -1;
            return i;
        }

        /// <summary>
        /// A streak: the thin film a running drop leaves behind, lying at `foot` on what `at` holds. It never moves on its
        /// own and is never linked; it does not count against its source's limit of blobs, but a source has at most
        /// StreaksPerBlob of them for each blob it may have, and near the hard limit none are made (live goo comes first).
        /// May make N longer.
        /// </summary>
        public int NewStreak(Vector3 foot, Vector3 nrm, int surf, Anchor at, float width, float vol, int em, float life, bool paint)
        {
            if (Alive >= HardMax - 500) return -1;
            if (!paint && em >= 0 && em < _streakOf.Length && _streakOf[em] >= StreaksPerBlob * Cap(em)) return -1;
            int i = Place();
            Vector3 p = foot + nrm * StreakLift;
            N[i] = new Node { P = p, O = p, Vol = vol, Em = (sbyte)em, Life = life, St = Ns.Stuck, Seed = Rnd(), Surf = surf, At = at, N = nrm, Nd = nrm, Lift = StreakLift,
                              Holder = -1, Fade = 1f, Mate = -1, Streak = true, Width = width, R = width, Rd = width, Lay = 1f, Webbed = true, Paint = paint, StuckT = 1f, Uid = ++_uid, Stroke = StrokeNow };
            if (StrokeNow != 0) StrokeMade++;
            Alive++;
            if (!paint && em >= 0)
            {
                if (em >= _streakOf.Length) System.Array.Resize(ref _streakOf, Mathf.Max(em + 1, _streakOf.Length * 2));
                _streakOf[em]++;
            }
            return i;
        }

        /// <summary>Streaks of this emitter now (painted ones not counted).</summary>
        public int StreaksOf(int em) => em >= 0 && em < _streakOf.Length ? _streakOf[em] : 0;

        /// <summary>Set while saved goo is put back: all of it is wanted.</summary>
        public bool Unlimited;

        // blobs that may go, least missed first; worked out once per step, when one is needed
        private float[] _spareKey = new float[256];
        private float[] _wide = new float[512];        // of blob i: how long the link would be
        private int[] _spare = new int[256], _usedAt = new int[512];
        private int _spareN, _spareOf = -1, _stepNo, _loneOf = -1;

        /// <summary>The two blobs beside i in its string; false when it is not inside one.</summary>
        private bool Beside(int i, out int a, out int b, out int la, out int lb)
        {
            a = b = la = lb = -1;
            int n = 0;
            for (int e = AdjHead[i]; e >= 0; e = AdjNext[e])
            {
                int l = e >> 1;
                if (!L[l].Alive || (L[l].A != i && L[l].B != i)) continue;
                if (L[l].Sheet || n > 1) return false;
                int o = L[l].A == i ? L[l].B : L[l].A;
                if (n == 0) { a = o; la = l; } else { b = o; lb = l; }
                n++;
            }
            return n == 2 && a != b && N[a].St != Ns.Dead && N[b].St != Ns.Dead && N[a].Em == N[i].Em && N[b].Em == N[i].Em && N[a].Out == N[i].Out
                // between lying and hanging it would cut a corner
                && (N[i].St == N[a].St || N[i].St == N[b].St);
        }

        private bool MayGo(int i) => (N[i].St == Ns.Stuck || N[i].St == Ns.Free) && !N[i].Paint && !N[i].Streak && !N[i].Keep && N[i].Age >= 0.5f && N[i].Draw <= 0f && i < AdjHead.Length;

        private void Spares()
        {
            _spareOf = _stepNo;
            _spareN = 0;
            if (_usedAt.Length < N.Length) _usedAt = new int[N.Length];
            if (_wide.Length < N.Length) _wide = new float[N.Length];
            for (int i = 0; i < NCount; i++)
            {
                int a, b, la, lb;
                if (N[i].Deg != 2 || !MayGo(i) || !Beside(i, out a, out b, out la, out lb)) continue;
                Vector3 ab = N[b].P - N[a].P;
                float len = ab.magnitude;
                if (len > 0.06f || len < 1e-6f) continue;
                if (_spareN >= _spare.Length)
                {
                    System.Array.Resize(ref _spare, _spareN * 2); System.Array.Resize(ref _spareKey, _spareN * 2);
                }
                float off = Vector3.Cross(N[i].P - N[a].P, ab).magnitude / len;
                _spare[_spareN] = i;
                _wide[i] = len;
                // out of the threads in the air first: they are straight, and soon gone
                _spareKey[_spareN++] = len + 4f * off - (N[i].St == Ns.Free ? 0.02f : 0f) - 0.0001f * Mathf.Min(60f, N[i].Age);
            }
            SortKeys.Sort(_spareKey, _spare, _spareN);
        }

        /// <summary>
        /// Makes room without breaking a string: the blob that is missed least goes, its goo into the two beside it,
        /// and those are joined. A single one near others goes into the nearest. `most`: how long the new link may be.
        /// Its place is free again after DropDeadLinks; the room counts at once.
        /// </summary>
        private bool Join(float most, int em = -1)
        {
            if (_spareOf != _stepNo) Spares();
            for (int k = 0; k < _spareN; k++)
            {
                int i = _spare[k], a, b, la, lb;
                if (i < 0 || _wide[i] > most || (em >= 0 && N[i].Em != em)) continue;
                // not next to one that went in this step: the lists of links do not know that yet
                if (N[i].St == Ns.Dead || _usedAt[i] == _stepNo || !MayGo(i) || !Beside(i, out a, out b, out la, out lb)) { _spare[k] = -1; continue; }
                if ((N[b].P - N[a].P).sqrMagnitude > most * most) continue;
                _spare[k] = -1;
                float rest = L[la].Rest + L[lb].Rest;
                bool web = L[la].Web && L[lb].Web;
                N[a].Vol += 0.5f * N[i].Vol;
                N[b].Vol += 0.5f * N[i].Vol;
                KillLink(la);
                KillLink(lb);
                KillNode(i);
                _usedAt[a] = _usedAt[b] = _stepNo;
                if (!Joined(a, b)) NewLink(a, b, rest, web);
                return true;
            }
            return Lone(em);
        }

        /// <summary>No string can be thinned out: a single lying blob goes into the nearest one. Looked for once per step.</summary>
        private bool Lone(int em)
        {
            if (_loneOf == _stepNo && _loneEm == em) return false;
            _loneOf = _stepNo; _loneEm = em;
            int lone = -1, near = -1;
            float bd = 0.03f * 0.03f;
            for (int i = 0; i < NCount && lone < 0; i++)
            {
                if (N[i].St != Ns.Stuck || N[i].Deg != 0 || N[i].Paint || N[i].Streak || N[i].Keep || N[i].StuckT < 1f || (em >= 0 && N[i].Em != em)) continue;
                for (int j = 0; j < NCount; j++)
                {
                    if (j == i || N[j].St != Ns.Stuck || N[j].Em != N[i].Em || N[j].Paint || N[j].Streak || N[j].Keep || N[j].Out != N[i].Out) continue;
                    float d = (N[j].P - N[i].P).sqrMagnitude;
                    if (d < bd) { bd = d; near = j; lone = i; }
                }
            }
            if (lone < 0) return false;
            N[near].Vol += N[lone].Vol;
            KillNode(lone);
            return true;
        }

        /// <summary>Makes room: the oldest blob lying on something, else the oldest there is. Never painted or held ones.</summary>
        private int _loneEm = -2;

        private bool DropOldest(int em = -1)
        {
            int best = -1;
            float age = 0.5f;
            for (int pass = 0; pass < 2 && best < 0; pass++)
                for (int i = 0; i < NCount; i++)
                {
                    if (N[i].St == Ns.Dead || N[i].St == Ns.Held || N[i].Paint || N[i].Streak || N[i].Keep || (pass == 0 && N[i].St != Ns.Stuck) || N[i].Age <= age || (em >= 0 && N[i].Em != em)) continue;
                    age = N[i].Age;
                    best = i;
                }
            if (best < 0) return false;
            if (OnLand != null && N[best].St == Ns.Stuck && N[best].Rain == 0 && N[best].N.y > 0.72f && ParamsOf(N[best].Em)[(int)Pm.PoolOn] > 0.5f) OnLand(best);
            if (N[best].St != Ns.Dead) KillNode(best);
            // its links go now: its place may be used again at once
            DropDeadLinks();
            return true;
        }

        public int NewLink(int a, int b, float rest, bool web = false)
        {
            if (a < 0 || b < 0 || a == b) return -1;
            int i;
            if (_freeL.Count > 0) i = _freeL.Pop();
            else
            {
                if (LCount >= L.Length) System.Array.Resize(ref L, L.Length * 2);
                i = LCount++;
            }
            L[i] = new Link { A = a, B = b, Rest = rest, Alive = true, Web = web };
            LinksAlive++;
            return i;
        }

        public void KillNode(int i)
        {
            if (N[i].St == Ns.Dead) return;
            N[i].St = Ns.Dead;
            Alive--;
            int em = N[i].Em;
            if (N[i].Streak) { if (em >= 0 && em < _streakOf.Length && !N[i].Paint && _streakOf[em] > 0) _streakOf[em]--; }
            else if (em >= 0 && em < _aliveOf.Length && !N[i].Paint && N[i].FadeAt <= 0f && _aliveOf[em] > 0) _aliveOf[em]--;
            _goneN.Add(i);
            _anyDead = true;
        }

        private bool _anyDead;
        private int _divide;
        private int _uidBefore;                     // the number of the newest blob before this step
        private bool _reserve;                      // a thread is being divided: that may go a little over the limit

        public void KillLink(int i)
        {
            if (!L[i].Alive) return;
            L[i].Alive = false;
            LinksAlive--;
            _goneL.Add(i);
        }

        public void DropDead() => DropDeadLinks();

        /// <summary>Links whose ends are gone. Before any node is reused.</summary>
        private void DropDeadLinks()
        {
            if (!_anyDead) return;
            _anyDead = false;
            for (int i = 0; i < LCount; i++)
                if (L[i].Alive && (N[L[i].A].St == Ns.Dead || N[L[i].B].St == Ns.Dead)) KillLink(i);
            for (int i = 0; i < _goneN.Count; i++) _freeN.Push(_goneN[i]);
            _goneN.Clear();
        }

        public void Clear(bool keepPaint)
        {
            for (int i = 0; i < NCount; i++)
                if (N[i].St != Ns.Dead && !(keepPaint && N[i].Paint)) KillNode(i);
            DropDeadLinks();
            if (Alive == 0)
            {
                _ties.Clear();
                Films.Clear();
                NCount = LCount = LinksAlive = 0;
                _freeN.Clear(); _freeL.Clear(); _goneN.Clear(); _goneL.Clear();
            }
        }

        public void ClearEmitter(int em, bool keepPaint = true)
        {
            for (int i = 0; i < NCount; i++)
                if (N[i].St != Ns.Dead && N[i].Em == em && !(keepPaint && N[i].Paint)) KillNode(i);
            DropDeadLinks();
        }

        /// <summary>What is there now starts to vanish; what comes later does not. em -1 = of every emitter, -2 = goo without one.</summary>
        public void StartFade(int em, float perSecond, bool keepPaint)
        {
            for (int i = 0; i < NCount; i++)
                if (N[i].St != Ns.Dead && !(keepPaint && N[i].Paint) && (em == -1 || N[i].Em == (em == -2 ? -1 : em))) N[i].Out = Mathf.Max(N[i].Out, perSecond);
        }

        /// <summary>A blob made out of another: painted, coloured, aged and vanishing as that one is.</summary>
        public void Like(int m, int i)
        {
            N[m].FadeAt = N[i].FadeAt;
            N[m].Through = N[i].Through;
            N[m].Keep = N[i].Keep; N[m].Sag = N[i].Sag; N[m].Width = N[i].Width;
            N[m].Flies = N[i].Flies; N[m].Shot = N[i].Shot; N[m].Fly = N[i].Fly; N[m].FadeFor = N[i].FadeFor; N[m].Thin = N[i].Thin;
            N[m].Rain = N[i].Rain;
            N[m].Paint = N[i].Paint;
            N[m].Stroke = N[i].Stroke;
            N[m].Pair = N[i].Pair;
            N[m].Age = N[i].Age;
            N[m].Fade = N[i].Fade;
            N[m].Out = N[i].Out;
            N[m].OwnCol = N[i].OwnCol;
            N[m].Col = N[i].Col;
        }

        // ------------------------------------------------------------------ the frame

        private const int Sub = 2;
        public const float Step = 1f / 60f;

        /// <summary>Where goo is, and what lies on which item. Once per frame, before the surfaces are placed.</summary>
        public void Extent(float ahead, ref Vector3 min, ref Vector3 max, ref bool any)
        {
            for (int m = 0; m < Skin.Meshes.Count; m++) Skin.Meshes[m].Users = 0;
            for (int i = 0; i < NCount; i++)
            {
                if (N[i].St == Ns.Dead) continue;
                if (N[i].St == Ns.Stuck && N[i].Surf >= 0 && N[i].Surf < Skin.Meshes.Count) Skin.Meshes[N[i].Surf].Users++;
                any = true;
                float r = 0.03f + N[i].V.magnitude * ahead;
                Vector3 e = new Vector3(r, r, r);
                min = Vector3.Min(min, N[i].P - e);
                max = Vector3.Max(max, N[i].P + e);
            }
        }

        /// <summary>After the surfaces are placed: stuck goo moves with them, also while the simulation holds still.</summary>
        public void FollowSkin(bool shown = false)
        {
            // each blob from its own anchor: on worker threads
            ParallelFor.Run(NCount, _follow ?? (_follow = Follow), 128);
            bool lost = false;
            for (int i = 0; i < NCount; i++)
            {
                if (N[i].St != Ns.Stuck) continue;
                ref Node n = ref N[i];
                if (n.Surf < 0) continue;
                if (n.Surf >= Skin.Meshes.Count || !Skin.Meshes[n.Surf].Holds)
                {
                    // a two-point string's end never falls: it waits where it is until its mesh holds again (the pair
                    // puts it back where it belongs if it is gone)
                    if (n.Pin) { if (shown || n.Surf >= Skin.Meshes.Count) { KillNode(i); lost = true; } continue; }
                    // in a recording there is no place to fall from
                    // (nor does drawn juice fall: it has no weight)
                    if (shown || n.Streak || (n.Keep && n.FadeAt <= 0f)) { KillNode(i); lost = true; } else Release(i);
                }
            }
            if (lost) DropDeadLinks();
        }

        private System.Action<int, int> _follow;

        private void Follow(int from, int to)
        {
            var meshes = Skin.Meshes;
            for (int i = from; i < to; i++)
            {
                if (N[i].St != Ns.Stuck) continue;
                ref Node n = ref N[i];
                if (n.Surf < 0 || n.Surf >= meshes.Count || !meshes[n.Surf].Holds) continue;
                Vector3 p, nn;
                if (!meshes[n.Surf].Where(ref n.At, out p, out nn)) continue;
                n.N = nn;
                n.P = p + Rise(ref n);
                n.O = n.P;
            }
        }

        /// <summary>Ends held by a source move with it, also while the simulation holds still.</summary>
        public void FollowHeld()
        {
            if (HeldPoint == null) return;
            for (int i = 0; i < NCount; i++)
            {
                if (N[i].St != Ns.Held) continue;
                Vector3 at = HeldPoint(N[i].Holder);
                if (float.IsNaN(at.x)) continue;
                N[i].P = at;
                N[i].O = at;
            }
        }

        /// <summary>
        /// The mesh `surf` stands for was swapped for another (BubbleBody set a body up or let it go): each blob that
        /// lay on it is tied to the new one at the same place of the body (0.16.0; where that cannot be told, where it is). Those with nothing near fall. Returns how many fell.
        /// </summary>
        public int Reanchor(int surf, float reach)
        {
            int fell = 0;
            for (int i = 0; i < NCount; i++)
            {
                if (N[i].St != Ns.Stuck || N[i].Surf != surf) continue;
                GooHit hit;
                if (Skin.Carry(surf, ref N[i].At)) continue;
                if (Skin.ClosestOn(surf, N[i].P - Rise(ref N[i]), reach, N[i].N, out hit)) { N[i].At = hit.At; N[i].N = hit.Normal; }
                else if (N[i].Streak || N[i].Pin || (N[i].Keep && N[i].FadeAt <= 0f)) KillNode(i);
                else { Release(i); fell++; }
            }
            return fell;
        }

        /// <summary>A stuck blob lets go (a two-point string that passes through surfaces).</summary>
        public void Loosen(int i) => Release(i);

        private void Release(int i)
        {
            N[i].St = Ns.Free;
            N[i].Surf = -1;
            N[i].V = Vector3.zero;
            N[i].O = N[i].P;
            N[i].Hang = 0f;
        }

        public bool Slides(int i)
        {
            var p = ParamsOf(N[i].Em);
            return p != null && Heft(i, p) > (0.9f + 0.9f * p[(int)Pm.Grip]) * (1f - 0.5f * p[(int)Pm.Runny]);
        }

        /// <summary>How fat it is next to a fresh rope; 1 = as it left the source.</summary>
        private float Heft(int i, float[] p) => N[i].R / Mathf.Max(0.0005f, p[(int)Pm.Thickness]);

        /// <summary>0.22.0: in the first step of a frame, how many it has; 0 in the others.</summary>
        public int StepsHere;

        public void StepOnce()
        {
            const float dt = Step;
            _stepNo++;
            _divide = 48;
            _uidBefore = _uid;
            long t = Prof.Now;
            Phase = 1; DropDeadLinks(); Recount(); t = Prof.Lap(1, t);
            Phase = 2; Lengths(); if (Pose != null) Pose(dt); t = Prof.Lap(2, t);
            Phase = 3; Loads(); t = Prof.Lap(3, t);
            Phase = 4; Flow(dt); t = Prof.Lap(4, t);
            Phase = 5; for (int s = 0; s < Sub; s++) { Skin.Fresh = s == 0 ? StepsHere * Sub : 0; SubStep(dt / Sub); } t = Prof.Lap(5, t);
            Phase = 6; Films.Step(dt); t = Prof.Lap(6, t);
            Phase = 7; Links(dt); if (PairsOn) Recoil(dt); t = Prof.Lap(7, t);
            Phase = 8; Ties(); t = Prof.Lap(8, t);
            Phase = 9; Skins(dt); t = Prof.Lap(9, t);
            Phase = 10; MergeStuck();
            MergeStuck(); t = Prof.Lap(10, t);
            Phase = 11; Ages(dt); t = Prof.Lap(11, t);
            Phase = 12; DropDeadLinks(); Prof.Lap(12, t);
            Phase = 13;
        }

        /// <summary>Half lengths and drawn radii.</summary>
        public void Lengths()
        {
            for (int i = 0; i < NCount; i++) { ref Node n = ref N[i]; n.Half = 0f; n.Deg = 0; n.Pull = 0f; }
            for (int i = 0; i < LCount; i++)
            {
                if (!L[i].Alive) continue;
                ref Node a = ref N[L[i].A];
                ref Node b = ref N[L[i].B];
                float h = 0.5f * (a.P - b.P).magnitude;
                a.Half += h; a.Deg++;
                b.Half += h; b.Deg++;
            }
            Adjacency();
            for (int i = 0; i < NCount; i++)
            {
                ref Node n = ref N[i];
                if (n.St == Ns.Dead) continue;
                if (n.Streak) { n.R = n.Width * n.Fade; continue; }
                if (n.Keep) { n.R = n.Thin ? n.Width * (0.15f + 0.85f * Mathf.Clamp01(n.Fade)) : n.Width; continue; }
                float v = Mathf.Max(1e-12f, n.Vol);
                if (v != n.BallOf) { n.BallOf = v; n.Ball = Mathf.Pow(v * 0.2387324f, 0.3333333f); }
                float len = Mathf.Max(1.3333f * n.Ball, n.Half);
                n.R = Mathf.Sqrt(v / (3.1415927f * len)) * (n.FadeAt > 0f ? 1f : n.Fade);
            }
        }

        // which links each blob has: AdjHead[blob] -> entry e, link e>>1, the blob at the other end OtherEnd(e)
        public int[] AdjHead = Empty(512), AdjNext = Empty(1024);
        private float[] _load = new float[512], _key = new float[512];
        private int[] _byHeight = new int[512];
        private float[] _tension = new float[512];

        public int OtherEnd(int e) => (e & 1) == 0 ? L[e >> 1].B : L[e >> 1].A;

        private static int[] Empty(int n)
        {
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = -1;
            return a;
        }

        private void Adjacency()
        {
            // full of -1, not of 0: 0 would be the first link, and one that is dead there would lead to itself for ever
            if (AdjHead.Length < N.Length) AdjHead = Empty(N.Length);
            if (AdjNext.Length < L.Length * 2) AdjNext = Empty(L.Length * 2);
            for (int i = 0; i < _goneL.Count; i++) _freeL.Push(_goneL[i]);
            _goneL.Clear();
            for (int i = 0; i < NCount; i++) AdjHead[i] = -1;
            for (int i = 0; i < LCount; i++)
            {
                if (!L[i].Alive) continue;
                int a = L[i].A, b = L[i].B;
                AdjNext[2 * i] = AdjHead[a]; AdjHead[a] = 2 * i;
                AdjNext[2 * i + 1] = AdjHead[b]; AdjHead[b] = 2 * i + 1;
            }
        }

        /// <summary>What hangs on each link: blobs from the lowest up hand their weight to the links above them.</summary>
        private void Loads()
        {
            if (_load.Length < N.Length)
            {
                _load = new float[N.Length]; _key = new float[N.Length]; _byHeight = new int[N.Length];
            }
            if (_tension.Length < L.Length) _tension = new float[L.Length];
            int n = 0;
            for (int i = 0; i < NCount; i++)
            {
                _load[i] = 0f;
                // 0.18.0: one that hangs on nothing pulls on nothing: it is not sorted along
                if (N[i].St != Ns.Free || AdjHead[i] < 0 || N[i].Posed) continue;
                // a falling blob does not pull on anything
                float fall = Mathf.Clamp01(1f - N[i].V.magnitude * 1.2f);
                _load[i] = N[i].Vol * 1000f * fall;
                _key[n] = N[i].P.y;
                _byHeight[n++] = i;
            }
            SortKeys.Sort(_key, _byHeight, n);
            System.Array.Clear(_tension, 0, LCount);
            for (int k = 0; k < n; k++)
            {
                int i = _byHeight[k];
                float y = N[i].P.y;
                int ups = 0;
                for (int e = AdjHead[i]; e >= 0; e = AdjNext[e]) if (N[OtherEnd(e)].P.y > y) ups++;
                if (ups == 0) continue;
                float g = Mathf.Max(0f, ParamsOf(N[i].Em)[(int)Pm.Gravity]);
                for (int e = AdjHead[i]; e >= 0; e = AdjNext[e])
                {
                    int o = OtherEnd(e);
                    if (N[o].P.y <= y) continue;
                    _tension[e >> 1] = _load[i] / ups * g;
                    _load[o] += _load[i] / ups;
                }
            }
        }

        /// <summary>How fast a burst that flies on slows down, per second.</summary>
        private const float FlyDrag = 1.2f;

        /// <summary>0.19.0: puts the strings without physics where they belong, each step before it moves the rest.</summary>
        public System.Action<float> Pose;

        private static bool Moves(ref Node n) => n.St == Ns.Free && !n.Posed;

        private void SubStep(float h)
        {
            float held = 0f, ofBrake = -1f, ofStep = -1f, slow = 1f, slower = 1f;
            for (int i = 0; i < NCount; i++)
            {
                ref Node n = ref N[i];
                if (n.St == Ns.Dead) continue;
                if (n.St == Ns.Held)
                {
                    if (n.Draw > 0f) n.Draw -= h;
                    Vector3 at = HeldPoint != null ? HeldPoint(n.Holder) : n.P;
                    if (float.IsNaN(at.x)) { Release(i); }
                    else { n.V = (at - n.P) / Mathf.Max(h, 1e-5f); held = Mathf.Max(held, n.V.sqrMagnitude); n.P = at; n.O = at; continue; }
                }
                if (n.St != Ns.Free || n.Posed) continue;
                if (n.Keep)
                {
                    // all of a strand's blobs slow down alike, so it grows like a drawing made bigger: its shape stays
                    n.O = n.P;
                    if (n.Flies)
                    {
                        // it takes to flying as fast as the shooting out ends
                        if (n.Brake != ofBrake || h != ofStep) { ofBrake = n.Brake; ofStep = h; slow = Mathf.Exp(-n.Brake * h); slower = Mathf.Exp(-FlyDrag * h); }
                        n.Shot *= slow;
                        n.Fly *= slower;
                        n.Fly.y -= n.Sag * h;
                        float out_ = n.Brake * n.Age;
                        n.V = out_ > 9f ? n.Shot + n.Fly : n.Shot + n.Fly * (1f - Mathf.Exp(-out_));
                        n.P += n.V * h;
                        if (n.Ignore > 0f) n.Ignore -= h;
                        continue;
                    }
                    n.V *= Mathf.Exp(-n.Brake * h);
                    n.V.y -= n.Sag * h;
                    n.P += n.V * h;
                    if (n.Ignore > 0f) n.Ignore -= h;
                    continue;
                }
                var p = ParamsOf(n.Em);
                n.O = n.P;
                float drag = Mathf.Exp(-(p[(int)Pm.AirDrag] + (n.Draw > 0f ? n.Brake : 0f)) * h);
                n.V *= drag;
                n.V.y -= p[(int)Pm.Gravity] * h;
                float sp = n.V.sqrMagnitude;
                if (sp > 144f) n.V *= 12f / Mathf.Sqrt(sp);
                n.P += n.V * h;
                if (n.Ignore > 0f) n.Ignore -= h;
                if (n.Draw > 0f) n.Draw -= h;
            }

            // links with a free end, in their order: nothing changes its state in these iterations, and the others do nothing here
            if (_act.Length < LCount) _act = new int[L.Length];
            int na = 0;
            for (int i = 0; i < LCount; i++)
                if (L[i].Alive && !N[L[i].A].Keep && !N[L[i].B].Keep && (Moves(ref N[L[i].A]) || Moves(ref N[L[i].B]))) _act[na++] = i;
            const int Its = 6;
            for (int it = 0; it < Its; it++)
                for (int j = 0; j < na; j++)
                {
                    int i = _act[(it & 1) == 0 ? j : na - 1 - j];
                    ref Link l = ref L[i];
                    ref Node a = ref N[l.A];
                    ref Node b = ref N[l.B];
                    float wa = Moves(ref a) ? 1f / Mathf.Max(1e-9f, a.Vol) : 0f;
                    float wb = Moves(ref b) ? 1f / Mathf.Max(1e-9f, b.Vol) : 0f;
                    float ws = wa + wb;
                    if (ws <= 0f) continue;
                    Vector3 d = b.P - a.P;
                    float len = d.magnitude;
                    if (len < 1e-7f) continue;
                    float e = len - l.Rest;
                    if (a.Draw > 0f && b.Draw > 0f) continue;
                    // a string cannot be pushed, only pulled; a little push keeps it from folding into one point
                    // (a stream moves closer together where it slows down: pushed, it would fold up into a zigzag)
                    float k = e > 0f ? 0.8f : a.St == Ns.Free && b.St == Ns.Free && !l.Jet ? 0.06f : 0f;
                    if (it == 0 && e > 0f) { a.Pull += e; b.Pull += e; }
                    d *= k * e / (len * ws);
                    if (wa > 0f) a.P += d * wa;
                    if (wb > 0f) b.P -= d * wb;
                }

            // a string that draws itself in takes a moment; only a source may pull it along faster
            float quick = Mathf.Min(6f, Mathf.Max(1.4f, 1.2f * Mathf.Sqrt(held)));
            for (int i = 0; i < NCount; i++)
            {
                ref Node n = ref N[i];
                if (n.St != Ns.Free || n.Draw > 0f || n.Keep || n.Posed) continue;
                Vector3 went = n.P - n.O;
                float far = went.sqrMagnitude, most = Mathf.Max(quick, n.V.magnitude) * h;
                if (far > most * most) n.P = n.O + went * (most / Mathf.Sqrt(far));
            }

            // thick goo keeps neighbours together: a share of the speed difference goes each step
            float inv = 1f / h;
            for (int i = 0; i < NCount; i++)
                if (N[i].St == Ns.Free && !N[i].Keep && !N[i].Posed) N[i].V = (N[i].P - N[i].O) * inv;
            for (int j = 0; j < na; j++)
            {
                int i = _act[j];
                ref Node a = ref N[L[i].A];
                ref Node b = ref N[L[i].B];
                if (!Moves(ref a) || !Moves(ref b) || a.Draw > 0f || b.Draw > 0f) continue;
                Vector3 dv = (b.V - a.V) * 0.10f;
                float tot = a.Vol + b.Vol;
                a.V += dv * (b.Vol / tot);
                b.V -= dv * (a.Vol / tot);
            }

            // what each free blob would touch along its way: only reads the surfaces, so on worker threads
            if (_hitOk.Length < NCount * 8) { _hitOk = new bool[N.Length * 8]; _hits = new GooHit[N.Length * 8]; }
            ParallelFor.Run(NCount, _look ?? (_look = LookAhead), 48);
            for (int i = 0; i < NCount; i++)
            {
                if (N[i].St != Ns.Free) continue;
                ref Node n = ref N[i];
                if (n.Ignore > 0f || n.Through || n.Posed) continue;
                Vector3 move = n.P - n.O;
                float len = move.magnitude;
                float r = Mathf.Max(0.0012f, 0.55f * n.R);
                int bits = len > 0.014f ? Mathf.Min(8, Mathf.CeilToInt(len / 0.014f)) : 1;
                for (int s = 1; s <= bits; s++)
                {
                    Vector3 at = n.O + move * ((float)s / bits);
                    GooHit hit = _hits[i * 8 + s - 1];
                    if (!_hitOk[i * 8 + s - 1])
                    {
                        if (Pool == null) continue;
                        // in a big heap hundreds lie still on their strings: those look for its top every 4th step (0.20.2)
                        if (((i + _stepNo) & 3) != 0 && Pool.AnyWide && n.V.sqrMagnitude < 0.04f) continue;
                        // resting on the end of its own string, with nothing above to hang from: it has come down
                        bool rests = n.V.sqrMagnitude < 0.01f && n.Age > 0.3f && !Hangs(i);
                        if ((n.V.y >= 0f && !rests) || !Pool.Top(at, rests ? r + 0.025f : r, out hit)) continue;
                        Vector3 from = n.P, off = n.Off;
                        Stick(i, ref hit);
                        N[i].Lift = Pool.TopHeight;
                        n.Nd = Pool.TopNormal;
                        N[i].P = hit.Point + Rise(ref n);
                        N[i].O = N[i].P;
                        n.Off = off;
                        Moved(ref n, from);
                        break;
                    }
                    // it just let go: it does not stick again at once, unless it is pushed in
                    if (n.Hang > 0f && hit.Dist > -0.003f) continue;
                    Stick(i, ref hit);
                    break;
                }
                if (n.Hang > 0f) n.Hang -= h;
            }
        }

        private bool[] _hitOk = new bool[0];
        private GooHit[] _hits = new GooHit[0];
        private int[] _act = new int[0];
        private System.Action<int, int> _look;

        /// <summary>For free blobs from..to: the surface at each bit of the way it moves in this sub-step.</summary>
        private void LookAhead(int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                if (N[i].St != Ns.Free || N[i].Ignore > 0f || N[i].Through || N[i].Posed) continue;
                Vector3 o = N[i].O, move = N[i].P - o;
                float len = move.magnitude;
                float r = Mathf.Max(0.0012f, 0.55f * N[i].R);
                int bits = len > 0.014f ? Mathf.Min(8, Mathf.CeilToInt(len / 0.014f)) : 1;
                if (Skin.AnyOutside(N[i].Em))
                {
                    Vector3 was = o;
                    for (int s = 1; s <= bits; s++)
                    {
                        Vector3 next = o + move * ((float)s / bits);
                        _hitOk[i * 8 + s - 1] = Skin.ClosestFrom(was, next, r, 0.018f, s == 1 ? Skin.Fresh : 0, ref N[i].Side, ref N[i].Of, out _hits[i * 8 + s - 1], N[i].Em);
                        was = next;
                    }
                    continue;
                }
                for (int s = 1; s <= bits; s++)
                    _hitOk[i * 8 + s - 1] = Skin.Closest(o + move * ((float)s / bits), r, 0.018f, out _hits[i * 8 + s - 1], N[i].Em);
            }
        }

        /// <summary>Is there something of its string above it that it hangs from?</summary>
        private bool Hangs(int i)
        {
            for (int e = AdjHead[i]; e >= 0; e = AdjNext[e])
            {
                if (!L[e >> 1].Alive) continue;
                int o = OtherEnd(e);
                if (N[o].St == Ns.Dead) continue;
                if (N[o].St == Ns.Held || (N[o].St == Ns.Free && N[o].P.y > N[i].P.y + 0.004f)) return true;
            }
            return false;
        }

        /// <summary>From where it lies to where it is. On top of a heap that is mostly up, as the heap grows: along a normal that turns, it would swing.</summary>
        public static Vector3 Rise(ref Node n)
        {
            if (n.Lift <= 0.004f || n.Nd.sqrMagnitude < 0.1f) return n.N * n.Lift;
            Vector3 up = 0.45f * n.Nd + 0.55f * Vector3.up;
            float m = up.magnitude;
            if (m < 0.05f) return n.N * n.Lift;
            return Vector3.Lerp(n.N, n.Nd, (n.Lift - 0.004f) / 0.004f) * 0.004f + up * ((n.Lift - 0.004f) / m);
        }

        public static bool Jump(Vector3 went, Vector3 should) => went.magnitude > 1.5f * should.magnitude + 0.0003f;

        /// <summary>It was put somewhere else: it is drawn going there.</summary>
        public static void Moved(ref Node n, Vector3 from)
        {
            n.Off = Vector3.ClampMagnitude(n.Off + from - n.P, 0.05f);
        }

        public void Stick(int i, ref GooHit hit)
        {
            ref Node n = ref N[i];
            Vector3 from = n.P;
            bool was = n.Age > 0f;
            n.St = Ns.Stuck;
            n.Surf = hit.Surf; n.At = hit.At; n.N = hit.Normal;
            n.Side = (sbyte)(hit.Surf >= 0 ? 1 : 0); n.Of = (short)hit.Surf;
            n.Lift = Mathf.Min(0.004f, 0.35f * n.R);
            n.Nd = hit.Normal;
            n.P = hit.Point + Rise(ref n);
            n.O = n.P;
            if (was) Moved(ref n, from);
            n.StuckT = 0f;
            n.Hit = n.V;
            n.V = Vector3.zero;
            // rain: splashes, and stays or vanishes, once the step is done (GooSystem.RainLanded)
            if (n.Rain > 0) Landed.Add(i);
        }

        /// <summary>0.10.0: rain drops and splash droplets that stuck in this step.</summary>
        public readonly List<int> Landed = new List<int>();

        /// <summary>Can this source make another blob without pushing one of its own out?</summary>
        public bool HasRoom(int em) => Alive < HardMax && Room(em) > 0;

        /// <summary>How many more blobs this source may have.</summary>
        public int RoomOf(int em) => Room(em);

        // ------------------------------------------------------------------ goo running along the strings

        private float[] _flow = new float[512];

        private void Flow(float dt)
        {
            if (_flow.Length < N.Length) _flow = new float[N.Length];
            if (_lq.Length < L.Length) _lq = new float[L.Length];
            System.Array.Clear(_flow, 0, NCount);
            // what each link passes on, from the blobs as they are: on worker threads; then added up in link order, as before
            _flowDt = dt;
            ParallelFor.Run(LCount, _flowLinks ?? (_flowLinks = FlowLinks), 256);
            for (int i = 0; i < LCount; i++)
            {
                float q = _lq[i];
                if (q == 0f) continue;
                _flow[L[i].A] -= q;
                _flow[L[i].B] += q;
            }
            for (int i = 0; i < NCount; i++)
                if (N[i].St != Ns.Dead) N[i].Vol = Mathf.Max(1e-11f, N[i].Vol + _flow[i]);
        }

        private float[] _lq = new float[512];
        private float _flowDt;
        private System.Action<int, int> _flowLinks;

        private void FlowLinks(int lo, int hi)
        {
            for (int i = lo; i < hi; i++)
            {
                _lq[i] = 0f;
                if (!L[i].Alive) continue;
                ref Node a = ref N[L[i].A];
                ref Node b = ref N[L[i].B];
                if (a.Keep || b.Keep) continue;
                bool thrown = a.Draw > 0f && b.Draw > 0f;
                if (thrown && L[i].Sheet) continue;
                var p = ParamsOf(a.Em);
                Vector3 d = b.P - a.P;
                float len = d.magnitude;
                if (len < 1e-6f) continue;
                d /= len;
                float q = 0f;
                // down, or towards the front of a flying rope
                float down = -d.y;
                if (a.St == Ns.Free && b.St == Ns.Free && a.Deg <= 2)
                {
                    Vector3 v = a.V + b.V;
                    float sp = v.magnitude;
                    if (sp > 1.2f) down = Vector3.Dot(d, v) / sp;
                }
                float ref0 = p[(int)Pm.Thickness], runny = p[(int)Pm.Runny];
                float from = down > 0f ? a.R : b.R;
                q += p[(int)Pm.Head] * down * Mathf.Min(2f, from / ref0) * 0.55f;
                // surface tension: thin parts empty into thick ones, which is what makes beads
                float dr = (b.R - a.R) / Mathf.Max(1e-5f, a.R + b.R);
                float wav = Mathf.Sin(a.Seed * 40f + b.Seed * 17f);
                if (Mathf.Min(a.R, b.R) < 0.5f * ref0)
                {
                    // a thin thread evens out, or the ends would be used up first and it would always snap there
                    q -= 3.5f * dr;
                    dr = 0f;
                }
                float most = 0.05f;
                if ((thrown || len > 1.07f * L[i].Rest) && a.St != Ns.Stuck && b.St != Ns.Stuck)
                {
                    q = -14f * dr;
                    dr = wav = 0f;
                    most = 0.2f;
                }
                bool lie = a.St == Ns.Stuck && b.St == Ns.Stuck;
                if (lie)
                {
                    q = 0.4f * q - 2.5f * dr;
                    wav = 0f;
                }
                q += (p[(int)Pm.Beads] + 2f * runny) * (dr * 1.6f + wav * 0.12f) * (lie ? 0.08f : 1f);
                float vol = q > 0f ? a.Vol : b.Vol;
                q = Mathf.Clamp(q * _flowDt, -most, most) * vol;
                // a neck never empties: the thread stays until it is pulled apart
                float floor = Floor(q > 0f ? a.Half : b.Half, ref0) * (1f - runny);
                float left = (q > 0f ? a.Vol : b.Vol) - Mathf.Abs(q);
                if (left < floor) continue;
                // and a head has a most it can hold
                float cap = 14f * 4.18879f * ref0 * ref0 * ref0;
                if ((q > 0f ? b.Vol : a.Vol) > cap) continue;
                _lq[i] = q;
            }
        }

        // its half-length only: the whole blob is too big to copy for each link
        private static float Floor(float half, float ref0)
        {
            float r = 0.30f * ref0;
            return 3.14159f * r * r * Mathf.Max(half, r);
        }

        // ------------------------------------------------------------------ lengthening and snapping

        // how thick a goo is to draw out: the same for all its links, so worked out once per pass
        private float[] _eta = new float[16];
        private int[] _etaAt = new int[16];
        private int _linksNo;

        private float Eta(int em, float[] p)
        {
            if (em < 0 || em >= 1024) return 40f * Mathf.Pow(10f, (0.35f - p[(int)Pm.Stretch]) * 8f);
            if (em >= _eta.Length) { System.Array.Resize(ref _eta, em * 2); System.Array.Resize(ref _etaAt, em * 2); }
            if (_etaAt[em] != _linksNo) { _eta[em] = 40f * Mathf.Pow(10f, (0.35f - p[(int)Pm.Stretch]) * 8f); _etaAt[em] = _linksNo; }
            return _eta[em];
        }

        private void Links(float dt)
        {
            _linksNo++;
            int count = LCount;
            for (int i = 0; i < count; i++)
            {
                if (!L[i].Alive) continue;
                ref Link l = ref L[i];
                ref Node a = ref N[l.A];
                ref Node b = ref N[l.B];
                if (a.Keep || b.Keep) continue;
                var p = ParamsOf(a.Em);
                float len = (b.P - a.P).magnitude;
                float e = len - l.Rest;
                bool bothStuck = a.St != Ns.Free && b.St != Ns.Free;
                if (l.Jet && (a.St != Ns.Free || b.St != Ns.Free)) l.Jet = false;       // it has come down
                if (a.Draw > 0f && b.Draw > 0f) l.Rest = len;
                else if (e > 0f)
                {
                    if (bothStuck) l.Rest = len;
                    else
                    {
                        // pulled apart faster than it can follow: it gives way at once; otherwise it lengthens like
                        // honey, as fast as what hangs on it and its thickness say
                        if (l.Rest < len / 1.12f) l.Rest = len / 1.12f;
                        float rl = Mathf.Sqrt(Mathf.Min(a.Vol, b.Vol) / (3.14159f * Mathf.Max(1e-4f, len)));
                        float area = 3.14159f * Mathf.Max(0.0005f, rl) * Mathf.Max(0.0005f, rl);
                        float eta = Eta(a.Em, p);
                        l.Rest *= 1f + Mathf.Min(9f, _tension[i] / (3f * eta * area)) * dt;
                    }
                }
                else if (!bothStuck)
                {
                    // slack draws in, slowly: that is what rounds a broken end into a bead
                    float ends = (a.Deg == 1 || b.Deg == 1) ? 2.2f : 0.35f;
                    l.Rest += l.Jet ? e : e * Mathf.Clamp01(ends * dt);
                    if (a.Deg == 1 || b.Deg == 1) l.Rest *= 1f - 0.25f * dt;
                }
                else l.Rest = len;
                l.Rest = Mathf.Max(0.0004f, l.Rest);

                float v = Mathf.Min(a.Vol / Mathf.Max(1, a.Deg), b.Vol / Mathf.Max(1, b.Deg)) * 2f;
                float r = Mathf.Sqrt(v / (3.14159f * Mathf.Max(1e-5f, len)));
                float thin = p[(int)Pm.Snap] * p[(int)Pm.Thickness] * (l.Web ? 0.45f : 1f) * (bothStuck ? 0.5f : 1f);
                float runny = p[(int)Pm.Runny];
                if (runny > 0f) thin *= 1f + 2f * runny;
                // lying on something it only tears when it is pulled apart; where it just came down it holds
                if (bothStuck)
                {
                    // drawn out by what runs down it, it parts and its ends draw in; where it just came down it holds
                    bool lies = a.St == Ns.Stuck && b.St == Ns.Stuck;
                    float far = Mathf.Max(4f * Mathf.Max(0.012f, 3.2f * p[(int)Pm.Thickness]), 1.2f * p[(int)Pm.WebReach]);
                    // runny goo does not lie in strings: soon parted into drops that run on their own
                    float settle = runny > 0f ? 0.8f * (1f - runny) + 0.05f : 0.8f;
                    float shortest = runny > 0f ? 0.008f * (1f - runny) : 0.008f;
                    if (lies && !l.Sheet && !a.Paint && !b.Paint && a.StuckT > settle && b.StuckT > settle && len > shortest && (runny > 0.5f || (!l.Web && r < 0.6f * p[(int)Pm.Snap] * p[(int)Pm.Thickness] * (1f + 4f * runny)) || len > far))
                    {
                        // skin is stretched for a moment when a pose changes, and back again: only what stays like this parts
                        l.Over += dt;
                        if (l.Over > settle)
                        {
                            a.Back = b.Back = 1.2f;
                            KillLink(i);
                            continue;
                        }
                    }
                    else l.Over = 0f;
                    thin = 0f;
                }
                else if (a.St == Ns.Stuck || b.St == Ns.Stuck) thin *= 0.4f;
                if (l.Hold > 0f) { l.Hold -= dt; thin = 0f; }
                else if (l.Sheet && len > 0.045f) { KillLink(i); continue; }
                bool thrown = a.Draw > 0f || b.Draw > 0f;
                if (thrown) thin *= 0.6f;
                if (r < thin && !bothStuck)
                {
                    int x = l.A, y = l.B;
                    KillLink(i);
                    Shield(x, 4);
                    Shield(y, 4);
                    continue;
                }
                if (len > 1.2f && !(a.St == Ns.Stuck && b.St == Ns.Stuck))
                {
                    KillLink(i);
                    continue;
                }
                if (l.Sheet) continue;
                // a long link gets a blob of its own, so it can bend and bead
                float most = Mathf.Max(0.012f, 3.2f * p[(int)Pm.Thickness]);
                // a string without physics is a drawn curve, and its blobs cost next to nothing: enough of them to be round
                // (while it still comes into its shape its steps are uneven, and dividing them would go on and on)
                if (a.Shaped || b.Shaped) most = 0.007f;
                // 1.0.5: near the source's limit every blob for a lying string is taken from another one. Skin is stretched with
                // every movement and back again: only a string that stays too long gets a blob, and only one with goo in it
                bool lying = a.St == Ns.Stuck && b.St == Ns.Stuck && !a.Shaped && !b.Shaped && Room(a.Em) <= Mathf.Max(8, Cap(a.Em) / 10);
                if (lying)
                {
                    if (len <= 1.5f * most) { l.Long = 0f; continue; }
                    l.Long += dt;
                    if (l.Long < LongFor || Giving(l.A) + Giving(l.B) < 1e-11f) continue;
                }
                if (len > most && a.St != Ns.Dead && b.St != Ns.Dead)
                {
                    if (Room(a.Em) > 8) Split(i, len);
                    else if (len > 1.5f * most && _divide > 0)
                    {
                        // so many per step at most, the rest has its turn in the next
                        _divide--;
                        // none to be had: none for the others either
                        // a thread in the air is drawn round with few blobs, and takes none from what lies; but it is
                        // never left as one straight line, however long
                        bool air = a.St != Ns.Stuck || b.St != Ns.Stuck;
                        if (air ? len < 4f * most || Room(a.Em) <= -Cap(a.Em) / 10 : !Join(Mathf.Min(0.75f * len, 1.2f * most))) continue;      // (not so long that it is divided again at once)
                        _reserve = true;
                        if (L[i].Alive && N[L[i].A].St != Ns.Dead && N[L[i].B].St != Ns.Dead) Split(i, len);
                        _reserve = false;
                    }
                }
            }
        }

        /// <summary>The next few links of a string that just snapped cannot snap for a while, and it stops being drawn out.</summary>
        private void Shield(int from, int steps)
        {
            int at = from, last = -1;
            for (int k = 0; k <= steps; k++)
            {
                N[at].Draw = 0f;
                int go = -1, by = -1;
                for (int e = AdjHead[at]; e >= 0; e = AdjNext[e])
                {
                    if (!L[e >> 1].Alive || L[e >> 1].Sheet) continue;
                    int o = OtherEnd(e);
                    if (o == last || o == from || N[o].St == Ns.Dead) continue;
                    go = o; by = e >> 1;
                    break;
                }
                if (go < 0) return;
                L[by].Hold = Mathf.Max(L[by].Hold, 0.35f);
                last = at;
                at = go;
            }
        }

        /// <summary>What blob i gives to one put between it and the next.</summary>
        private float Giving(int i) => N[i].Deg <= 2 ? 0.34f * N[i].Vol : Mathf.Min(0.45f * N[i].Vol, N[i].Vol / (N[i].Deg + 1) * 0.66f);
        private const float LongFor = 0.5f;          // seconds a lying string stays too long before it gets a blob, near the limit

        private void Split(int i, float len)
        {
            int ia = L[i].A, ib = L[i].B;
            float ta = Giving(ia), tb = Giving(ib);
            float take = ta + tb;
            if (take < 1e-11f) return;
            int em = N[ia].Em;
            int m = NewNode((N[ia].P + N[ib].P) * 0.5f, (N[ia].V + N[ib].V) * 0.5f, take, em, N[ia].Life);
            if (m < 0) return;
            N[ia].Vol -= ta;
            N[ib].Vol -= tb;
            Like(m, ia);
            ref Node n = ref N[m];
            n.Age = Mathf.Min(N[ia].Age, N[ib].Age);
            n.Paint = N[ia].Paint && N[ib].Paint;
            n.Out = Mathf.Max(N[ia].Out, N[ib].Out);
            n.Webbed = true;
            if (N[ia].Side == 1 && N[ib].Side == 1) { n.Side = 1; n.Of = N[ia].Of == N[ib].Of ? N[ia].Of : SkinSet.OfAll; }
            else n.Side = System.Math.Max(N[ia].Side == 1 ? (sbyte)0 : N[ia].Side, N[ib].Side == 1 ? (sbyte)0 : N[ib].Side);
            n.Ignore = Mathf.Max(N[ia].Ignore, N[ib].Ignore);
            n.Draw = Mathf.Min(N[ia].Draw, N[ib].Draw);
            n.Fade = Mathf.Min(N[ia].Fade, N[ib].Fade);
            n.Hang = 0.15f;
            n.R = 0.5f * (N[ia].R + N[ib].R);
            n.Rd = 0.5f * (N[ia].Rd + N[ib].Rd);
            n.Lay = 0.5f * (N[ia].Lay + N[ib].Lay);
            // between two lying blobs it is laid on the surface at once
            GooHit on;
            if (N[ia].St == Ns.Stuck && N[ib].St == Ns.Stuck && Skin.Closest(N[m].P, 0.03f, 0.03f, out on, N[m].Em))
            {
                Stick(m, ref on);
                N[m].StuckT = Mathf.Min(N[ia].StuckT, N[ib].StuckT);
            }
            float rest = L[i].Rest * 0.5f;
            bool web = L[i].Web, jet = L[i].Jet;
            // in a string without physics the new links hold as the one before them did: they may have their turn in this same
            // step, before Ties, and a thin string was cut there (0.19.2). With physics that cut stays: it is what ends a
            // string that sags further and further, before it lies on the floor in a thousand blobs
            float hold = N[ia].Posed || N[ib].Posed ? L[i].Hold : 0f;
            KillLink(i);
            int la = NewLink(ia, m, rest, web), lb = NewLink(m, ib, rest, web);
            if (hold > 0f) { if (la >= 0) L[la].Hold = hold; if (lb >= 0) L[lb].Hold = hold; }
            if (jet) { if (la >= 0) L[la].Jet = true; if (lb >= 0) L[lb].Jet = true; }
        }

        // ------------------------------------------------------------------ strings with a set length

        // Key: of a two-point string (GooPair.Key), 0 = a source's string between. A pair's string never thins apart:
        // only the distance snaps it
        private struct Tie { public int A, B, Key; public float Most; }
        private readonly List<Tie> _ties = new List<Tie>();
        private int[] _seen = new int[512];
        private int _stamp;
        private readonly List<int> _path = new List<int>(), _pathLinks = new List<int>();

        /// <summary>A string between two held blobs that snaps when they are further apart than this.</summary>
        public void AddTie(int a, int b, float most, int key = 0) { _ties.Add(new Tie { A = a, B = b, Most = most, Key = key }); }

        /// <summary>Two-point strings that snapped since this was last emptied: their key, and how far apart the ends were (0 = it broke some other way).</summary>
        public readonly List<KeyValuePair<int, float>> Snapped = new List<KeyValuePair<int, float>>();

        public bool HasTieKey(int key)
        {
            for (int k = 0; k < _ties.Count; k++) if (_ties[k].Key == key) return true;
            return false;
        }

        public int TieKey(int k) => _ties[k].Key;
        public void SetTieKey(int k, int key) { var t = _ties[k]; t.Key = key; _ties[k] = t; }

        /// <summary>A two-point string snaps at this length from now on (its pair's Snaps at was changed or keyed). False when it has none.</summary>
        public bool SetTieMost(int key, float most)
        {
            for (int k = 0; k < _ties.Count; k++)
                if (_ties[k].Key == key) { var t = _ties[k]; t.Most = most; _ties[k] = t; return true; }
            return false;
        }

        /// <summary>A two-point string snaps now, in the middle half of it.</summary>
        public void CutTie(int key)
        {
            Adjacency();
            for (int k = _ties.Count - 1; k >= 0; k--)
            {
                if (_ties[k].Key != key) continue;
                var t = _ties[k];
                _ties.RemoveAt(k);
                if (Walk(t) && _pathLinks.Count > 0) KillLink(_pathLinks[Mathf.Clamp((int)(_pathLinks.Count * (0.25f + 0.5f * Rnd())), 0, _pathLinks.Count - 1)]);
                Snapped.Add(new KeyValuePair<int, float>(key, -1f));
            }
        }

        /// <summary>The scene has two-point strings: their snapped halves are drawn in each step.</summary>
        public bool PairsOn;
        private readonly HashSet<int> _tiedKeys = new HashSet<int>();

        /// <summary>
        /// The halves of a snapped two-point string draw back into beads at their ends, quickly, as saliva does: they
        /// neither stretch under their weight nor drip. A tip that has come back to the blob before it goes into it.
        /// </summary>
        private void Recoil(float dt)
        {
            _tiedKeys.Clear();
            for (int k = 0; k < _ties.Count; k++) if (_ties[k].Key != 0) _tiedKeys.Add(_ties[k].Key);
            float shrink = 1f - Mathf.Min(0.5f, 6f * dt);
            for (int i = 0; i < LCount; i++)
            {
                if (!L[i].Alive) continue;
                ref Link l = ref L[i];
                int key = N[l.A].Pair;
                if (key == 0 || key != N[l.B].Pair || _tiedKeys.Contains(key)) continue;
                float len = (N[l.A].P - N[l.B].P).magnitude;
                l.Hold = Mathf.Max(l.Hold, 3f * Step);
                l.Rest = Mathf.Max(0.0004f, Mathf.Min(l.Rest, len) * shrink);
                int tip = N[l.A].Deg == 1 && !N[l.A].Pin ? l.A : N[l.B].Deg == 1 && !N[l.B].Pin ? l.B : -1;
                if (tip < 0) continue;
                int o = tip == l.A ? l.B : l.A;
                if (len > 0.8f * (N[tip].R + N[o].R) + 0.0005f) continue;
                N[o].Vol += N[tip].Vol;
                N[o].Deg--;
                KillLink(i);
                KillNode(tip);
            }
        }

        // a string's end: held by a source, or one end of a two-point string
        private bool TieEnd(int i) => N[i].St == Ns.Held || (N[i].St == Ns.Stuck && N[i].Pin);

        public bool HasTie(int a, int b)
        {
            for (int k = 0; k < _ties.Count; k++) if (_ties[k].A == a && _ties[k].B == b) return true;
            return false;
        }

        /// <summary>0.19.0: the blobs of string k from its one end to its other, null while it has not all of them.</summary>
        public List<int> PathOf(int k)
        {
            var t = _ties[k];
            return t.A < NCount && t.B < NCount && TieEnd(t.A) && TieEnd(t.B) && Walk(t) ? _path : null;
        }

        public int TieCount => _ties.Count;
        public void GetTie(int k, out int a, out int b, out float most) { a = _ties[k].A; b = _ties[k].B; most = _ties[k].Most; }

        /// <summary>From one end of a string to the other; false when it has snapped.</summary>
        private bool Walk(Tie t)
        {
            if (_seen.Length < N.Length) _seen = new int[N.Length];
            _stamp++;
            _path.Clear(); _pathLinks.Clear();
            int at = t.A;
            _seen[at] = _stamp;
            _path.Add(at);
            while (at != t.B && _path.Count < 400)
            {
                int go = -1, by = -1;
                for (int e = AdjHead[at]; e >= 0; e = AdjNext[e])
                {
                    if (!L[e >> 1].Alive || L[e >> 1].Web) continue;
                    int o = OtherEnd(e);
                    if (_seen[o] == _stamp || N[o].St == Ns.Dead || ((N[o].St == Ns.Held || N[o].Pin) && o != t.B)) continue;
                    go = o; by = e >> 1;
                    break;
                }
                if (go < 0) return false;
                _seen[go] = _stamp;
                _path.Add(go); _pathLinks.Add(by);
                at = go;
            }
            return at == t.B;
        }

        /// <summary>
        /// While both its ends hold, a string thins evenly over its whole length: without this the first place to
        /// get a little thinner would take all the stretching, and every string would snap at once.
        /// </summary>
        private void Ties()
        {
            Adjacency();
            for (int k = _ties.Count - 1; k >= 0; k--)
            {
                var t = _ties[k];
                if (t.A >= NCount || t.B >= NCount || !TieEnd(t.A) || !TieEnd(t.B) || !Walk(t))
                {
                    _ties.RemoveAt(k);
                    if (t.Key != 0) Snapped.Add(new KeyValuePair<int, float>(t.Key, 0f));
                    continue;
                }
                float len = 0f, vol = 0f;
                for (int i = 0; i < _pathLinks.Count; i++) len += (N[L[_pathLinks[i]].A].P - N[L[_pathLinks[i]].B].P).magnitude;
                for (int i = 0; i < _path.Count; i++) vol += N[_path[i]].Vol;
                if ((N[t.A].P - N[t.B].P).sqrMagnitude > t.Most * t.Most)
                {
                    _ties.RemoveAt(k);
                    if (t.Key != 0) Snapped.Add(new KeyValuePair<int, float>(t.Key, (N[t.A].P - N[t.B].P).magnitude));
                    // somewhere in the middle half of it
                    KillLink(_pathLinks[Mathf.Clamp((int)(_pathLinks.Count * (0.25f + 0.5f * Rnd())), 0, _pathLinks.Count - 1)]);
                    continue;
                }
                // the blobs at the ends keep a little more than their share: the string widens where it holds on
                float share = vol / Mathf.Max(1f, _path.Count + 2f), rest = 0f;
                for (int i = 0; i < _pathLinks.Count; i++) rest += L[_pathLinks[i]].Rest;
                rest /= Mathf.Max(1, _pathLinks.Count);
                for (int i = 0; i < _path.Count; i++)
                {
                    float want = share * (i == 0 || i == _path.Count - 1 ? 2f : 1f);
                    N[_path[i]].Vol += (want - N[_path[i]].Vol) * 0.12f;
                }
                for (int i = 0; i < _pathLinks.Count; i++) L[_pathLinks[i]].Rest += (rest - L[_pathLinks[i]].Rest) * 0.2f;
                // a two-point string holds until its ends are far enough apart, however thin it gets
                if (t.Key != 0) for (int i = 0; i < _pathLinks.Count; i++) L[_pathLinks[i]].Hold = Mathf.Max(L[_pathLinks[i]].Hold, 3f * Step);
            }
        }

        private int _mergeAt;

        /// <summary>Blobs that have lain on the same item next to each other for a while become one, so a long pour does not get slower.</summary>
        private void MergeStuck()
        {
            if (NCount == 0) return;
            for (int look = 0; look < 40; look++)
            {
                int e0 = _mergeAt++ % Mathf.Max(1, LCount);
                if (LCount == 0 || !L[e0].Alive) continue;
                int a = L[e0].A, b = L[e0].B;
                if (N[a].St != Ns.Stuck || N[b].St != Ns.Stuck || N[a].Keep || N[b].Keep || N[a].StuckT < 1.5f || N[b].StuckT < 1.5f || N[a].Surf != N[b].Surf || N[a].Em != N[b].Em || N[a].Paint != N[b].Paint || N[a].Pin || N[b].Pin || N[a].Pair != N[b].Pair || N[a].Out != N[b].Out || N[a].Col != N[b].Col) continue;
                float r0 = ParamsOf(N[a].Em)[(int)Pm.Thickness];
                if ((N[a].P - N[b].P).sqrMagnitude > 0.8f * r0 * 0.8f * r0) continue;
                if (N[a].Vol < N[b].Vol) { int t = a; a = b; b = t; }
                N[a].Vol += N[b].Vol;
                N[a].Age = Mathf.Min(N[a].Age, N[b].Age);
                // b's other links go to a
                for (int i = 0; i < LCount; i++)
                {
                    if (!L[i].Alive || i == e0) continue;
                    if (L[i].A == b) L[i].A = a;
                    else if (L[i].B == b) L[i].B = a;
                    else continue;
                    if (L[i].A == L[i].B || Joined2(i)) KillLink(i);
                }
                KillLink(e0);
                KillNode(b);
                return;
            }
        }

        /// <summary>Is there another link between the same two blobs?</summary>
        private bool Joined2(int i)
        {
            for (int k = 0; k < LCount; k++)
                if (k != i && L[k].Alive && ((L[k].A == L[i].A && L[k].B == L[i].B) || (L[k].A == L[i].B && L[k].B == L[i].A))) return true;
            return false;
        }

        // ------------------------------------------------------------------ goo on items

        private void Skins(float dt)
        {
            Lying();
            int count = NCount;
            for (int i = 0; i < count; i++)
            {
                if (N[i].St != Ns.Stuck || N[i].Streak) continue;
                var p = ParamsOf(N[i].Em);
                N[i].StuckT += dt;
                // juice stays as it was drawn, or as it landed
                if (N[i].Keep) continue;
                if (!N[i].Webbed && N[i].StuckT > 0.02f)
                {
                    N[i].Webbed = true;
                    Web(i, p);
                }
                ref Node n = ref N[i];
                // a two-point string's blobs stay with it: they neither run, drip nor melt into a pool (which would
                // thin the string or cut it), and its ends stay where they were put
                if (n.Pair != 0) continue;
                // level ground: the pool may take it
                Vector3 face = n.Lift > 0.005f && n.Nd.sqrMagnitude > 0.1f ? n.Nd : n.N;      // on a heap: as that lies
                n.Level = face.y > 0.72f ? n.Level + dt : 0f;
                // goo that has lain still a while is looked at every 4th step on screen
                bool nap = Lod && n.StuckT > 2f && ((i + _stepNo) & 3) != 0;
                if (OnLand != null && n.Rain == 0 && p[(int)Pm.PoolOn] > 0.5f && face.y > 0.72f && n.StuckT > 0.03f && !nap)
                {
                    // a string lies as it fell until it has lain level long enough, or where goo comes down on a pile. What
                    // has been lying is not a pool because what it lies on turns that way for a moment
                    bool fresh = n.StuckT < 0.5f;
                    if ((n.Level > p[(int)Pm.MeltTime] && (n.R > 0.85f * p[(int)Pm.Thickness] || n.Deg == 0)) || ((fresh || n.Level > 1.5f) && Piled(i)))
                    {
                        OnLand(i);
                        if (N[i].St != Ns.Stuck) continue;
                    }
                }

                // the heap it stood on has spread, or was never that high: it comes down with it (0.20.2)
                if (n.Lift > 0.01f && Pool != null && (n.Sinks || ((i + _stepNo) & 3) == 0))
                {
                    float under = Mathf.Max(0.85f * Pool.HeightAt(n.P - Rise(ref n), n.N, out _, out _), Mathf.Min(0.004f, 0.35f * n.R));
                    if (n.Lift < under + (n.Sinks ? 0.002f : 0.01f)) n.Sinks = false;
                    else
                    {
                        n.Sinks = true;
                        Vector3 foot = n.P - Rise(ref n);
                        n.Lift -= Mathf.Min(1.5f, 8f * (n.Lift - under)) * dt;
                        n.P = foot + Rise(ref n);
                        n.O = n.P;
                    }
                }
                else n.Sinks = false;

                // a bit too short to be a string gathers into one drop
                if (n.Back <= 0f && n.Deg == 1 && !n.Paint && n.StuckT > 1.2f && Bit(i, 4f * p[(int)Pm.Thickness])) n.Back = 1f;
                if (n.Back > 0f)
                {
                    n.Back -= dt;
                    if (Deg1(i) && DrawIn(i, p, dt)) continue;
                }
                float heft = Heft(i, p);
                float runny = p[(int)Pm.Runny];
                float hold = (0.9f + 0.9f * p[(int)Pm.Grip]) * (1f - 0.5f * runny);
                if (n.Deg == 0 && !n.Paint && n.StuckT > 0.6f)
                {
                    // nothing holds it back: a drop on its own runs down sooner, and into what it meets
                    if (!nap && Meet(i)) continue;
                    if (face.y < 0.5f) hold = Mathf.Min(hold, Mathf.Max(0.25f, 0.8f * heft));
                }
                if (heft <= hold) continue;

                Vector3 g = Vector3.down - face * Vector3.Dot(Vector3.down, face);
                float over = -face.y;                                   // 1 = hanging straight under something
                if (over > 0.25f && heft > hold * p[(int)Pm.DripSize] * (1.15f - 0.35f * over))
                {
                    // lets go and hangs from its trail
                    n.StuckT = 0f;
                    Release(i);
                    N[i].Hang = 0.5f;
                    N[i].P += N[i].N * 0.0015f + Vector3.down * 0.001f;
                    N[i].O = N[i].P;
                    // it leaves a little of itself behind to hang from; runny goo just drips
                    if (runny <= 0.5f) Anchor(i, p);
                    continue;
                }
                Feed(i, p);
                float speed = p[(int)Pm.Slide] * 0.035f * (heft - hold) * Mathf.Max(0.15f, p[(int)Pm.Gravity] / 6f);
                speed = Mathf.Min(speed, 0.25f);
                // from its foot, and on the mesh it is on as long as there is any: not to the next layer and back
                // what creeps is looked after less often
                int every = speed < 0.002f ? 4 : speed < 0.006f ? 2 : 1;
                if ((i + _stepNo) % every != 0) continue;
                Vector3 way = g * (speed * dt * every);
                Vector3 to = n.P - Rise(ref n) + way, gone = n.P + way;
                GooHit hit;
                if (Skin.ClosestOn(n.Surf, to, 0.012f, n.N, out hit, way.magnitude + 1e-4f) || Skin.Closest(to, 0.014f, 0.014f, out hit, n.Em))
                {
                    Vector3 was = n.P;
                    // where it lay: a streak may be left there
                    int lastSurf = n.Surf; Anchor lastAt = n.At; Vector3 lastN = n.N, lastFoot = n.P - Rise(ref n);
                    n.Surf = hit.Surf; n.At = hit.At; n.N = hit.Normal;
                    n.Lift = Mathf.MoveTowards(n.Lift, Mathf.Min(0.004f, 0.35f * n.R), 0.02f * dt * every);
                    n.P = hit.Point + Rise(ref n);
                    n.O = n.P;
                    bool jumped = Jump(n.P - was, way);
                    if (jumped) Moved(ref n, gone);
                    if (p[(int)Pm.Smear] > 0f && !n.Paint)
                    {
                        if (jumped) n.Trail = 0f;
                        else
                        {
                            n.Trail += (n.P - was).magnitude;
                            float w = 1.3f * n.R, gap = 0.8f * w;
                            if (n.Trail >= gap)
                            {
                                n.Trail = 0f;
                                // last: it may make N longer, and n would be left pointing into the old one
                                LeaveStreak(i, lastFoot, lastN, lastSurf, lastAt, w, gap, p);
                            }
                        }
                    }
                }
                // nothing near at all, not just out of step with it for a moment
                else if (n.Surf >= 0 && Vector3.Dot(g, g) > 0.01f && Skin.AnyReady && Skin.Meshes[n.Surf].Ready && !Skin.Closest(n.P, 0.04f, 0.04f, out hit, n.Em))
                {
                    // ran off an edge
                    Release(i);
                    N[i].Hang = 0.2f;
                }
            }
        }

        /// <summary>
        /// A running drop leaves a streak where it lay, `gap` behind the last one, and loses what the streak holds: a film
        /// 0.3 mm thick at Smear 1. So it gets smaller as it runs, until it is too light to run.
        /// </summary>
        private void LeaveStreak(int i, Vector3 foot, Vector3 nrm, int surf, Anchor at, float w, float gap, float[] p)
        {
            float take = p[(int)Pm.Smear] * (2f * w) * gap * 0.0003f;
            take = Mathf.Min(take, 0.5f * N[i].Vol);
            int m = NewStreak(foot, nrm, surf, at, 0.5f * w, take, N[i].Em, p[(int)Pm.StreakLife], false);
            if (m < 0) return;
            N[i].Vol -= take;
            N[m].Fade = N[i].Fade; N[m].Out = N[i].Out; N[m].OwnCol = N[i].OwnCol; N[m].Col = N[i].Col;
        }

        /// <summary>Is the string this end belongs to only two or three blobs, all lying, and shorter than that?</summary>
        private bool Bit(int i, float most)
        {
            int at = i, from = -1;
            float len = 0f;
            for (int k = 0; k < 3; k++)
            {
                int go = -1, n = 0;
                for (int e = AdjHead[at]; e >= 0; e = AdjNext[e])
                {
                    int l = e >> 1;
                    if (!L[l].Alive || (L[l].A != at && L[l].B != at)) continue;
                    int o = L[l].A == at ? L[l].B : L[l].A;
                    if (o == from) continue;
                    n++;
                    go = o;
                }
                if (n == 0) return len < most;
                if (n > 1 || N[go].St != Ns.Stuck) return false;
                len += (N[go].P - N[at].P).magnitude;
                from = at;
                at = go;
            }
            return false;
        }

        /// <summary>Joins a blob that was just laid on something to the two nearest ones beside it.</summary>
        public void Tie2(int m, float reach)
        {
            var pm = ParamsOf(N[m].Em);
            if (pm != null && pm[(int)Pm.Runny] > 0.5f) return;
            for (int k = 0, first = -1; k < 2; k++)
            {
                int best = -1;
                float bd = reach * reach;
                for (int j = 0; j < NCount; j++)
                {
                    if (j == m || j == first || N[j].St != Ns.Stuck || N[j].Streak || N[j].Keep || N[j].Em != N[m].Em || N[j].Surf != N[m].Surf || N[j].Out != N[m].Out) continue;
                    float d = (N[j].P - N[m].P).sqrMagnitude;
                    if (d < bd) { bd = d; best = j; }
                }
                if (best < 0) return;
                NewLink(m, best, Mathf.Sqrt(bd), k > 0);
                first = best;
            }
        }

        private bool Deg1(int i) => N[i].Deg == 1 && !N[i].Paint;

        /// <summary>
        /// A head that runs down leaves goo behind in the string above it: it stays one string with it, and gets
        /// lighter and slower, instead of going off as a drop of its own.
        /// </summary>
        private void Feed(int i, float[] p)
        {
            float r0 = p[(int)Pm.Thickness], thread = 3.14159f * 0.2f * r0 * r0;
            for (int e = AdjHead[i]; e >= 0; e = AdjNext[e])
            {
                int l = e >> 1;
                if (!L[l].Alive || (L[l].A != i && L[l].B != i)) continue;
                int o = L[l].A == i ? L[l].B : L[l].A;
                if (N[o].St != Ns.Stuck || N[o].Em != N[i].Em) continue;
                float want = thread * Mathf.Max(0.004f, N[o].Half), lack = want - N[o].Vol;
                if (lack <= 0f) continue;
                float give = Mathf.Min(lack * 0.15f, 0.02f * N[i].Vol);
                N[o].Vol += give;
                N[i].Vol -= give;
            }
        }

        /// <summary>A torn end creeps back to the blob it still hangs on and goes into it. True when it is gone.</summary>
        private bool DrawIn(int i, float[] p, float dt)
        {
            int o = -1, by = -1;
            for (int e = AdjHead[i]; e >= 0; e = AdjNext[e])
            {
                int l = e >> 1;
                if (!L[l].Alive || (L[l].A != i && L[l].B != i)) continue;
                o = L[l].A == i ? L[l].B : L[l].A;
                by = l;
                break;
            }
            if (o < 0 || N[o].St != Ns.Stuck || N[o].Em != N[i].Em || N[o].Out != N[i].Out) return false;
            Vector3 d = N[o].P - N[i].P;
            float len = d.magnitude, go = 0.04f * dt;
            if (len < 0.6f * p[(int)Pm.Thickness] + go)
            {
                N[o].Vol += N[i].Vol;
                N[o].Back = Mathf.Max(N[o].Back, N[i].Back);
                KillLink(by);
                KillNode(i);
                return true;
            }
            GooHit hit;
            Vector3 gone = N[i].P + d * (go / len);
            if (!Skin.ClosestOn(N[i].Surf, gone - Rise(ref N[i]), 0.012f, N[i].N, out hit) && !Skin.Closest(gone, 0.014f, 0.014f, out hit, N[i].Em)) return false;
            Vector3 was = N[i].P;
            N[i].Surf = hit.Surf; N[i].At = hit.At; N[i].N = hit.Normal;
            N[i].P = hit.Point + Rise(ref N[i]);
            N[i].O = N[i].P;
            if (Jump(N[i].P - was, gone - was)) Moved(ref N[i], gone);
            L[by].Rest = (N[o].P - N[i].P).magnitude;
            return false;
        }

        /// <summary>A drop on its own that touches other goo goes into it. True when it is gone.</summary>
        private bool Meet(int i)
        {
            float reach = 0.7f * N[i].R;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    for (int j = _lieHead[LieHash(N[i].P + new Vector3(x * LieCell, 0f, z * LieCell))]; j >= 0; j = _lieNext[j])
                    {
                        if (j == i || N[j].St != Ns.Stuck || N[j].Em != N[i].Em || N[j].Paint || N[j].Out != N[i].Out || N[j].Surf != N[i].Surf) continue;
                        float r = reach + 0.7f * N[j].R;
                        if ((N[j].P - N[i].P).sqrMagnitude > r * r) continue;
                        N[j].Vol += N[i].Vol;
                        KillNode(i);
                        return true;
                    }
            return false;
        }

        // blobs lying on something, by place: to tell a pile from a string
        private const int LieBuckets = 1 << 11;
        private readonly int[] _lieHead = new int[LieBuckets];
        private int[] _lieNext = new int[512];
        private const float LieCell = 0.016f;

        private static int LieHash(Vector3 p)
        {
            unchecked { return ((Mathf.FloorToInt(p.x / LieCell) * 73856093) ^ (Mathf.FloorToInt(p.z / LieCell) * 83492791)) & (LieBuckets - 1); }
        }

        private void Lying()
        {
            if (_lieNext.Length < N.Length) _lieNext = new int[N.Length];
            for (int b = 0; b < LieBuckets; b++) _lieHead[b] = -1;
            for (int i = 0; i < NCount; i++)
            {
                if (N[i].St != Ns.Stuck || N[i].Streak || N[i].Keep) continue;
                int h = LieHash(N[i].P);
                _lieNext[i] = _lieHead[h];
                _lieHead[h] = i;
            }
        }

        /// <summary>Does it lie on a heap, or on three or more others that are not its neighbours in a string?</summary>
        private bool Piled(int i)
        {
            Vector3 foot = N[i].P - Rise(ref N[i]);
            if (Pool != null && Pool.Alive > 0 && Pool.HeightAt(foot, N[i].N, out _, out _, 0.007f) > 0.007f) return true;
            float reach = 1.1f * Mathf.Max(N[i].R, 0.5f * ParamsOf(N[i].Em)[(int)Pm.Thickness]);
            int n = 0;
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                for (int j = _lieHead[LieHash(foot + new Vector3(x * LieCell, 0f, z * LieCell))]; j >= 0; j = _lieNext[j])
                {
                    if (j == i || N[j].St != Ns.Stuck || (N[j].P - N[i].P).sqrMagnitude > reach * reach) continue;
                    if (Joined(i, j)) continue;
                    if (++n >= 3) return true;
                }
            return false;
        }

        /// <summary>A light blob left where a heavy one let go, so it hangs instead of falling.</summary>
        private void Anchor(int i, float[] p)
        {
            for (int e = AdjHead[i]; e >= 0; e = AdjNext[e])
            {
                if (!L[e >> 1].Alive) continue;
                int o = OtherEnd(e);
                if (N[o].St == Ns.Stuck && (N[o].P - N[i].P).magnitude < 0.02f) return;
            }
            GooHit hit;
            if (!Skin.Closest(N[i].P, 0.012f, 0.012f, out hit, N[i].Em)) return;
            float take = N[i].Vol * 0.12f;
            int m = NewNode(N[i].P, Vector3.zero, take, N[i].Em, N[i].Life);
            if (m < 0) return;
            N[i].Vol -= take;
            Like(m, i);
            N[m].Webbed = true;
            N[m].R = 0.4f * N[i].R;
            Stick(m, ref hit);
            NewLink(m, i, 0.002f);
        }

        /// <summary>Side arms and cross links where a blob lands: the loops between them are the holes of the web.</summary>
        private void Web(int i, float[] p)
        {
            float web = p[(int)Pm.Web];
            if (web <= 0f) return;
            Vector3 n = N[i].N;
            float reach = p[(int)Pm.WebReach];
            float r0 = p[(int)Pm.Thickness];
            if (N[i].R < 0.35f * r0) return;
            float cells = p[(int)Pm.WebCells];
            if (cells > 0f && N[i].R > 0.5f * r0 && Rnd() < 0.3f * cells) Cells(i, p, n, reach, r0);

            if (Rnd() < (N[i].Deg >= 2 ? 0.16f : 0.5f) * web)
            {
                int arms = 1 + (Rnd() < 0.5f * web ? 1 : 0) + (Rnd() < 0.25f * web ? 1 : 0);
                for (int a = 0; a < arms; a++)
                {
                    Vector3 d = RndDir();
                    d -= n * Vector3.Dot(d, n);
                    d += Vector3.down * 0.35f - n * Vector3.Dot(Vector3.down * 0.35f, n);
                    if (d.sqrMagnitude < 0.01f) continue;
                    d.Normalize();
                    float len = reach * (0.35f + 0.65f * Rnd());
                    int prev = i;
                    int bits = Mathf.Max(1, Mathf.RoundToInt(len / Mathf.Max(0.006f, 1.6f * r0)));
                    Vector3 at = N[i].P;
                    float give = N[i].Vol * 0.22f / bits;
                    for (int b = 0; b < bits; b++)
                    {
                        at += d * (len / bits);
                        d = (d + (RndDir() - n * 0.2f) * 0.25f).normalized;
                        GooHit hit;
                        if (!Skin.Closest(at, 0.012f, 0.012f, out hit, N[i].Em)) break;
                        int m = NewNode(hit.Point, Vector3.zero, give * (b == bits - 1 ? 1.5f : 0.75f), N[i].Em, N[i].Life);
                        if (m < 0) return;
                        N[i].Vol = Mathf.Max(1e-11f, N[i].Vol - give);
                        Like(m, i);
                        N[m].Webbed = true;
                        N[m].R = 0.5f * r0;
                        Stick(m, ref hit);
                        NewLink(prev, m, len / bits, true);
                        prev = m;
                        at = hit.Point;
                        d -= hit.Normal * Vector3.Dot(d, hit.Normal);
                    }
                }
            }

            // a cross link to something near that is not already joined to it; to another surface it is a bridge
            float far = reach * 0.9f;
            float bridge = p[(int)Pm.Bridge];
            int best = -1;
            float bd = far * far;
            for (int j = 0; j < NCount; j++)
            {
                if (j == i || N[j].St != Ns.Stuck || N[j].Em != N[i].Em || N[j].Keep) continue;
                float d2 = (N[j].P - N[i].P).sqrMagnitude;
                if (d2 < bd && d2 > 4f * r0 * r0)
                {
                    bool other = N[j].Surf != N[i].Surf;
                    if (Rnd() > (other ? bridge : 0.5f * web)) continue;
                    if (Joined(i, j)) continue;
                    bd = d2; best = j;
                }
            }
            if (best >= 0) NewLink(i, best, Mathf.Sqrt(bd), true);
        }

        private readonly int[] _spoke = new int[8], _knee = new int[8];

        /// <summary>
        /// A patch of rounded holes: spokes from the blob outwards, each joined to the next by a bow. Thick where they
        /// meet, thin between; a drip may hang from a corner.
        /// </summary>
        private void Cells(int i, float[] p, Vector3 n, float reach, float r0)
        {
            int k = 4 + (int)(Rnd() * 2.99f);
            Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(n, t1);
            float give = 0.5f * N[i].Vol / (k * 4f), turn = Rnd() * 6.2832f, big = reach * (0.55f + 0.6f * Rnd());
            Vector3 at = N[i].P;
            // now and then one side stays open
            int open = Rnd() < 0.5f ? (int)(Rnd() * k) : -1;
            for (int a = 0; a < k; a++)
            {
                float ang = turn + (a + 0.45f * (Rnd() - 0.5f)) * 6.2832f / k, len = big * (0.6f + 0.6f * Rnd());
                Vector3 d = t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang);
                // it has run down a little
                d += 0.25f * (Vector3.down - n * Vector3.Dot(Vector3.down, n));
                _spoke[a] = Along(i, at + d * (0.5f * len), give * 0.8f, 0.5f * r0);
                _knee[a] = _spoke[a] < 0 ? -1 : Along(i, at + d * len, give * 1.6f, 0.6f * r0);
                if (_spoke[a] < 0) continue;
                NewLink(i, _spoke[a], (N[_spoke[a]].P - at).magnitude, true);
                if (_knee[a] >= 0) NewLink(_spoke[a], _knee[a], (N[_knee[a]].P - N[_spoke[a]].P).magnitude, true);
            }
            for (int a = 0; a < k; a++)
            {
                int b = (a + 1) % k;
                if (a == open || _knee[a] < 0 || _knee[b] < 0) continue;
                // the bow goes outwards: that makes the hole round
                Vector3 mid = 0.5f * (N[_knee[a]].P + N[_knee[b]].P), bow = mid - at;
                int m = Along(i, at + bow * (1.15f + 0.25f * Rnd()), give * 0.7f, 0.45f * r0);
                if (m < 0) continue;
                NewLink(_knee[a], m, (N[m].P - N[_knee[a]].P).magnitude, true);
                NewLink(m, _knee[b], (N[m].P - N[_knee[b]].P).magnitude, true);
            }
        }

        /// <summary>A bit of blob i laid on the surface near `at`; -1 = there is none.</summary>
        private int Along(int i, Vector3 at, float vol, float r)
        {
            GooHit hit;
            if (!Skin.Closest(at, 0.016f, 0.016f, out hit, N[i].Em)) return -1;
            int m = NewNode(hit.Point, Vector3.zero, vol, N[i].Em, N[i].Life);
            if (m < 0) return -1;
            N[i].Vol = Mathf.Max(1e-11f, N[i].Vol - vol);
            Like(m, i);
            N[m].Webbed = true;
            N[m].R = r;
            Stick(m, ref hit);
            return m;
        }

        private bool Joined(int a, int b)
        {
            for (int e = AdjHead[a]; e >= 0; e = AdjNext[e])
                if (L[e >> 1].Alive && (L[e >> 1].A == b || L[e >> 1].B == b)) return true;
            return false;
        }

        // ------------------------------------------------------------------ age, bubbles

        private float _agesDt;
        private System.Action<int, int> _agesOwn;

        /// <summary>What each blob does on its own as time goes by: on worker threads (it touches no other blob).</summary>
        private void AgesOwn(int from, int to)
        {
            float dt = _agesDt;
            for (int i = from; i < to; i++)
            {
                ref Node n = ref N[i];
                if (n.St == Ns.Dead) continue;
                n.Age += dt;
                n.Lay = Mathf.MoveTowards(n.Lay, n.St == Ns.Stuck ? 1f : 0f, dt / 0.15f);
                if (n.Off.sqrMagnitude > 1e-10f) n.Off *= 0.8f; else n.Off = Vector3.zero;
                if (n.St == Ns.Stuck)
                {
                    Vector3 rise = Rise(ref n);
                    n.Nd = n.Nd.sqrMagnitude < 0.1f ? n.N : Vector3.Lerp(n.Nd, n.N, n.Lift > 0.005f ? 0.04f : 0.2f).normalized;
                    if (n.Lift > 0.004f) { n.P += Rise(ref n) - rise; n.O = n.P; }
                }
                n.Rd = n.Rd <= 0f ? n.R : n.Rd + (n.R - n.Rd) * 0.2f;
            }
        }

        private void Ages(float dt)
        {
            _agesDt = dt;
            ParallelFor.Run(NCount, _agesOwn ?? (_agesOwn = AgesOwn), 256);
            // what goes and what bubbles: in order, one after the other (the shared dice)
            for (int i = 0; i < NCount; i++)
            {
                ref Node n = ref N[i];
                if (n.St == Ns.Dead) continue;
                var p = ParamsOf(n.Em);
                // a FADE BURST's goo: gone over its source's Fade time once it has flown its time
                if (n.FadeAt > 0f && n.Age >= n.FadeAt)
                {
                    float rate = 1f / Mathf.Max(0.05f, n.FadeFor > 0f ? n.FadeFor : p[(int)Pm.FadeTime]);
                    if (n.Out < rate) n.Out = rate;
                }
                if (n.Out > 0f)
                {
                    n.Fade -= n.Out * dt;
                    if (n.Fade <= 0f) { KillNode(i); continue; }
                }
                if (!n.Paint && n.Life > 0f && n.Age > n.Life)
                {
                    n.Fade -= dt * 0.8f;
                    if (n.Fade <= 0f) { KillNode(i); continue; }
                }
                if (n.P.y < -20f || float.IsNaN(n.P.x)) { KillNode(i); continue; }
                // a loose droplet far from everything, long in the air. A blob that an old two-point string was
                // divided into in this step is as old as the string, and its links are not counted yet: that is no droplet (0.19.2)
                if (n.St == Ns.Free && n.Deg == 0 && n.Age > 6f && (n.Pair == 0 || n.Uid <= _uidBefore)) { KillNode(i); continue; }
                if (n.Streak || n.Keep) continue;

                float bub = p[(int)Pm.Bubbles];
                if (n.BubMax <= 0f)
                {
                    if (bub > 0f && n.R > 0.75f * p[(int)Pm.Thickness] && Rnd() < bub * 0.22f * dt * (n.Age < 2f ? 2.5f : 1f))
                    {
                        n.BubMax = n.R * (0.45f + 0.55f * Rnd()) * p[(int)Pm.BubbleSize];
                        n.BubT = 0f;
                    }
                }
                else
                {
                    n.BubT += dt / Mathf.Max(0.1f, p[(int)Pm.PopTime]);
                    n.Bub = n.BubMax * Mathf.Clamp01(n.BubT * 1.6f);
                    if (n.BubT >= 1f) { n.BubMax = 0f; n.Bub = 0f; }
                }
            }
        }
    }
}
