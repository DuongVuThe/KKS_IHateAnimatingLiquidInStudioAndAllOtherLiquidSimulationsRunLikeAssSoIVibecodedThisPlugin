// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// A two-point string: one to six strings between two places on what goo lands on (two lips, two fingers). Each
    /// snaps when its ends are further apart than Snaps at, thinning as it is drawn out; its halves pull back into beads
    /// at the ends. When the two places come closer than Forms at, new strings form in their place.
    /// </summary>
    internal class GooPair
    {
        public const int Most = 6;

        public int Id;
        public string Name = "";
        public Emitter Em;
        public bool On = true;
        public int Strings = 3;
        public float SnapsAt = 0.05f, FormsAt = 0.01f;     // m
        public float Thick = 0.5f;                          // times the source's thickness
        public float Spread = 0.012f;                       // m: how wide the row of strings is
        public float Laid = -1f;                            // the strings and spread their ends were put for
        public bool Through;                                // the strings pass through what goo lands on (0.8.1)
        // 0.19.0, without physics: a string is a curve between its two ends instead of being simulated
        public bool Still;
        public float Bend = 0.1f;                           // how far its middle hangs, times the way between its ends
        public float Swing;                                 // how much of the trailing behind a moving body shows, 0 to 1
        /// <summary>Each string: how far it has come into its shape (0 to 1), its middle on its spring, and how it moves.</summary>
        public readonly float[] Ease = new float[Most];
        public readonly Vector3[] Mid = new Vector3[Most], MidAt = new Vector3[Most], MidV = new Vector3[Most];
        public readonly Vector3[] LastA = new Vector3[Most], LastB = new Vector3[Most];
        public readonly bool[] Placed = new bool[Most];     // LastA and LastB hold

        /// <summary>Where the two places are: where they were clicked (moved only onto a mesh swapped for another).</summary>
        public readonly GooHit[] End = new GooHit[2];
        /// <summary>
        /// Where each string's end lies, [side, string]: put once around End when the strings are laid out, and its end
        /// blob is kept exactly there (0.8.1: an end that came loose fell and stuck lower down, and stayed there).
        /// </summary>
        public readonly GooHit[,] Fix = new GooHit[2, Most];
        public readonly bool[,] Fixed = new bool[2, Most];
        /// <summary>Each string's two end blobs; -1 = none (yet).</summary>
        public readonly int[] A = new int[Most], B = new int[Most];

        public int Snaps;           // strings that snapped so far
        public float LastSnap;      // how far apart their ends were when one last snapped, m
        public float Dist = -1f;    // between the ends now, m (-1: not there)
        public int Joined;          // strings joined now
        public bool JoinAll;        // every string joins now if its ends are near enough to hold (just made, or Join now)
        public bool SnapAll;        // every string snaps now (Snap now)

        public GooPair()
        {
            for (int s = 0; s < Most; s++) A[s] = B[s] = -1;
            End[0].Surf = End[1].Surf = -1;
            for (int s = 0; s < Most; s++) Fix[0, s].Surf = Fix[1, s].Surf = Fix[0, s].Plane = Fix[1, s].Plane = -1;
            End[0].Plane = End[1].Plane = -1;
        }

        /// <summary>What the blobs of string s carry (Node.Pair) and its tie: never 0.</summary>
        public int Key(int s) => Id * 8 + s + 1;
        public static int IdOf(int key) => (key - 1) / 8;

        /// <summary>The same number between 0 and 1 for this string every time.</summary>
        public float Rand(int s, int k)
        {
            unchecked
            {
                uint h = (uint)(Id * 73856093) ^ (uint)(s * 19349663) ^ (uint)(k * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFF) / 65535f;
            }
        }

        /// <summary>
        /// Each string snaps at its own length, so they go one after another: spread evenly over 0.8 to 1.2 of Snaps at
        /// (a golden-ratio walk from a start of its own: neighbours never snap together).
        /// </summary>
        public float SnapOf(int s)
        {
            if (Mathf.Clamp(Strings, 1, Most) < 2) return SnapsAt;
            float f = Rand(0, 1) + s * 0.618034f;
            return SnapsAt * (0.8f + 0.4f * (f - Mathf.Floor(f)));
        }

        /// <summary>Thinner and fatter strings: 0.65 to 1 of the pair's thickness.</summary>
        public float ThickOf(int s, float th) => th * (s == 0 ? 1f : 0.65f + 0.35f * Rand(s, 2));
    }

    /// <summary>The two-point strings of the scene.</summary>
    internal class PairSet
    {
        public readonly List<GooPair> List = new List<GooPair>();
        public int NextId = 1;
        public int Formed;              // strings formed so far, for the tests
        public int Loosed;              // blobs that dropped off a string and became ordinary goo, for the tests
        public readonly List<string> SnapLog = new List<string>();   // "pair/string at cm", for the tests (the last 64)
        private int _sweep;

        public GooPair ById(int id)
        {
            for (int i = 0; i < List.Count; i++) if (List[i].Id == id) return List[i];
            return null;
        }

        public List<GooPair> Of(Emitter e)
        {
            var l = new List<GooPair>();
            foreach (var p in List) if (p.Em == e) l.Add(p);
            return l;
        }

        public GooPair Make(Emitter e, GooHit a, GooHit b)
        {
            var p = new GooPair { Id = NextId++, Em = e, JoinAll = true };
            p.Name = "Pair " + p.Id;
            p.End[0] = a; p.End[1] = b;
            // put on while the two touch (a closed mouth): they join again whenever they come back as close
            p.FormsAt = Mathf.Min(Mathf.Max(p.FormsAt, 1.25f * Vector3.Distance(a.Point, b.Point)), 0.75f * p.SnapsAt);
            List.Add(p);
            return p;
        }

        public void Remove(GooSystem sys, GooPair p)
        {
            for (int s = 0; s < GooPair.Most; s++) Kill(sys.Strands, p.Key(s), true);
            List.Remove(p);
        }

        /// <summary>A source is removed: its pairs go with it, and their goo.</summary>
        public void EmitterGone(GooSystem sys, Emitter e)
        {
            for (int i = List.Count - 1; i >= 0; i--) if (List[i].Em == e) Remove(sys, List[i]);
        }

        public void Clear()
        {
            List.Clear();
            NextId = 1;
        }

        /// <summary>
        /// CLEAR ALL with painted goo: every pair goes. Their goo is already cleared, or fading with the rest: what is
        /// left of it becomes ordinary goo, so it fades out as that does.
        /// </summary>
        public void RemoveAll(GooSystem sys)
        {
            var S = sys.Strands;
            foreach (var p in List)
                for (int s = 0; s < GooPair.Most; s++) S.CutTie(p.Key(s));
            for (int i = 0; i < S.NCount; i++)
            {
                if (S.N[i].St == Ns.Dead || S.N[i].Pair == 0 || ById(GooPair.IdOf(S.N[i].Pair)) == null) continue;
                S.N[i].Pair = 0;
                S.N[i].Pin = false;
            }
            List.Clear();
        }

        /// <summary>The blobs of one string; its two ends too, or not.</summary>
        private static void Kill(StrandSolver S, int key, bool ends)
        {
            for (int i = 0; i < S.NCount; i++)
                if (S.N[i].St != Ns.Dead && S.N[i].Pair == key && (ends || !S.N[i].Pin)) S.KillNode(i);
        }

        private static bool Usable(GooSystem sys, GooPair p) => p.Em != null && p.Em.Index >= 0 && p.Em.Index < sys.Emitters.Count && sys.Emitters[p.Em.Index] == p.Em;

        /// <summary>Once each step, before it.</summary>
        public void Step(GooSystem sys)
        {
            var S = sys.Strands;
            if (S.Pose == null) S.Pose = dt => Pose(S, dt);
            foreach (var kv in S.Snapped)
            {
                var p = ById(GooPair.IdOf(kv.Key));
                if (p == null) continue;
                // a string taken away (fewer strings, erased, a scene torn down) did not snap
                if (kv.Value != 0f) p.Snaps++;
                if (kv.Value > 0f) p.LastSnap = kv.Value;
                if (SnapLog.Count >= 64) SnapLog.RemoveAt(0);
                SnapLog.Add(p.Id + "/" + ((kv.Key - 1) % 8) + (kv.Value > 0f ? " at " + (kv.Value * 100f).ToString("F2") + " cm (wants " + (p.SnapOf((kv.Key - 1) % 8) * 100f).ToString("F2") + ")" : kv.Value < 0f ? " cut" : " broke"));
            }
            S.Snapped.Clear();
            S.PairsOn = List.Count > 0;
            ++_sweep;
            if (List.Count == 0)
            {
                // what a removed pair or a scene left behind
                if (_sweep % 60 == 0) Sweep(sys);
                return;
            }
            bool through = false;
            for (int i = 0; i < List.Count; i++)
            {
                if (!Usable(sys, List[i])) continue;
                One(sys, List[i]);
                through |= List[i].Through || List[i].Still;
            }
            if (through) Through(S);
            if (_sweep % 10 == 0) Sweep(sys);
        }

        /// <summary>
        /// The strings of pairs that pass through surfaces never stick: their blobs that lie on something let go, the
        /// others do not look for anything to land on (the ends stay where they are).
        /// </summary>
        private void Through(StrandSolver S)
        {
            _thru.Clear();
            foreach (var p in List) if (p.Through || p.Still) _thru.Add(p.Id);
            for (int i = 0; i < S.NCount; i++)
            {
                if (S.N[i].Pair == 0 || S.N[i].Pin || S.N[i].St == Ns.Dead || S.N[i].St == Ns.Held || !_thru.Contains(GooPair.IdOf(S.N[i].Pair))) continue;
                if (S.N[i].St == Ns.Stuck) S.Loosen(i);
                S.N[i].Ignore = Mathf.Max(S.N[i].Ignore, 1.5f * StrandSolver.Step);
            }
        }

        private readonly HashSet<int> _thru = new HashSet<int>();

        /// <summary>A mesh was swapped for another (BubbleBody): each place on it goes onto the new one, near where it was.</summary>
        public void Refit(StrandSolver S, int surf)
        {
            foreach (var p in List)
                for (int side = 0; side < 2; side++)
                {
                    Refit(S, surf, ref p.End[side]);
                    for (int s = 0; s < GooPair.Most; s++) if (p.Fixed[side, s]) Refit(S, surf, ref p.Fix[side, s]);
                }
        }

        private static void Refit(StrandSolver S, int surf, ref GooHit h)
        {
            if (h.Surf != surf) return;
            if (S.Skin.Carry(surf, ref h.At)) return;
            GooHit q;
            if (S.Skin.ClosestOn(h.Surf, h.Point, 0.015f, h.Normal, out q)) { q.Plane = h.Plane; h = q; }
        }

        private void One(GooSystem sys, GooPair p)
        {
            var S = sys.Strands;
            int n = Mathf.Clamp(p.Strings, 1, GooPair.Most);
            // another count or spread: every end goes where it belongs now, and the strings join again if they can
            float laid = n * 1000f + p.Spread;
            if (p.Laid >= 0f && Mathf.Abs(laid - p.Laid) > 1e-5f)
            {
                for (int s = 0; s < GooPair.Most; s++) { Kill(S, p.Key(s), true); p.A[s] = p.B[s] = -1; p.Fixed[0, s] = p.Fixed[1, s] = false; }
                p.JoinAll = true;
            }
            p.Laid = laid;
            // strings no longer wanted
            for (int s = n; s < GooPair.Most; s++)
                if (p.A[s] >= 0 || p.B[s] >= 0) { Kill(S, p.Key(s), true); p.A[s] = p.B[s] = -1; p.Fixed[0, s] = p.Fixed[1, s] = false; }
            float th = Mathf.Max(0.0003f, p.Em[Pm.Thickness] * p.Thick);
            for (int s = 0; s < n; s++)
            {
                p.A[s] = EndOf(sys, p, 0, s, th);
                p.B[s] = EndOf(sys, p, 1, s, th);
            }
            Track(S, ref p.End[0]);
            Track(S, ref p.End[1]);
            p.Dist = p.A[0] >= 0 && p.B[0] >= 0 ? Vector3.Distance(S.N[p.A[0]].P, S.N[p.B[0]].P) : -1f;
            // a string that formed this near would snap again at once
            float forms = Mathf.Min(p.FormsAt, 0.75f * p.SnapsAt);
            bool formed = false;
            int joined = 0;
            for (int s = 0; s < n; s++)
            {
                int key = p.Key(s);
                // Snaps at as it is now (a Timeline key may change it while the string is there)
                bool tied = S.SetTieMost(key, p.SnapOf(s));
                if (tied && (!p.On || p.SnapAll)) { S.CutTie(key); tied = false; }
                if (tied) { joined++; continue; }
                // one new string a step: six do not all pop up in the same picture
                if (formed || !p.On || p.A[s] < 0 || p.B[s] < 0) continue;
                // the two places, as the window shows them: not this string's own ends, which are spread a little
                float d = Vector3.Distance(S.N[p.A[s]].P, S.N[p.B[s]].P), most = p.SnapOf(s);
                if (((p.Dist >= 0f && p.Dist < forms) || (p.JoinAll && d < 0.9f * most)) && d < 0.9f * most && Form(sys, p, s, p.ThickOf(s, th), most)) { formed = true; joined++; }
            }
            p.SnapAll = false;
            // until every string that could join has joined
            if (!formed) p.JoinAll = false;
            p.Joined = joined;
        }

        /// <summary>
        /// One end blob of a string, exactly where that end was put: the one it has (kept there), or a new one there.
        /// One that came loose or lies anywhere else is taken away and put back.
        /// </summary>
        private static int EndOf(GooSystem sys, GooPair p, int side, int s, float th)
        {
            var S = sys.Strands;
            int i = side == 0 ? p.A[s] : p.B[s], key = p.Key(s);
            bool live = i >= 0 && i < S.NCount && S.N[i].St != Ns.Dead && S.N[i].Pin && S.N[i].Pair == key;
            if (!p.Fixed[side, s])
            {
                GooHit f;
                // a scene from 0.8.0 (no places saved): where its end blob lies
                if (live && S.N[i].St == Ns.Stuck) { f = default(GooHit); f.Surf = S.N[i].Surf; f.Plane = -1; f.At = S.N[i].At; f.Normal = S.N[i].N; f.Point = S.N[i].P - StrandSolver.Rise(ref S.N[i]); }
                else if (!Spot(S, p, side, s, th, out f)) return live && S.N[i].St == Ns.Stuck ? i : -1;
                p.Fix[side, s] = f;
                p.Fixed[side, s] = true;
            }
            if (live)
            {
                ref Node n = ref S.N[i];
                var fix = p.Fix[side, s];
                if (n.St == Ns.Stuck && n.Surf == fix.Surf)
                {
                    // on its mesh: always at its own place there (the mesh moves it, nothing else does)
                    if (fix.Surf >= 0) { n.At = fix.At; return i; }
                    if ((n.P - StrandSolver.Rise(ref n) - fix.Point).sqrMagnitude < 1e-6f) return i;
                }
                // came loose, or lies somewhere else: put again where it belongs
                S.KillNode(i);
            }
            GooHit h;
            if (!Place(S, ref p.Fix[side, s], out h)) return -1;
            bool was = S.Unlimited;
            S.Unlimited = true;
            int k;
            try { k = PaintTool.Put(sys, p.Em, h, EndVol(p.ThickOf(s, th))); }
            finally { S.Unlimited = was; }
            if (k < 0) return -1;
            S.N[k].Pin = true;
            S.N[k].Pair = key;
            S.N[k].Webbed = true;
            S.N[k].StuckT = 1f;
            return k;
        }

        /// <summary>A place as its mesh is now (false while the mesh does not hold goo, e.g. hidden).</summary>
        private static bool Place(StrandSolver S, ref GooHit c, out GooHit h)
        {
            h = c;
            if (c.Surf >= 0)
            {
                if (c.Surf >= S.Skin.Meshes.Count) return false;
                var m = S.Skin.Meshes[c.Surf];
                Vector3 at, nn;
                if (!m.Holds || !m.Ready || !m.Where(ref c.At, out at, out nn)) return false;
                c.Point = h.Point = at; c.Normal = h.Normal = nn;
                return true;
            }
            return c.Plane >= 0 && c.Plane < S.Skin.Planes.Count;
        }

        /// <summary>The place's point as its mesh is now: what it is found again from if the mesh is swapped.</summary>
        private static void Track(StrandSolver S, ref GooHit c)
        {
            GooHit h;
            Place(S, ref c, out h);
        }

        private static float EndVol(float th) => 4.18879f * Mathf.Pow(1.1f * th, 3f);

        /// <summary>Where string s has its end on this side: the end itself for the first, the others spread around it.</summary>
        private static bool Spot(StrandSolver S, GooPair p, int side, int s, float th, out GooHit h)
        {
            var c = p.End[side];
            h = c;
            var skin = S.Skin;
            Vector3 at, nn;
            if (c.Surf >= 0)
            {
                if (c.Surf >= skin.Meshes.Count) return false;
                var m = skin.Meshes[c.Surf];
                if (!m.Holds || !m.Ready || !m.Where(ref c.At, out at, out nn)) return false;
            }
            else if (c.Plane >= 0 && c.Plane < skin.Planes.Count) { at = c.Point; nn = c.Normal; }
            else return false;
            h.Point = at; h.Normal = nn;
            int n = Mathf.Clamp(p.Strings, 1, GooPair.Most);
            if (n < 2) return true;
            // side by side in a row along the gap (along the lips), the same way at both ends: the first in the middle,
            // the others out to both sides in turn
            Vector3 axis = p.End[1].Point - p.End[0].Point;
            if (axis.sqrMagnitude < 1e-6f) axis = p.End[0].Normal;
            axis.Normalize();
            Vector3 face = p.End[0].Normal + p.End[1].Normal;
            Vector3 row = Vector3.Cross(axis, face);
            if (row.sqrMagnitude < 1e-4f) row = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right);
            row.Normalize();
            float step = p.Spread / (n - 1f), r = ((s + 1) / 2) * step * ((s & 1) == 1 ? 1f : -1f);
            // an even count has no string in the middle: all of them half a step over
            if ((n & 1) == 0) r -= 0.5f * step;
            Vector3 want = at + row * r;
            if (c.Surf >= 0)
            {
                GooHit q;
                // on the same side of the same mesh: not over the gap onto the other lip
                if (skin.ClosestOn(c.Surf, want, Mathf.Max(0.004f, 1.5f * Mathf.Abs(r)), nn, out q) && Vector3.Dot(q.Normal, nn) > 0.3f) h = q;
            }
            else { h.Point = want; h.At = new Anchor { P = want, N = nn }; }
            return true;
        }

        /// <summary>A new string between the two end blobs of string s, in place of what was left of the last one.</summary>
        private bool Form(GooSystem sys, GooPair p, int s, float th, float most)
        {
            var S = sys.Strands;
            int a = p.A[s], b = p.B[s], key = p.Key(s);
            Kill(S, key, false);
            Vector3 pa = S.N[a].P, pb = S.N[b].P;
            float len = Mathf.Max(0.002f, Vector3.Distance(pa, pb));
            int bits = Mathf.Clamp(Mathf.CeilToInt(len / 0.006f), 3, 40);
            // all of its goo is there from the start: it thins as it is drawn out, to about half its width where it snaps
            float vol = 3.14159f * th * th * (len + 0.3f * most) / bits;
            S.N[a].Vol = S.N[b].Vol = EndVol(th);
            int prev = a, made = 0;
            bool was = S.Unlimited;
            S.Unlimited = true;
            try
            {
                for (int k = 1; k <= bits; k++)
                {
                    int i = b;
                    if (k < bits)
                    {
                        i = S.NewNode(Vector3.Lerp(pa, pb, (float)k / bits), Vector3.zero, vol, p.Em.Index, 0f);
                        if (i < 0) { Kill(S, key, false); return false; }
                        S.N[i].Paint = true;
                        S.N[i].Pair = key;
                        S.N[i].Webbed = true;
                        S.N[i].R = th;
                        S.N[i].Ignore = 0.15f;
                        made++;
                    }
                    int l = S.NewLink(prev, i, len / bits);
                    if (l >= 0) S.L[l].Hold = 0.1f;
                    prev = i;
                }
            }
            finally { S.Unlimited = was; }
            S.AddTie(a, b, most, key);
            // without physics it is in its shape from the start
            p.Ease[s] = 1f;
            p.Placed[s] = false;
            Formed++;
            return true;
        }

        // ------------------------------------------------------------------ strings without physics (0.19.0)

        private const float EaseTime = 0.25f;           // s: how long a string takes into its shape when physics is turned off
        private const float SwingRate = 14f;            // of the spring its middle hangs on, 1/s (about 2.2 swings a second)
        private const float SwingFade = 0.22f;          // how soon it settles, times critical
        private const float SwingMost = 0.35f;          // the middle trails by at most this much of the way between the ends
        private const float Jump = 0.15f;               // ends that move further than this in one step were put there: nothing swings
        private bool _posed;

        /// <summary>A new Timeline loop, or a jump in time: the strings hang still.</summary>
        public void Rest()
        {
            foreach (var p in List) for (int s = 0; s < GooPair.Most; s++) p.Placed[s] = false;
        }

        /// <summary>
        /// Puts the blobs of every joined string without physics on its curve, at even steps from end to end. dt: the time
        /// of the step that begins (0 = the ends were only moved on, with the skin); held: goo stands still, a swing with it.
        /// </summary>
        public void Pose(StrandSolver S, float dt, bool held = false)
        {
            bool any = false;
            foreach (var p in List)
            {
                if (p.Still) { any = true; continue; }
                for (int s = 0; s < GooPair.Most; s++) { p.Ease[s] = 0f; p.Placed[s] = false; }
            }
            if (!any && !_posed) return;
            // a step begins: whoever is no longer in such a string moves on its own again
            if (dt > 0f) for (int i = 0; i < S.NCount; i++) if (S.N[i].Posed) S.N[i].Posed = S.N[i].Shaped = false;
            _posed = any;
            if (!any) return;
            for (int k = 0; k < S.TieCount; k++)
            {
                int key = S.TieKey(k);
                if (key == 0) continue;
                var p = ById(GooPair.IdOf(key));
                if (p == null || !p.Still) continue;
                var path = S.PathOf(k);
                if (path != null && path.Count > 2) Curve(S, p, (key - 1) % 8, path, dt, held);
            }
        }

        private static void Curve(StrandSolver S, GooPair p, int s, List<int> path, float dt, bool held)
        {
            // from the pair's first place to its second, whichever way the string was tied
            int n = path.Count, first = path[0], last = path[n - 1];
            Vector3 a = S.N[first].P, b = S.N[last].P, way = b - a;
            float d = way.magnitude;
            if (d < 1e-5f) way = Vector3.right; else way /= d;
            Vector3 middle = 0.5f * (a + b);
            if (p.Placed[s] && ((a - p.LastA[s]).sqrMagnitude > Jump * Jump || (b - p.LastB[s]).sqrMagnitude > Jump * Jump)) p.Placed[s] = false;
            if (!p.Placed[s]) { p.LastA[s] = a; p.LastB[s] = b; p.Mid[s] = p.MidAt[s] = middle; p.MidV[s] = Vector3.zero; p.Placed[s] = true; }
            Vector3 da = a - p.LastA[s], db = b - p.LastB[s];
            if (held) { p.Mid[s] += middle - p.MidAt[s]; p.MidAt[s] = middle; }
            float close = p.Ease[s] >= 1f ? 1f : 0f;
            if (dt > 0f)
            {
                if (p.Ease[s] < 1f)
                {
                    float was = p.Ease[s], now = Mathf.Min(1f, was + dt / EaseTime);
                    // the share of what is left to go: evenly over the time
                    close = now >= 1f ? 1f : (now - was) / (1f - was);
                    p.Ease[s] = now;
                }
                // the middle, on a soft spring behind the ends
                Vector3 off = p.Mid[s] - middle, v = p.MidV[s];
                v -= (SwingRate * SwingRate * dt) * off + (2f * SwingFade * SwingRate) * (v * dt - (middle - p.MidAt[s]));
                p.MidV[s] = v;
                p.Mid[s] += v * dt;
                p.MidAt[s] = middle;
            }
            Vector3 bow = new Vector3(0f, -1f, 0f);
            bow -= way * Vector3.Dot(bow, way);
            bow *= p.Bend * d * (s == 0 ? 1f : 0.8f + 0.4f * p.Rand(s, 3));
            if (p.Swing > 0f)
            {
                Vector3 trail = p.Mid[s] - middle;
                trail -= way * Vector3.Dot(trail, way);
                float most = SwingMost * d;
                trail *= p.Swing * most / Mathf.Sqrt(most * most + trail.sqrMagnitude + 1e-12f);
                bow += trail;
            }
            for (int k = 1; k < n - 1; k++)
            {
                ref Node o = ref S.N[path[k]];
                if (o.Pin || o.St == Ns.Held || o.St == Ns.Dead) continue;
                if (o.St == Ns.Stuck) S.Loosen(path[k]);
                float t = k / (n - 1f);
                Vector3 to = a + way * (d * t) + bow * (4f * t * (1f - t)), was = o.P, at = was + Vector3.Lerp(da, db, t);
                if (close >= 1f) at = to; else if (close > 0f) at += (to - at) * close;
                o.P = o.O = at;
                // what it flies on with when the string snaps
                if (dt > 0f) o.V = Vector3.ClampMagnitude((at - was) / dt, 2f);
                o.Posed = true;
                o.Shaped = p.Ease[s] >= 1f;
            }
            p.LastA[s] = a; p.LastB[s] = b;
        }

        // ------------------------------------------------------------------ goo that drops off

        private int[] _head = new int[0], _next = new int[0], _to = new int[0], _mark = new int[0], _queue = new int[0];
        private int _stamp;

        /// <summary>
        /// A blob of a string that is no longer joined to either of its ends (it dripped off a hanging half) becomes
        /// ordinary goo of its source: it ages and goes as that goo does. Every 10th step.
        /// </summary>
        private void Sweep(GooSystem sys)
        {
            var S = sys.Strands;
            int nc = S.NCount;
            bool any = false;
            for (int i = 0; i < nc && !any; i++) any = S.N[i].St != Ns.Dead && S.N[i].Pair != 0;
            if (!any) return;
            if (_head.Length < nc) { _head = new int[S.N.Length]; _mark = new int[S.N.Length]; _queue = new int[S.N.Length]; }
            if (_next.Length < 2 * S.LCount) { _next = new int[2 * S.L.Length]; _to = new int[2 * S.L.Length]; }
            for (int i = 0; i < nc; i++) _head[i] = -1;
            int e = 0;
            for (int l = 0; l < S.LCount; l++)
            {
                if (!S.L[l].Alive) continue;
                int a = S.L[l].A, b = S.L[l].B;
                if (S.N[a].Pair == 0 || S.N[a].Pair != S.N[b].Pair || S.N[a].St == Ns.Dead || S.N[b].St == Ns.Dead) continue;
                _to[e] = b; _next[e] = _head[a]; _head[a] = e++;
                _to[e] = a; _next[e] = _head[b]; _head[b] = e++;
            }
            _stamp++;
            int qn = 0;
            foreach (var p in List)
            {
                int n = Mathf.Clamp(p.Strings, 1, GooPair.Most);
                for (int s = 0; s < n; s++)
                    foreach (int i in new[] { p.A[s], p.B[s] })
                        if (i >= 0 && i < nc && S.N[i].St != Ns.Dead && S.N[i].Pin && S.N[i].Pair == p.Key(s) && _mark[i] != _stamp) { _mark[i] = _stamp; _queue[qn++] = i; }
            }
            for (int q = 0; q < qn; q++)
                for (int k = _head[_queue[q]]; k >= 0; k = _next[k])
                {
                    int o = _to[k];
                    if (_mark[o] == _stamp) continue;
                    _mark[o] = _stamp;
                    _queue[qn++] = o;
                }
            for (int i = 0; i < nc; i++)
            {
                if (S.N[i].St == Ns.Dead || S.N[i].Pair == 0 || _mark[i] == _stamp) continue;
                // an end no pair has any more
                if (S.N[i].Pin) { S.KillNode(i); continue; }
                S.N[i].Pair = 0;
                S.N[i].Paint = false;
                int em = S.N[i].Em;
                S.N[i].Life = em >= 0 && em < sys.Emitters.Count ? sys.Emitters[em][Pm.Lifetime] : 60f;
                S.N[i].Age = 0f;
                Loosed++;
            }
        }
    }
}
