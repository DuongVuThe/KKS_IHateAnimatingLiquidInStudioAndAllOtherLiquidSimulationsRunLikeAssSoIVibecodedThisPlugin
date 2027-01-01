// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>All the goo as bytes: for scenes, undo and recordings. Goo stuck on an item is stored on its mesh, not in the world.</summary>
    internal static class GooState
    {
        private const int Version = 4;      // 2: anchors in the item's own space; 3: films, ties, fading, colours; 4: strings on their way
        public const int FrameVersion = 6;  // of recorded frames; 4: eased widths, 5: eased places and normals, 6: streaks, links to any blob
        private const int StreakMark = 0x53545231;   // "STR1": the streaks after the films of a state (older versions stop before it)
        private const int PairMark = 0x50415231;     // "PAR1": two-point strings after the streaks (0.8.0; older versions stop before it)
        private const int FadeMark = 0x31424446;     // "FDB1": FADE BURST blobs after the pairs (0.9.0)
        private const int JuiceMark = 0x3143554A;    // "JUC1": blobs that keep their shape, after the rain (0.13.0); in scenes and recorded frames, when there are any
        private const int FlyMark = 0x31594C46;      // "FLY1": bursts on their way, after the rest places (0.17.0), when there are any
        private const int StillMark = 0x314C5453;    // "STL1": two-point strings without physics, last in a state (0.19.0), when there are any
        private const int RestMark = 0x31545352;     // "RST1": where lying goo is on the meshes as they were made, last in a state (0.16.0)
        private const int FillMark = 0x314C4946;     // "FIL1": goo in flat shapes (0.23.0), last in a state, when there is any
        private const int SwayFrameMark = 0x31575342; // "BSW1": balloons in a recorded frame: how far they have swollen (1.0.4)
        private const int TipFrameMark = 0x33464C46;  // "FLF3": the ones with depth that tipped over (1.0.4)
        private const int FillFrameMark = 0x31464C46; // "FLF1": the same in a recorded frame, after its era: older versions stop there
        private const int DeepFrameMark = 0x32464C46; // "FLF2": the ones with depth (0.24.0), after those
        private const int EraMark = 0x31415245;      // "ERA1": in a recorded frame, last: which of the recording's mesh lists it goes by (0.16.0)
        private const int RainMark = 0x314E4152;     // "RAN1": rain drops and splash droplets after the fade burst blobs (0.10.0)
        private const int RainFrameMark = 0x31525452; // "RTR1": in a recorded frame, after its films: rain blobs and how fast they fall (0.10.1, for trails)
        private const int PairMark2 = 0x50415232;    // "PAR2": the same, with Through and each string's end places (0.8.1)

        private static void V4(BinaryWriter w, Vector4 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); w.Write(v.w); }
        private static Vector4 V4(BinaryReader r) => new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static void V3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        private static Vector3 V3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        private static void An(BinaryWriter w, Anchor a) { V3(w, a.P); V3(w, a.N); w.Write(a.A); w.Write(a.B); w.Write(a.C); }
        private static Anchor An(BinaryReader r) => new Anchor { P = V3(r), N = V3(r), A = r.ReadInt32(), B = r.ReadInt32(), C = r.ReadInt32() };

        /// <summary>An anchor of either version, on this mesh; false when it does not fit any more.</summary>
        private static bool Fit(GooSystem sys, int version, int mesh, bool same, int tri, Vector3 bary, ref Anchor a)
        {
            if (mesh < 0) return false;
            var m = sys.Strands.Skin.Meshes[mesh];
            if (version < 2) return same && m.FromOld(tri, bary, out a);
            return same || !m.Skinned;
        }

        // ---- 0.16.0: goo saved on another mesh of the same body (BubbleBody makes hers finer, a second after a scene is
        // loaded, and not always alike): put where it was on the body

        private struct Astray { public int K, I, Mesh; public Vector3 P, N; public GooPair Pair; public int Side, S; }
        private static readonly List<Astray> _nodesOff = new List<Astray>(), _piecesOff = new List<Astray>(), _pairsOff = new List<Astray>();
        private static readonly Dictionary<int, KeyValuePair<Vector3, Vector3>> _nodeRest = new Dictionary<int, KeyValuePair<Vector3, Vector3>>(), _pieceRest = new Dictionary<int, KeyValuePair<Vector3, Vector3>>(), _pairRest = new Dictionary<int, KeyValuePair<Vector3, Vector3>>();

        private static int PairKey(int pair, int side, int s) => (pair * 2 + side) * (GooPair.Most + 1) + s + 1;

        /// <summary>Goo on an unfitting mesh that is still the same surface of the same character.</summary>
        private static bool Other(GooSystem sys, int version, int mesh) => version >= 2 && mesh >= 0 && sys.Strands.Skin.Meshes[mesh].Skinned && sys.Strands.Skin.Meshes[mesh].Ready;

        private static bool Find(GooSystem sys, Astray a, Dictionary<int, KeyValuePair<Vector3, Vector3>> rest, int key, out Anchor at)
        {
            var m = sys.Strands.Skin.Meshes[a.Mesh];
            KeyValuePair<Vector3, Vector3> r;
            if (rest.TryGetValue(key, out r) && m.RestReady() && m.AtRest(r.Key, r.Value, out at)) return true;
            // saved by an older version: the nearest skin to where it was
            GooHit h;
            bool ok = sys.Strands.Skin.ClosestOn(a.Mesh, a.P, 0.03f, a.N, out h);
            at = h.At;
            return ok;
        }

        private static void PutAstray(GooSystem sys)
        {
            var S = sys.Strands;
            foreach (var a in _nodesOff)
            {
                ref Node n = ref S.N[a.K];
                if (n.St != Ns.Stuck) continue;
                var b = a;
                b.P = a.P - StrandSolver.Rise(ref n);
                Anchor at;
                if (Find(sys, b, _nodeRest, a.I, out at)) { n.At = at; continue; }
                if (n.Streak || (n.Keep && n.Paint)) { S.KillNode(a.K); continue; }
                // nothing there any more: it falls and finds the nearest skin again
                n.St = Ns.Free; n.Surf = -1; n.Ignore = 0f; n.V = Vector3.zero;
            }
            foreach (var a in _piecesOff)
            {
                Anchor at;
                if (Find(sys, a, _pieceRest, a.I, out at)) sys.Pools.A[a.K].At = at; else sys.Pools.Kill(a.K);
            }
            foreach (var a in _pairsOff)
            {
                Anchor at;
                bool ok = Find(sys, a, _pairRest, a.I, out at);
                if (a.S < 0) { if (ok) a.Pair.End[a.Side].At = at; else a.Pair.End[a.Side].Surf = -1; }
                else if (ok) a.Pair.Fix[a.Side, a.S].At = at;
                else a.Pair.Fixed[a.Side, a.S] = false;
            }
            ForgetAstray();
        }

        private static void ForgetAstray()
        {
            _nodesOff.Clear(); _piecesOff.Clear(); _pairsOff.Clear();
            _nodeRest.Clear(); _pieceRest.Clear(); _pairRest.Clear();
        }

        private static bool RestOf(GooSystem sys, int surf, ref Anchor at, out Vector3 p, out Vector3 n)
        {
            p = n = Vector3.zero;
            var ms = sys.Strands.Skin.Meshes;
            return surf >= 0 && surf < ms.Count && ms[surf].Skinned && SkinMesh.RestPlace(ms[surf].Rest, ref at, out p, out n);
        }

        private static void Rests(BinaryWriter w, GooSystem sys, Dictionary<int, int> map, Dictionary<int, int> pieces)
        {
            var S = sys.Strands;
            Vector3 p, n;
            w.Write(RestMark);
            for (int pass = 0; pass < 2; pass++)
            {
                int c = 0;
                for (int i = 0; i < S.NCount; i++)
                {
                    if (S.N[i].St != Ns.Stuck || !RestOf(sys, S.N[i].Surf, ref S.N[i].At, out p, out n)) continue;
                    if (pass == 0) c++; else { w.Write(map[i]); V3(w, p); V3(w, n); }
                }
                if (pass == 0) w.Write(c);
            }
            for (int pass = 0; pass < 2; pass++)
            {
                int c = 0;
                for (int i = 0; i < sys.Pools.Count; i++)
                {
                    if (!sys.Pools.A[i].Alive || !RestOf(sys, sys.Pools.A[i].Surf, ref sys.Pools.A[i].At, out p, out n)) continue;
                    if (pass == 0) c++; else { w.Write(pieces[i]); V3(w, p); V3(w, n); }
                }
                if (pass == 0) w.Write(c);
            }
            for (int pass = 0; pass < 2; pass++)
            {
                int c = 0;
                for (int q = 0; q < sys.Pairs.List.Count; q++)
                    for (int side = 0; side < 2; side++)
                        for (int s = -1; s < GooPair.Most; s++)
                        {
                            var g = sys.Pairs.List[q];
                            if (s >= 0 && !g.Fixed[side, s]) continue;
                            var h = s < 0 ? g.End[side] : g.Fix[side, s];
                            if (!RestOf(sys, h.Surf, ref h.At, out p, out n)) continue;
                            if (pass == 0) c++; else { w.Write(PairKey(q, side, s)); V3(w, p); V3(w, n); }
                        }
                if (pass == 0) w.Write(c);
            }
        }

        private static void Flying(BinaryWriter w, StrandSolver S, Dictionary<int, int> map)
        {
            int c = 0;
            for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Flies) c++;
            if (c == 0) return;
            w.Write(FlyMark);
            w.Write(c);
            for (int i = 0; i < S.NCount; i++)
                if (S.N[i].St != Ns.Dead && S.N[i].Flies) { w.Write(map[i]); V3(w, S.N[i].Shot); V3(w, S.N[i].Fly); w.Write(S.N[i].FadeFor); w.Write(S.N[i].Thin); }
        }

        private static void Flying(BinaryReader r, GooSystem sys, int[] idx, int nc)
        {
            var S = sys.Strands;
            int c = r.ReadInt32();
            for (int i = 0; i < c; i++)
            {
                int a = r.ReadInt32();
                Vector3 shot = V3(r), fly = V3(r);
                float time = r.ReadSingle();
                bool thin = r.ReadBoolean();
                if (a < 0 || a >= nc || idx[a] < 0) continue;
                ref Node n = ref S.N[idx[a]];
                n.Flies = true; n.Shot = shot; n.Fly = fly; n.FadeFor = time; n.Thin = thin;
                if (n.St == Ns.Held && n.Em >= 0 && n.Em < sys.Emitters.Count) sys.Emitters[n.Em].LetRootGo(idx[a]);
            }
        }

        /// <summary>0.23.0: goo in flat shapes; `em`: by their place in the list of sources.</summary>
        private static void Fills(BinaryWriter w, GooSystem sys)
        {
            int c = 0;
            foreach (var e in sys.Emitters) if (e.Fill.Sim != null && (e.Fill.Any || e.Fill.Busy)) c++;
            if (c == 0) return;
            w.Write(FillMark);
            w.Write(c);
            for (int i = 0; i < sys.Emitters.Count; i++)
            {
                var f = sys.Emitters[i].Fill;
                if (f.Sim == null || (!f.Any && !f.Busy)) continue;
                using (var ms = new MemoryStream())
                using (var b = new BinaryWriter(ms)) { f.Write(b); b.Flush(); var by = ms.ToArray(); w.Write(i); w.Write(by.Length); w.Write(by); }
            }
        }

        private static void Fills(BinaryReader r, GooSystem sys, int[] em)
        {
            int c = r.ReadInt32();
            for (int i = 0; i < c; i++)
            {
                int k = r.ReadInt32();
                var by = r.ReadBytes(r.ReadInt32());
                if (k < 0 || k >= em.Length || em[k] < 0) continue;
                using (var b = new BinaryReader(new MemoryStream(by))) sys.Emitters[em[k]].Fill.Read(b);
            }
        }

        /// <summary>What comes last, when there is any of it.</summary>
        private static void After(BinaryReader r, GooSystem sys, int[] idx, int nc, int[] em)
        {
            while (r.BaseStream.Length - r.BaseStream.Position >= 8)
            {
                int mark = r.ReadInt32();
                if (mark == FlyMark) Flying(r, sys, idx, nc);
                else if (mark == StillMark) Stills(r, sys);
                else if (mark == FillMark) Fills(r, sys, em);
                else return;
            }
        }

        /// <summary>0.19.0: the two-point strings that keep their shape, by their place in the list.</summary>
        private static void Stills(BinaryWriter w, GooSystem sys)
        {
            var list = sys.Pairs.List;
            int c = 0;
            foreach (var p in list) if (p.Still || p.Bend != 0.1f || p.Swing != 0f) c++;
            if (c == 0) return;
            w.Write(StillMark);
            w.Write(c);
            foreach (var p in list) if (p.Still || p.Bend != 0.1f || p.Swing != 0f) { w.Write(p.Id); w.Write(p.Still); w.Write(p.Bend); w.Write(p.Swing); }
        }

        private static void Stills(BinaryReader r, GooSystem sys)
        {
            int c = r.ReadInt32();
            for (int i = 0; i < c; i++)
            {
                var p = sys.Pairs.ById(r.ReadInt32());
                bool still = r.ReadBoolean();
                float bend = r.ReadSingle(), swing = r.ReadSingle();
                if (p == null) continue;
                p.Still = still; p.Bend = bend; p.Swing = swing;
                if (still) for (int s = 0; s < GooPair.Most; s++) p.Ease[s] = 1f;
            }
        }

        private static void Rests(BinaryReader r)
        {
            foreach (var d in new[] { _nodeRest, _pieceRest, _pairRest })
            {
                int c = r.ReadInt32();
                for (int i = 0; i < c; i++) { int k = r.ReadInt32(); Vector3 p = V3(r), n = V3(r); d[k] = new KeyValuePair<Vector3, Vector3>(p, n); }
            }
        }

        private static void Meshes(BinaryWriter w, GooSystem sys)
        {
            var list = sys.Strands.Skin.Meshes;
            w.Write(list.Count);
            foreach (var m in list)
            {
                w.Write(m.Rend != null ? m.OwnerKey : -1);
                w.Write(m.Path ?? "");
                w.Write(m.OldTriangleIndices);
            }
        }

        /// <summary>The whole state. Held ends are stored as loose ones tied to nothing: their sources may not be there on load.</summary>
        public static byte[] Write(GooSystem sys)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                var S = sys.Strands;
                w.Write(Version);
                Meshes(w, sys);
                w.Write(sys.Emitters.Count);
                foreach (var e in sys.Emitters) w.Write(e.Id);
                var map = new Dictionary<int, int>();
                var pieces = Pieces(sys);
                w.Write(S.Alive);
                for (int i = 0; i < S.NCount; i++)
                {
                    if (S.N[i].St == Ns.Dead) continue;
                    var n = S.N[i];
                    map[i] = map.Count;
                    w.Write((byte)n.St); w.Write(n.Em); w.Write(n.Paint); w.Write(n.Webbed);
                    V3(w, n.P); V3(w, n.V); V3(w, n.N); An(w, n.At);
                    w.Write(n.Vol); w.Write(n.Age); w.Write(n.Life); w.Write(n.Seed); w.Write(n.Lift); w.Write(n.Fade);
                    w.Write(n.Surf);
                    HeldPt h;
                    bool held = n.St == Ns.Held && sys.HeldInfo(n.Holder, out h);
                    w.Write(held);
                    if (held)
                    {
                        sys.HeldInfo(n.Holder, out h);
                        // 2: a string's end still on its way to the other end
                        w.Write(h.Em.Id); w.Write(h.Fly >= 0f ? 2 : h.Which); V3(w, h.Off);
                        if (h.Fly >= 0f) { V3(w, h.Off2); V3(w, h.Bend); w.Write(h.Fly); }
                    }
                    w.Write(n.Out); w.Write(n.Draw); w.Write(n.Ignore); w.Write(n.StuckT); w.Write(n.OwnCol);
                    if (n.OwnCol) V4(w, n.Col);
                    w.Write(Mate(sys, pieces, n.Mate, n.MateOrder));
                }
                int links = 0;
                for (int i = 0; i < S.LCount; i++) if (S.L[i].Alive && map.ContainsKey(S.L[i].A) && map.ContainsKey(S.L[i].B)) links++;
                w.Write(links);
                for (int i = 0; i < S.LCount; i++)
                {
                    if (!S.L[i].Alive || !map.ContainsKey(S.L[i].A) || !map.ContainsKey(S.L[i].B)) continue;
                    w.Write(map[S.L[i].A]); w.Write(map[S.L[i].B]); w.Write(S.L[i].Rest); w.Write(S.L[i].Web);
                    w.Write(S.L[i].Sheet); w.Write(S.L[i].Hold);
                }
                var P = sys.Pools;
                w.Write(P.Alive);
                for (int i = 0; i < P.Count; i++)
                {
                    if (!P.A[i].Alive) continue;
                    var a = P.A[i];
                    w.Write(a.Em); w.Write(a.Paint);
                    V3(w, a.P); V3(w, a.N); An(w, a.At);
                    w.Write(a.Vol); w.Write(a.Age); w.Write(a.Life); w.Write(a.Fade); w.Write(a.Put); w.Write(a.Order);
                    w.Write(a.Surf); w.Write(a.Plane);
                    w.Write(a.Out); w.Write(a.OwnCol);
                    if (a.OwnCol) V4(w, a.Col);
                    w.Write(Mate(sys, pieces, a.Mate, a.MateOrder));
                }
                int ties = 0, ta, tb;
                float most;
                for (int i = 0; i < S.TieCount; i++) { S.GetTie(i, out ta, out tb, out most); if (map.ContainsKey(ta) && map.ContainsKey(tb)) ties++; }
                w.Write(ties);
                for (int i = 0; i < S.TieCount; i++)
                {
                    S.GetTie(i, out ta, out tb, out most);
                    if (map.ContainsKey(ta) && map.ContainsKey(tb)) { w.Write(map[ta]); w.Write(map[tb]); w.Write(most); }
                }
                Films(w, S, map);
                // 0.6.0: which blobs are streaks, and how wide
                int streaks = 0;
                for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Streak) streaks++;
                w.Write(StreakMark);
                w.Write(streaks);
                for (int i = 0; i < S.NCount; i++)
                    if (S.N[i].St != Ns.Dead && S.N[i].Streak) { w.Write(map[i]); w.Write(S.N[i].Width); }
                Pairs(w, sys, map);
                // 0.9.0: FADE BURST goo, which vanishes after its time and may land on nothing
                int fades = 0;
                for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && (S.N[i].FadeAt > 0f || S.N[i].Through)) fades++;
                w.Write(FadeMark);
                w.Write(fades);
                for (int i = 0; i < S.NCount; i++)
                    if (S.N[i].St != Ns.Dead && (S.N[i].FadeAt > 0f || S.N[i].Through)) { w.Write(map[i]); w.Write(S.N[i].FadeAt); w.Write(S.N[i].Through); }
                // 0.10.0: which blobs are rain, which splash
                int rain = 0;
                for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Rain != 0) rain++;
                w.Write(RainMark);
                w.Write(rain);
                for (int i = 0; i < S.NCount; i++)
                    if (S.N[i].St != Ns.Dead && S.N[i].Rain != 0) { w.Write(map[i]); w.Write(S.N[i].Rain); }
                int kept = 0;
                for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Keep) kept++;
                if (kept > 0)
                {
                    w.Write(JuiceMark);
                    w.Write(kept);
                    for (int i = 0; i < S.NCount; i++)
                        if (S.N[i].St != Ns.Dead && S.N[i].Keep) { w.Write(map[i]); w.Write(S.N[i].Width); w.Write(S.N[i].Brake); w.Write(S.N[i].Sag); }
                }
                Rests(w, sys, map, pieces);
                Flying(w, S, map);
                Stills(w, sys);
                Fills(w, sys);
                return ms.ToArray();
            }
        }

        /// <summary>0.8.0: the two-point strings, which blobs are theirs, and which ties.</summary>
        private static void Pairs(BinaryWriter w, GooSystem sys, Dictionary<int, int> map)
        {
            var S = sys.Strands;
            w.Write(PairMark2);
            w.Write(sys.Pairs.NextId);
            var list = sys.Pairs.List;
            w.Write(list.Count);
            int m;
            foreach (var p in list)
            {
                w.Write(p.Id); w.Write(p.Name ?? ""); w.Write(p.Em != null ? p.Em.Id : -1);
                w.Write(p.On); w.Write(p.Strings); w.Write(p.SnapsAt); w.Write(p.FormsAt); w.Write(p.Thick); w.Write(p.Spread); w.Write(p.Snaps);
                for (int side = 0; side < 2; side++)
                {
                    var h = p.End[side];
                    w.Write(h.Surf); w.Write(h.Plane); An(w, h.At); V3(w, h.Point); V3(w, h.Normal);
                }
                w.Write(p.Through);
                for (int side = 0; side < 2; side++)
                    for (int s = 0; s < GooPair.Most; s++)
                    {
                        w.Write(p.Fixed[side, s]);
                        if (!p.Fixed[side, s]) continue;
                        var h = p.Fix[side, s];
                        w.Write(h.Surf); w.Write(h.Plane); An(w, h.At); V3(w, h.Point); V3(w, h.Normal);
                    }
                for (int s = 0; s < GooPair.Most; s++)
                {
                    w.Write(p.A[s] >= 0 && map.TryGetValue(p.A[s], out m) ? m : -1);
                    w.Write(p.B[s] >= 0 && map.TryGetValue(p.B[s], out m) ? m : -1);
                }
            }
            int tagged = 0;
            for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Pair != 0) tagged++;
            w.Write(tagged);
            for (int i = 0; i < S.NCount; i++)
                if (S.N[i].St != Ns.Dead && S.N[i].Pair != 0) { w.Write(map[i]); w.Write(S.N[i].Pair); w.Write(S.N[i].Pin); }
            // the ties' keys, in the order they were written
            int ta, tb;
            float most;
            for (int i = 0; i < S.TieCount; i++) { S.GetTie(i, out ta, out tb, out most); if (map.ContainsKey(ta) && map.ContainsKey(tb)) w.Write(S.TieKey(i)); }
        }

        private static void Pairs(BinaryReader r, GooSystem sys, int[] idx, int[] mesh, bool[] same, int version, System.Func<int, int> emitterId, List<int> ties, bool two)
        {
            var S = sys.Strands;
            int nc = idx.Length, mc = mesh.Length;
            System.Func<int, int> node = k => k >= 0 && k < nc ? idx[k] : -1;
            sys.Pairs.NextId = r.ReadInt32();
            int pc = r.ReadInt32();
            for (int i = 0; i < pc; i++)
            {
                var p = new GooPair { Id = r.ReadInt32(), Name = r.ReadString() };
                int eid = r.ReadInt32();
                if (emitterId != null) eid = emitterId(eid);
                p.Em = sys.ById(eid);
                p.On = r.ReadBoolean(); p.Strings = r.ReadInt32(); p.SnapsAt = r.ReadSingle(); p.FormsAt = r.ReadSingle(); p.Thick = r.ReadSingle(); p.Spread = r.ReadSingle(); p.Snaps = r.ReadInt32();
                for (int side = 0; side < 2; side++)
                {
                    GooHit h;
                    PairHit(r, sys, mesh, same, version, out h, p, i, side, -1);
                    p.End[side] = h;
                }
                if (two)
                {
                    p.Through = r.ReadBoolean();
                    for (int side = 0; side < 2; side++)
                        for (int s = 0; s < GooPair.Most; s++)
                        {
                            if (!r.ReadBoolean()) continue;
                            GooHit h;
                            // a place on a mesh that is gone or another: put again around the pair's end
                            if (PairHit(r, sys, mesh, same, version, out h, p, i, side, s)) { p.Fix[side, s] = h; p.Fixed[side, s] = true; }
                        }
                }
                for (int s = 0; s < GooPair.Most; s++) { p.A[s] = node(r.ReadInt32()); p.B[s] = node(r.ReadInt32()); }
                sys.Pairs.NextId = Mathf.Max(sys.Pairs.NextId, p.Id + 1);
                if (p.Em != null) sys.Pairs.List.Add(p);
            }
            int tc = r.ReadInt32();
            for (int i = 0; i < tc; i++)
            {
                int k = node(r.ReadInt32()), key = r.ReadInt32();
                bool pin = r.ReadBoolean();
                if (k < 0) continue;
                S.N[k].Pair = key; S.N[k].Pin = pin;
            }
            for (int i = 0; i < ties.Count; i++)
            {
                int key = r.ReadInt32();
                if (ties[i] >= 0) S.SetTieKey(ties[i], key);
            }
        }

        /// <summary>A place of a two-point string; false when it was on a mesh that is not there as it was.</summary>
        private static bool PairHit(BinaryReader r, GooSystem sys, int[] mesh, bool[] same, int version, out GooHit h, GooPair pair, int no, int side, int s)
        {
            h = new GooHit { Surf = r.ReadInt32(), Plane = r.ReadInt32(), At = An(r), Point = V3(r), Normal = V3(r) };
            if (h.Surf < 0) return true;
            int ms = h.Surf < mesh.Length ? mesh[h.Surf] : -1;
            if (ms >= 0 && !Fit(sys, version, ms, same[h.Surf], -1, Vector3.zero, ref h.At) && Other(sys, version, ms))
            {
                h.Surf = ms;
                _pairsOff.Add(new Astray { Pair = pair, Side = side, S = s, I = PairKey(no, side, s), Mesh = ms, P = h.Point, N = h.Normal });
                return true;
            }
            h.Surf = ms >= 0 && Fit(sys, version, ms, same[h.Surf], -1, Vector3.zero, ref h.At) ? ms : -1;
            return h.Surf >= 0;
        }

        private static void Films(BinaryWriter w, StrandSolver S, Dictionary<int, int> map)
        {
            var fs = S.Films;
            int n = 0;
            for (int i = 0; i < fs.Count; i++) if (fs.F[i].Alive && fs.Whole(i)) n++;
            w.Write(n);
            for (int i = 0; i < fs.Count; i++)
            {
                if (!fs.F[i].Alive || !fs.Whole(i)) continue;
                var f = fs.F[i];
                w.Write((ushort)map[f.A0]); w.Write((ushort)map[f.A1]); w.Write((ushort)map[f.B0]); w.Write((ushort)map[f.B1]);
                w.Write(f.Em); w.Write(H(f.Hole)); w.Write(f.Vol); w.Write(H(f.Tear)); w.Write(H(f.Wide)); w.Write(H(f.Grow)); w.Write(H(f.Age)); w.Write(f.Front); V3(w, f.From);
            }
        }

        private static void Films(BinaryReader r, StrandSolver S, int[] idx, System.Func<int, int> em)
        {
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                int a0 = r.ReadUInt16(), a1 = r.ReadUInt16(), b0 = r.ReadUInt16(), b1 = r.ReadUInt16();
                int e = em(r.ReadSByte());
                var f = new Film { Em = (sbyte)e, Hole = F(r.ReadUInt16()), Vol = r.ReadSingle(), Tear = F(r.ReadUInt16()), Wide = F(r.ReadUInt16()), Grow = F(r.ReadUInt16()), Age = F(r.ReadUInt16()), Front = r.ReadBoolean(), From = V3(r), Link = -1 };
                if (a0 >= idx.Length || a1 >= idx.Length || b0 >= idx.Length || b1 >= idx.Length) continue;
                f.A0 = idx[a0]; f.A1 = idx[a1]; f.B0 = idx[b0]; f.B1 = idx[b1];
                if (f.A0 < 0 || f.A1 < 0 || f.B0 < 0 || f.B1 < 0) continue;
                S.Films.Add(f);
            }
            // the ties across the edges of the sheet belong to its cells again
            for (int i = 0; i < S.Films.Count; i++)
                for (int l = 0; l < S.LCount; l++)
                    if (S.L[l].Alive && S.L[l].Sheet && S.L[l].Hold > 50f && ((S.L[l].A == S.Films.F[i].A1 && S.L[l].B == S.Films.F[i].B1) || (S.L[l].A == S.Films.F[i].B1 && S.L[l].B == S.Films.F[i].A1))) S.Films.F[i].Link = l;
        }

        /// <summary>Piece -> its number in what is written.</summary>
        private static Dictionary<int, int> Pieces(GooSystem sys)
        {
            var d = new Dictionary<int, int>();
            for (int i = 0; i < sys.Pools.Count; i++) if (sys.Pools.A[i].Alive) d[i] = d.Count;
            return d;
        }

        private static int Mate(GooSystem sys, Dictionary<int, int> pieces, int mate, int order)
        {
            int k;
            return mate >= 0 && pieces.TryGetValue(mate, out k) && sys.Pools.A[mate].Order == order ? k : -1;
        }

        /// <summary>Puts a state back. `key` maps the Studio keys it was saved with; null = they are the same.</summary>
        public static void Read(GooSystem sys, byte[] bytes, System.Func<int, int> key, System.Func<int, int> emitterId = null)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                int version = r.ReadInt32();
                if (version > Version) return;
                int mc = r.ReadInt32();
                var mesh = new int[mc];
                var same = new bool[mc];
                for (int i = 0; i < mc; i++)
                {
                    int k = r.ReadInt32();
                    string path = r.ReadString();
                    int tris = r.ReadInt32();
                    mesh[i] = -1;
                    if (k < 0) continue;
                    if (key != null) k = key(k);
                    mesh[i] = sys.FindMesh(k, path);
                    if (mesh[i] < 0) continue;
                    var m = sys.Strands.Skin.Meshes[mesh[i]];
                    m.Users++;
                    m.Frame(sys.Strands.Skin.MostOf(m), true, true);
                    same[i] = tris == 0 || m.OldTriangleIndices == tris;
                }
                int ec = r.ReadInt32();
                var em = new int[ec];
                for (int i = 0; i < ec; i++)
                {
                    int id = r.ReadInt32();
                    if (emitterId != null) id = emitterId(id);
                    var e = sys.ById(id);
                    em[i] = e != null ? e.Index : -1;
                }
                var S = sys.Strands;
                // the blobs are numbered anew
                foreach (var e in sys.Emitters) e.ForgetShots();
                S.Clear(false);
                sys.Pairs.Clear();
                sys.Strokes.Clear();
                sys.Pools.Clear(false);
                foreach (var e in sys.Emitters) e.Fill.Clear(0f);
                S.Unlimited = true;
                ForgetAstray();
                try { ReadGoo(sys, r, version, key, emitterId, mc, mesh, same, ec, em); }
                finally { S.Unlimited = false; PutAstray(sys); }
                foreach (var e in sys.Emitters) e.ResumeShots();
                S.Lengths();
                sys.Pools.Rebuild();
            }
        }

        private static void ReadGoo(GooSystem sys, BinaryReader r, int version, System.Func<int, int> key, System.Func<int, int> emitterId, int mc, int[] mesh, bool[] same, int ec, int[] em)
        {
            {
                var S = sys.Strands;
                int nc = r.ReadInt32();
                var idx = new int[nc];
                var mates = new int[nc];
                for (int i = 0; i < nc; i++)
                {
                    var st = (Ns)r.ReadByte();
                    int me = r.ReadSByte();
                    bool paint = r.ReadBoolean(), webbed = r.ReadBoolean();
                    Vector3 p = V3(r), v = V3(r), nn = V3(r), bary = Vector3.zero;
                    Anchor an = new Anchor();
                    if (version < 2) bary = V3(r); else an = An(r);
                    float vol = r.ReadSingle(), age = r.ReadSingle(), life = r.ReadSingle(), seed = r.ReadSingle(), lift = r.ReadSingle(), fade = r.ReadSingle();
                    int surf = r.ReadInt32(), tri = version < 2 ? r.ReadInt32() : -1;
                    int hid = 0, which = 0;
                    Vector3 off = Vector3.zero, off2 = Vector3.zero, bend = Vector3.zero;
                    float fly = -1f;
                    bool held = r.ReadBoolean();
                    if (held) { hid = r.ReadInt32(); which = r.ReadInt32(); off = V3(r); }
                    if (held && version >= 4 && which == 2) { off2 = V3(r); bend = V3(r); fly = r.ReadSingle(); }
                    float outs = 0f, draw = 0f, ignore = 0f, stuckT = 1f;
                    bool own = false;
                    Vector4 col = Vector4.zero;
                    mates[i] = -1;
                    if (version >= 3)
                    {
                        outs = r.ReadSingle(); draw = r.ReadSingle(); ignore = r.ReadSingle(); stuckT = r.ReadSingle(); own = r.ReadBoolean();
                        if (own) col = V4(r);
                        mates[i] = r.ReadInt32();
                    }
                    int e = me >= 0 && me < ec ? em[me] : -1;
                    int k = S.NewNode(p, v, vol, e, life);
                    idx[i] = k;
                    if (k < 0) continue;
                    ref Node n = ref S.N[k];
                    n.Paint = paint; n.Webbed = webbed; n.N = nn; n.Age = age; n.Seed = seed; n.Lift = lift; n.Fade = fade;
                    n.Out = outs; n.Draw = draw; n.Ignore = ignore; n.OwnCol = own; n.Col = col;
                    n.St = Ns.Free;
                    if (st == Ns.Stuck)
                    {
                        n.St = Ns.Stuck;
                        n.Lay = 1f;
                        n.StuckT = stuckT;
                        n.Surf = -1;
                        n.At = an;
                        if (surf >= 0)
                        {
                            int m = surf < mc ? mesh[surf] : -1;
                            if (m >= 0 && Fit(sys, version, m, same[surf], tri, bary, ref n.At)) n.Surf = m;
                            else if (m >= 0 && Other(sys, version, m)) { n.Surf = m; _nodesOff.Add(new Astray { K = k, I = i, Mesh = m, P = p, N = nn }); }
                            // the mesh is gone or another one: it falls and finds the nearest skin again
                            else { n.St = Ns.Free; n.Ignore = 0f; n.V = Vector3.zero; }
                        }
                    }
                    else if (st == Ns.Held && held)
                    {
                        if (emitterId != null) hid = emitterId(hid);
                        var he = sys.ById(hid);
                        int slot = he != null ? sys.NewHeld(he, which == 2 ? 0 : which, off) : -1;
                        if (slot >= 0) { n.St = Ns.Held; n.Holder = slot; }
                        if (slot >= 0 && which == 2) { sys.Launch(slot, off2, bend); sys.SetFly(slot, Mathf.Min(fly, 0.999f)); }
                    }
                }
                int lc = r.ReadInt32();
                for (int i = 0; i < lc; i++)
                {
                    int a = r.ReadInt32(), b = r.ReadInt32();
                    float rest = r.ReadSingle();
                    bool web = r.ReadBoolean();
                    bool sheet = version >= 3 && r.ReadBoolean();
                    float hold = version >= 3 ? r.ReadSingle() : 0f;
                    int l = a < nc && b < nc ? S.NewLink(idx[a], idx[b], rest, web) : -1;
                    if (l >= 0) { S.L[l].Sheet = sheet; S.L[l].Hold = hold; }
                }
                int pc = r.ReadInt32();
                var pi = new int[pc];
                var pm = new int[pc];
                for (int i = 0; i < pc; i++)
                {
                    pi[i] = pm[i] = -1;
                    int me = r.ReadSByte();
                    bool paint = r.ReadBoolean();
                    Vector3 p = V3(r), nn = V3(r), bary = Vector3.zero;
                    Anchor an = new Anchor();
                    if (version < 2) bary = V3(r); else an = An(r);
                    float vol = r.ReadSingle(), age = r.ReadSingle(), life = r.ReadSingle(), fade = r.ReadSingle(), put = r.ReadSingle();
                    int order = r.ReadInt32(), surf = r.ReadInt32(), tri = r.ReadInt32();
                    float outs = 0f;
                    bool own = false;
                    Vector4 col = Vector4.zero;
                    if (version >= 3)
                    {
                        outs = r.ReadSingle(); own = r.ReadBoolean();
                        if (own) col = V4(r);
                        pm[i] = r.ReadInt32();
                    }
                    int ms = -1;
                    bool off = false;
                    if (surf >= 0)
                    {
                        ms = surf < mc ? mesh[surf] : -1;
                        off = ms >= 0 && !Fit(sys, version, ms, same[surf], tri, bary, ref an);
                        if (ms < 0 || (off && !Other(sys, version, ms))) continue;
                    }
                    else an = new Anchor { P = p, N = nn };
                    int e = me >= 0 && me < ec ? em[me] : -1;
                    int k = sys.Pools.Add(p, nn, ms, ms >= 0 ? -1 : tri, an, vol, e, life, paint);
                    if (off) _piecesOff.Add(new Astray { K = k, I = i, Mesh = ms, P = p, N = nn });
                    sys.Pools.A[k].Age = age; sys.Pools.A[k].Fade = fade; sys.Pools.A[k].Put = put; sys.Pools.A[k].Order = order;
                    sys.Pools.A[k].Out = outs; sys.Pools.A[k].OwnCol = own; sys.Pools.A[k].Col = col;
                    sys.Pools.Seen(order);
                    pi[i] = k;
                }
                if (version < 3) return;
                for (int i = 0; i < pc; i++)
                    if (pi[i] >= 0 && pm[i] >= 0 && pm[i] < pc && pi[pm[i]] >= 0) { sys.Pools.A[pi[i]].Mate = pi[pm[i]]; sys.Pools.A[pi[i]].MateOrder = sys.Pools.A[pi[pm[i]]].Order; }
                for (int i = 0; i < nc; i++)
                    if (idx[i] >= 0 && mates[i] >= 0 && mates[i] < pc && pi[mates[i]] >= 0) { S.N[idx[i]].Mate = pi[mates[i]]; S.N[idx[i]].MateOrder = sys.Pools.A[pi[mates[i]]].Order; }
                int tc = r.ReadInt32();
                // where each tie read went: for their keys, which come later
                var ties = new List<int>(tc);
                for (int i = 0; i < tc; i++)
                {
                    int a = r.ReadInt32(), b = r.ReadInt32();
                    float most = r.ReadSingle();
                    if (a < nc && b < nc && idx[a] >= 0 && idx[b] >= 0) { S.AddTie(idx[a], idx[b], most); ties.Add(S.TieCount - 1); }
                    else ties.Add(-1);
                }
                Films(r, S, idx, me => me >= 0 && me < ec ? em[me] : -1);
                if (r.BaseStream.Length - r.BaseStream.Position < 8 || r.ReadInt32() != StreakMark) return;
                int sc = r.ReadInt32();
                for (int i = 0; i < sc; i++)
                {
                    int a = r.ReadInt32();
                    float width = r.ReadSingle();
                    if (a < 0 || a >= nc || idx[a] < 0) continue;
                    ref Node n = ref S.N[idx[a]];
                    // one that was put back falling (its mesh is gone) is not wanted
                    if (n.St != Ns.Stuck) { S.KillNode(idx[a]); continue; }
                    n.Streak = true; n.Width = width; n.Webbed = true; n.Lift = StrandSolver.StreakLift;
                }
                if (r.BaseStream.Length - r.BaseStream.Position < 12) return;
                int pmark = r.ReadInt32();
                if (pmark != PairMark && pmark != PairMark2) return;
                Pairs(r, sys, idx, mesh, same, version, emitterId, ties, pmark == PairMark2);
                if (r.BaseStream.Length - r.BaseStream.Position < 8 || r.ReadInt32() != FadeMark) return;
                int fc = r.ReadInt32();
                for (int i = 0; i < fc; i++)
                {
                    int a = r.ReadInt32();
                    float at = r.ReadSingle();
                    bool thr = r.ReadBoolean();
                    if (a < 0 || a >= nc || idx[a] < 0) continue;
                    S.N[idx[a]].FadeAt = at; S.N[idx[a]].Through = thr;
                }
                if (r.BaseStream.Length - r.BaseStream.Position < 8 || r.ReadInt32() != RainMark) return;
                int rc = r.ReadInt32();
                for (int i = 0; i < rc; i++)
                {
                    int a = r.ReadInt32();
                    byte kind = r.ReadByte();
                    if (a < 0 || a >= nc || idx[a] < 0) continue;
                    // 0.11.0: falling drops and splash droplets are rain's own now, not blobs: a 0.10 scene's go
                    if (kind == 1 || kind == 2) { S.KillNode(idx[a]); continue; }
                    S.N[idx[a]].Rain = kind;
                }
                if (r.BaseStream.Length - r.BaseStream.Position < 8) return;
                int last = r.ReadInt32();
                if (last == RestMark) { Rests(r); After(r, sys, idx, nc, em); return; }
                if (last != JuiceMark) return;
                int kc = r.ReadInt32();
                for (int i = 0; i < kc; i++)
                {
                    int a = r.ReadInt32();
                    float width = r.ReadSingle(), brake = r.ReadSingle(), sag = r.ReadSingle();
                    if (a < 0 || a >= nc || idx[a] < 0) continue;
                    ref Node n = ref S.N[idx[a]];
                    // drawn juice that lost its mesh would hang in the air for ever
                    if (n.Paint && n.St != Ns.Stuck) { S.KillNode(idx[a]); continue; }
                    n.Keep = true; n.Width = n.R = n.Rd = width; n.Brake = brake; n.Sag = sag; n.Webbed = true;
                    if (n.St == Ns.Stuck) { n.Lift = Mathf.Min(0.004f, 0.35f * width); n.Lay = 1f; }
                }
                if (r.BaseStream.Length - r.BaseStream.Position >= 8 && r.ReadInt32() == RestMark) Rests(r);
                After(r, sys, idx, nc, em);
            }
        }

        // ------------------------------------------------------------------ recordings: only what is drawn

        private static ushort H(float v) => Mathf.FloatToHalf(v);
        private static float F(ushort v) => Mathf.HalfToFloat(v);

        // an anchor in a recording: half as long as in a scene
        private static void Ho(BinaryWriter w, Anchor a)
        {
            bool tri = a.A != 0 || a.B != 0 || a.C != 0;
            w.Write(tri);
            if (tri) { w.Write(a.A | (a.N.x < -0.5f ? 1 << 30 : 0)); w.Write(a.B); w.Write(a.C); w.Write(H(a.P.x)); w.Write(H(a.P.y)); w.Write(H(a.P.z)); }
            else { V3(w, a.P); w.Write(H(a.N.x)); w.Write(H(a.N.y)); w.Write(H(a.N.z)); }
        }

        private static Anchor Ho(BinaryReader r)
        {
            var a = new Anchor();
            if (r.ReadBoolean()) { a.A = r.ReadInt32(); if ((a.A & (1 << 30)) != 0) { a.A &= ~(1 << 30); a.N.x = -1f; } a.B = r.ReadInt32(); a.C = r.ReadInt32(); a.P = new Vector3(F(r.ReadUInt16()), F(r.ReadUInt16()), F(r.ReadUInt16())); }
            else { a.P = V3(r); a.N = new Vector3(F(r.ReadUInt16()), F(r.ReadUInt16()), F(r.ReadUInt16())); }
            return a;
        }

        /// <summary>`era`: which list of the recording says on what meshes this is (-1: none).</summary>
        public static byte[] Frame(GooSystem sys, int era = -1)
        {
            var S = sys.Strands;
            using (var ms = new MemoryStream(S.Alive * 30 + S.LinksAlive * 5 + sys.Pools.Alive * 44 + 64))
            using (var w = new BinaryWriter(ms))
            {
                var map = new Dictionary<int, int>(S.Alive);
                w.Write((ushort)S.Alive);
                for (int i = 0; i < S.NCount; i++)
                {
                    if (S.N[i].St == Ns.Dead) continue;
                    var n = S.N[i];
                    map[i] = map.Count;
                    bool skin = n.St == Ns.Stuck && n.Surf >= 0;
                    w.Write((byte)((skin ? 1 : 0) | (n.St == Ns.Stuck ? 2 : 0) | (n.St == Ns.Held ? 4 : 0) | (n.OwnCol ? 8 : 0) | (n.Streak ? 16 : 0)));
                    w.Write(n.Em);
                    if (n.Streak) w.Write(H(n.Width));
                    if (n.OwnCol) Co(w, n.Col);
                    if (skin) { w.Write((short)n.Surf); Ho(w, n.At); w.Write(H(n.Lift)); }
                    else V3(w, n.P);
                    if (n.St == Ns.Stuck && !skin) { w.Write(H(n.N.x)); w.Write(H(n.N.y)); w.Write(H(n.N.z)); }
                    // a streak is drawn from where it lies, its width and how far it has faded: nothing else
                    if (n.Streak) { w.Write((byte)(Mathf.Clamp01(n.Fade) * 255f)); continue; }
                    w.Write(n.Vol);
                    w.Write(H(n.Age)); w.Write((byte)(n.Seed * 255f)); w.Write((byte)(Mathf.Clamp01(n.Fade) * 255f));
                    w.Write(H(n.Bub)); w.Write((byte)(Mathf.Clamp01(n.BubT) * 255f));
                    w.Write(H(n.Rd)); w.Write((byte)(Mathf.Clamp01(n.Lay) * 255f));
                    Hv(w, n.Off); Hv(w, n.Nd);
                }
                int at = (int)ms.Position, links = 0;
                w.Write((ushort)0);
                for (int i = 0; i < S.LCount; i++)
                {
                    int a, b;
                    if (!S.L[i].Alive || !map.TryGetValue(S.L[i].A, out a) || !map.TryGetValue(S.L[i].B, out b)) continue;
                    // 6: the flags apart, so a link may reach any of the 15000 blobs
                    w.Write((ushort)a); w.Write((ushort)b);
                    w.Write((byte)((S.L[i].Web ? 1 : 0) | (S.L[i].Sheet ? 2 : 0) | (S.L[i].Hold > 0f ? 4 : 0) | (S.L[i].Hold > 50f ? 8 : 0)));
                    links++;
                }
                long end = ms.Position;
                ms.Position = at; w.Write((ushort)links); ms.Position = end;
                var P = sys.Pools;
                w.Write((ushort)P.Alive);
                var pieces = Pieces(sys);
                for (int i = 0; i < P.Count; i++)
                {
                    if (!P.A[i].Alive) continue;
                    var a = P.A[i];
                    w.Write(a.Em); w.Write((short)a.Surf);
                    w.Write((short)Mate(sys, pieces, a.Mate, a.MateOrder)); w.Write(a.OwnCol);
                    if (a.OwnCol) Co(w, a.Col);
                    if (a.Surf >= 0) Ho(w, a.At);
                    else { V3(w, a.P); w.Write(H(a.N.x)); w.Write(H(a.N.y)); w.Write(H(a.N.z)); }
                    w.Write(a.Vol); w.Write(H(a.Age)); w.Write(H(a.Put)); w.Write(H(a.Height)); w.Write((byte)(Mathf.Clamp01(a.Fade) * 255f));
                    w.Write(H(a.BubMax)); w.Write((byte)(Mathf.Clamp01(a.BubT) * 255f)); w.Write((byte)(a.Pop * 255f)); w.Write(H(a.BubAt.x)); w.Write(H(a.BubAt.z));
                    Hv(w, a.Off); Hv(w, a.Nd);
                }
                Films(w, S, map);
                // 0.10.1: which blobs are rain and how fast they go, so their trails are drawn when it is played
                int rn = 0;
                for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Rain != 0) rn++;
                if (rn > 0)
                {
                    w.Write(RainFrameMark);
                    w.Write(rn);
                    for (int i = 0; i < S.NCount; i++)
                    {
                        if (S.N[i].St == Ns.Dead || S.N[i].Rain == 0) continue;
                        w.Write((ushort)map[i]); w.Write(S.N[i].Rain); Hv(w, S.N[i].V);
                    }
                }
                // 0.13.0: what keeps its shape (and how wide it is), and what vanishes by turning see-through
                int jn = 0;
                for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead && S.N[i].Dissolves) jn++;
                if (jn > 0)
                {
                    w.Write(JuiceMark);
                    w.Write(jn);
                    for (int i = 0; i < S.NCount; i++)
                    {
                        if (S.N[i].St == Ns.Dead || !S.N[i].Dissolves) continue;
                        w.Write((ushort)map[i]); w.Write((byte)(S.N[i].Keep ? S.N[i].Flies ? 3 : 1 : 0)); w.Write(H(S.N[i].Thin ? S.N[i].R : S.N[i].Width));
                    }
                }
                if (era >= 0) { w.Write(EraMark); w.Write(era); }
                for (int deep = 0; deep < 3; deep++)
                {
                    int fills = 0;
                    foreach (var e in sys.Emitters) if (e.Fill.Shown && Kind(e.Fill.Sim) == deep) fills++;
                    if (fills == 0) continue;
                    w.Write(deep == 2 ? TipFrameMark : deep == 1 ? DeepFrameMark : FillFrameMark);
                    w.Write(fills);
                    foreach (var e in sys.Emitters)
                    {
                        if (!e.Fill.Shown || Kind(e.Fill.Sim) != deep) continue;
                        w.Write((sbyte)e.Index);
                        if (deep > 0) e.Fill.Sim.WriteFrameDeep(w); else e.Fill.Sim.WriteFrame(w);
                    }
                }
                int skins = 0;
                foreach (var e in sys.Emitters) if (e.Fill.Shown && (e.Fill.Skin || e.Fill.Sway.Big != 1f)) skins++;
                if (skins > 0)
                {
                    w.Write(SwayFrameMark);
                    w.Write(skins);
                    foreach (var e in sys.Emitters)
                    {
                        if (!e.Fill.Shown || !(e.Fill.Skin || e.Fill.Sway.Big != 1f)) continue;
                        w.Write((sbyte)e.Index); w.Write(e.Fill.Sway.Big);
                    }
                }
                return ms.ToArray();
            }
        }

        private static int Kind(FillSim s) => s.Depth <= 0f ? 0 : s.Tips ? 2 : 1;
        private static void Hv(BinaryWriter w, Vector3 v) { w.Write(H(v.x)); w.Write(H(v.y)); w.Write(H(v.z)); }
        private static Vector3 Hv(BinaryReader r) => new Vector3(F(r.ReadUInt16()), F(r.ReadUInt16()), F(r.ReadUInt16()));

        private static void Co(BinaryWriter w, Vector4 c) { Color32 q = new Color(c.x, c.y, c.z, c.w); w.Write(q.r); w.Write(q.g); w.Write(q.b); w.Write(q.a); }
        private static Vector4 Co(BinaryReader r) => new Vector4(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte()) / 255f;

        /// <summary>A frame recorded by an older version in the layout of now.</summary>
        public static byte[] Convert(GooSystem sys, byte[] old, int version)
        {
            Show(sys, old, version);
            return Frame(sys);
        }

        /// <summary>`ids`: the emitters the numbers in the frame mean; null = as they are.</summary>
        /// <summary>The era of the frame shown last, -1 = it says none.</summary>
        public static int LastEra = -1;

        public static void Show(GooSystem sys, byte[] bytes, int version = FrameVersion, int[] ids = null)
        {
            LastEra = -1;
            var S = sys.Strands;
            S.Clear(false);
            sys.Pools.Clear(false);
            foreach (var e in sys.Emitters) { if (e.Fill.Any) e.Fill.Sim.Empty(); e.Fill.InFrame = false; if (e.Fill.Sway.Big != 1f) e.Fill.Sway.Big = 1f; }
            System.Func<int, int> to = x =>
            {
                if (ids == null || x < 0) return x;
                var e = x < ids.Length ? sys.ById(ids[x]) : null;
                return e != null ? e.Index : -1;
            };
            S.Unlimited = true;
            try { ShowGoo(sys, bytes, version, to); }
            finally { S.Unlimited = false; }
        }

        private static void ShowGoo(GooSystem sys, byte[] bytes, int version, System.Func<int, int> to)
        {
            var S = sys.Strands;
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                int nc = r.ReadUInt16();
                var idx = new int[nc];
                for (int i = 0; i < nc; i++)
                {
                    idx[i] = -1;
                    int fl = r.ReadByte();
                    int em = to(r.ReadSByte());
                    float width = (fl & 16) != 0 ? F(r.ReadUInt16()) : 0f;
                    bool own = (fl & 8) != 0;
                    Vector4 col = own ? Co(r) : Vector4.zero;
                    Vector3 p = Vector3.zero, bary = Vector3.zero, nn = Vector3.up;
                    int surf = -1, tri = -1;
                    var an = new Anchor();
                    float lift = 0f;
                    if ((fl & 1) != 0)
                    {
                        surf = r.ReadInt16();
                        if (version < 2)
                        {
                            tri = r.ReadInt32();
                            bary.x = F(r.ReadUInt16()); bary.y = F(r.ReadUInt16()); bary.z = 1f - bary.x - bary.y;
                            if (surf < sys.Strands.Skin.Meshes.Count) sys.Strands.Skin.Meshes[surf].FromOld(tri, bary, out an);
                        }
                        else an = Ho(r);
                        lift = F(r.ReadUInt16());
                    }
                    else
                    {
                        p = V3(r);
                        if ((fl & 2) != 0) nn = new Vector3(F(r.ReadUInt16()), F(r.ReadUInt16()), F(r.ReadUInt16()));
                    }
                    if ((fl & 16) != 0)
                    {
                        float sf = r.ReadByte() / 255f;
                        int ks = S.NewNode(p, Vector3.zero, 1e-9f, em, 0f);
                        if (ks < 0) continue;
                        idx[i] = ks;
                        ref Node sn = ref S.N[ks];
                        sn.Streak = true; sn.Width = width; sn.Webbed = true; sn.Fade = sf; sn.Seed = i * 1e-6f; sn.OwnCol = own; sn.Col = col;
                        sn.Rd = width; sn.Lay = 1f; sn.N = nn;
                        if ((fl & 2) != 0) { sn.St = Ns.Stuck; sn.Surf = surf; sn.At = an; sn.Lift = lift; }
                        continue;
                    }
                    float vol = r.ReadSingle();
                    int k = S.NewNode(p, Vector3.zero, vol, em, 0f);
                    float age = F(r.ReadUInt16()), seed = r.ReadByte() / 255f, fade = r.ReadByte() / 255f, bub = F(r.ReadUInt16()), bt = r.ReadByte() / 255f;
                    float rd = 0f, lay = (fl & 2) != 0 ? 1f : 0f;
                    if (version >= 4) { rd = F(r.ReadUInt16()); lay = r.ReadByte() / 255f; }
                    Vector3 offs = Vector3.zero, nds = Vector3.zero;
                    if (version >= 5) { offs = Hv(r); nds = Hv(r); }
                    if (k < 0) continue;
                    idx[i] = k;
                    S.N[k].Rd = rd; S.N[k].Lay = lay; S.N[k].Off = offs; S.N[k].Nd = nds;
                    ref Node n = ref S.N[k];
                    // a byte is too coarse to tell blobs apart by
                    n.Age = age; n.Seed = seed + i * 1e-6f; n.Fade = fade; n.Bub = bub; n.BubT = bt; n.N = nn; n.OwnCol = own; n.Col = col;
                    if ((fl & 2) != 0) { n.St = Ns.Stuck; n.Surf = surf; n.At = an; n.Lift = lift; }
                }
                int lc = r.ReadUInt16();
                for (int i = 0; i < lc; i++)
                {
                    int a = r.ReadUInt16(), b = r.ReadUInt16();
                    bool web, sheet, held, open;
                    if (version >= 6)
                    {
                        int f = r.ReadByte();
                        web = (f & 1) != 0; sheet = (f & 2) != 0; held = (f & 4) != 0; open = (f & 8) != 0;
                    }
                    else
                    {
                        web = (a & 0x8000) != 0; sheet = (b & 0x8000) != 0; held = (b & 0x4000) != 0; open = (b & 0x2000) != 0;
                        a &= 0x7fff; b &= 0x1fff;
                    }
                    if (a >= nc || b >= nc || idx[a] < 0 || idx[b] < 0) continue;
                    int l = S.NewLink(idx[a], idx[b], 0f, web);
                    if (l < 0) continue;
                    S.L[l].Sheet = sheet;
                    S.L[l].Hold = !held ? 0f : open ? 99f : 1f;
                }
                int pc = r.ReadUInt16();
                for (int i = 0; i < pc; i++)
                {
                    int em = to(r.ReadSByte()), surf = r.ReadInt16(), tri = 0, mate = -1;
                    bool own = false;
                    Vector4 col = Vector4.zero;
                    if (version >= 3)
                    {
                        mate = r.ReadInt16();
                        own = r.ReadBoolean();
                        if (own) col = Co(r);
                    }
                    Vector3 p = Vector3.zero, nn = Vector3.up, bary = Vector3.zero;
                    var an = new Anchor();
                    if (surf >= 0 && version < 2)
                    {
                        tri = r.ReadInt32(); bary.x = F(r.ReadUInt16()); bary.y = F(r.ReadUInt16()); bary.z = 1f - bary.x - bary.y;
                        if (surf < sys.Strands.Skin.Meshes.Count) sys.Strands.Skin.Meshes[surf].FromOld(tri, bary, out an);
                    }
                    else if (surf >= 0) an = Ho(r);
                    else { p = V3(r); nn = new Vector3(F(r.ReadUInt16()), F(r.ReadUInt16()), F(r.ReadUInt16())); an.P = p; an.N = nn; }
                    float vol = r.ReadSingle();
                    int k = sys.Pools.Add(p, nn, surf, -1, an, vol, em, 0f, false);
                    ref Piece a = ref sys.Pools.A[k];
                    a.Age = F(r.ReadUInt16()); a.Put = F(r.ReadUInt16()); a.Height = F(r.ReadUInt16()); a.Fade = r.ReadByte() / 255f;
                    a.BubMax = F(r.ReadUInt16()); a.BubT = r.ReadByte() / 255f; a.Pop = r.ReadByte() / 255f;
                    a.BubAt = new Vector3(F(r.ReadUInt16()), 0f, F(r.ReadUInt16()));
                    a.Nd = Vector3.zero;
                    if (version >= 5) { a.Off = Hv(r); a.Nd = Hv(r); }
                    a.OwnCol = own; a.Col = col;
                    // pieces are put back in the order they were written, so numbers are places
                    a.Mate = mate;
                }
                for (int i = 0; i < sys.Pools.Count; i++)
                    if (sys.Pools.A[i].Alive && sys.Pools.A[i].Mate >= 0 && sys.Pools.A[i].Mate < sys.Pools.Count) sys.Pools.A[i].MateOrder = sys.Pools.A[sys.Pools.A[i].Mate].Order;
                if (version >= 3) Films(r, S, idx, to);
                while (r.BaseStream.Length - r.BaseStream.Position >= 8)
                {
                    int mark = r.ReadInt32();
                    if (mark == JuiceMark)
                    {
                        int jn = r.ReadInt32();
                        for (int i = 0; i < jn; i++)
                        {
                            int j = r.ReadUInt16();
                            byte what = r.ReadByte();         // older versions read it as yes or no
                            bool keep = what != 0;
                            float width = F(r.ReadUInt16());
                            if (j >= nc || idx[j] < 0) continue;
                            ref Node n = ref S.N[idx[j]];
                            // it does not age here: only marked as goo that turns see-through
                            if (keep) { n.Keep = true; n.Flies = what == 3; n.Width = n.R = width; } else n.FadeAt = 1e9f;
                        }
                        continue;
                    }
                    if (mark == EraMark) { LastEra = r.ReadInt32(); continue; }
                    if (mark == FillFrameMark || mark == DeepFrameMark || mark == TipFrameMark)
                    {
                        int fills = r.ReadInt32();
                        for (int i = 0; i < fills; i++)
                        {
                            int em = to(r.ReadSByte());
                            // a source that is gone: read past it
                            var f = em >= 0 && em < sys.Emitters.Count ? sys.Emitters[em].Fill : null;
                            if (f != null && f.Sim == null) f.Sim = new FillSim();
                            var sim = f != null ? f.Sim : new FillSim();
                            if (mark != FillFrameMark) sim.ReadFrameDeep(r, mark == TipFrameMark); else sim.ReadFrame(r);
                            if (f != null) f.InFrame = true;
                        }
                        continue;
                    }
                    if (mark == SwayFrameMark)
                    {
                        int skins = r.ReadInt32();
                        for (int i = 0; i < skins; i++)
                        {
                            int em = to(r.ReadSByte());
                            float big = r.ReadSingle();
                            if (em >= 0 && em < sys.Emitters.Count) sys.Emitters[em].Fill.Sway.Big = big;
                        }
                        continue;
                    }
                    if (mark != RainFrameMark) break;
                    int rn = r.ReadInt32();
                    for (int i = 0; i < rn; i++)
                    {
                        int j = r.ReadUInt16();
                        byte rain = r.ReadByte();
                        Vector3 v = Hv(r);
                        if (j < nc && idx[j] >= 0) { S.N[idx[j]].Rain = rain; S.N[idx[j]].V = v; }
                    }
                }
            }
        }
    }

    /// <summary>One pass of Timeline kept frame by frame, so scrubbing and exporting show exactly the same goo.</summary>
    internal class GooRecording
    {
        /// <summary>0.16.0: a mesh goo lay on while this was recorded, and its points as it was made.</summary>
        internal class Mark { public int Points, Corners; public Vector3[] Rest; }

        /// <summary>By the numbers frames carry: the meshes, each by its place in the list. A new one when one was swapped while recording.</summary>
        public readonly List<Dictionary<int, Mark>> Eras = new List<Dictionary<int, Mark>>();

        private int Era(GooSystem sys)
        {
            var ms = sys.Strands.Skin.Meshes;
            if (Eras.Count == 0) Eras.Add(new Dictionary<int, Mark>());
            var now = Eras[Eras.Count - 1];
            if (_seen.Length < ms.Count) _seen = new bool[ms.Count * 2];
            System.Array.Clear(_seen, 0, _seen.Length);
            for (int i = 0; i < sys.Strands.NCount; i++) if (sys.Strands.N[i].St == Ns.Stuck && sys.Strands.N[i].Surf >= 0) _seen[sys.Strands.N[i].Surf] = true;
            for (int i = 0; i < sys.Pools.Count; i++) if (sys.Pools.A[i].Alive && sys.Pools.A[i].Surf >= 0) _seen[sys.Pools.A[i].Surf] = true;
            for (int i = 0; i < ms.Count; i++)
            {
                if (!_seen[i] || !ms[i].Skinned) continue;
                Mark m;
                if (now.TryGetValue(i, out m))
                {
                    if (m.Points == ms[i].Points && m.Corners == ms[i].CornersNow) continue;
                    now = new Dictionary<int, Mark>(now);
                    Eras.Add(now);
                }
                now[i] = new Mark { Points = ms[i].Points, Corners = ms[i].CornersNow, Rest = ms[i].Rest };
            }
            return Eras.Count - 1;
        }

        private bool[] _seen = new bool[16];
        private readonly List<int> _off = new List<int>();
        private Dictionary<int, Mark> _by;
        private GooSystem _sys;
        private System.Action<int, int> _putNodes, _putPieces;

        /// <summary>Goo of the frame just shown that lay on a mesh of other points than now: tied to the same place of the mesh of now.</summary>
        private void OntoNow(GooSystem sys)
        {
            if (GooState.LastEra < 0 || GooState.LastEra >= Eras.Count) return;
            _by = Eras[GooState.LastEra];
            _off.Clear();
            var ms = sys.Strands.Skin.Meshes;
            foreach (var kv in _by)
                if (kv.Key < ms.Count && ms[kv.Key].Alive && ms[kv.Key].Points > 0 && (kv.Value.Points != ms[kv.Key].Points || kv.Value.Corners != ms[kv.Key].CornersNow) && kv.Value.Rest != null && ms[kv.Key].RestReady()) _off.Add(kv.Key);
            if (_off.Count == 0) return;
            _sys = sys;
            ParallelFor.Run(sys.Strands.NCount, _putNodes ?? (_putNodes = PutNodes), 64);
            ParallelFor.Run(sys.Pools.Count, _putPieces ?? (_putPieces = PutPieces), 64);
            _sys = null;
        }

        private void Onto(int surf, ref Anchor at)
        {
            Vector3 p, n;
            Anchor b;
            if (_off.Contains(surf) && SkinMesh.RestPlace(_by[surf].Rest, ref at, out p, out n) && _sys.Strands.Skin.Meshes[surf].AtRest(p, n, out b)) at = b;
        }

        private void PutNodes(int from, int to) { var N = _sys.Strands.N; for (int i = from; i < to; i++) if (N[i].St == Ns.Stuck && N[i].Surf >= 0) Onto(N[i].Surf, ref N[i].At); }
        private void PutPieces(int from, int to) { var A = _sys.Pools.A; for (int i = from; i < to; i++) if (A[i].Alive && A[i].Surf >= 0) Onto(A[i].Surf, ref A[i].At); }

        /// <summary>The eras as saved in a scene: each mesh's points once, 16 bits a number (2 m / 65535 = 0.03 mm).</summary>
        public byte[] WriteEras()
        {
            var ids = new Dictionary<Vector3[], int>();
            var all = new List<Vector3[]>();
            foreach (var e in Eras) foreach (var m in e.Values) if (m.Rest != null && !ids.ContainsKey(m.Rest)) { ids[m.Rest] = all.Count; all.Add(m.Rest); }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(1);
                w.Write(all.Count);
                foreach (var v in all)
                {
                    Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                    foreach (var p in v) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                    w.Write(v.Length);
                    for (int k = 0; k < 3; k++) { w.Write(lo[k]); w.Write(hi[k]); }
                    foreach (var p in v) for (int k = 0; k < 3; k++) w.Write((ushort)Mathf.RoundToInt(65535f * Mathf.InverseLerp(lo[k], hi[k], p[k])));
                }
                w.Write(Eras.Count);
                foreach (var e in Eras)
                {
                    w.Write(e.Count);
                    foreach (var kv in e) { w.Write(kv.Key); w.Write(kv.Value.Points); w.Write(kv.Value.Corners); w.Write(kv.Value.Rest != null ? ids[kv.Value.Rest] : -1); }
                }
                return ms.ToArray();
            }
        }

        public void ReadEras(byte[] bytes)
        {
            Eras.Clear();
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadInt32() != 1) return;
                var all = new List<Vector3[]>();
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    var v = new Vector3[r.ReadInt32()];
                    Vector3 lo = Vector3.zero, hi = lo;
                    for (int k = 0; k < 3; k++) { lo[k] = r.ReadSingle(); hi[k] = r.ReadSingle(); }
                    for (int j = 0; j < v.Length; j++) for (int k = 0; k < 3; k++) v[j][k] = Mathf.Lerp(lo[k], hi[k], r.ReadUInt16() / 65535f);
                    all.Add(v);
                }
                int c = r.ReadInt32();
                for (int i = 0; i < c; i++)
                {
                    var e = new Dictionary<int, Mark>();
                    int k = r.ReadInt32();
                    for (int j = 0; j < k; j++)
                    {
                        int at = r.ReadInt32();
                        var m = new Mark { Points = r.ReadInt32(), Corners = r.ReadInt32() };
                        int id = r.ReadInt32();
                        if (id >= 0 && id < all.Count) m.Rest = all[id];
                        e[at] = m;
                    }
                    Eras.Add(e);
                }
            }
        }

        public const float Fps = 60f;
        public readonly List<byte[]> Frames = new List<byte[]>();
        public bool Enabled = true, SaveInScene;
        public bool Recording;
        public int Prewarm = 1;
        public int[] Ids = new int[0];         // ids of the emitters, by the numbers the frames carry
        /// <summary>
        /// Seconds of seam blend (0 = none). The goo is recorded on past the end of the pass, into the next loop as if
        /// the loop went on (no clear at its start): Tail. The first seconds of the pass are drawn melting from that
        /// continuation of the last frame into the pass itself, so the end of the loop runs into its start without a jump.
        /// </summary>
        public float Blend = 0.5f;
        /// <summary>The same for piles that keep their size (up to the whole pass): they change slowly, so they may melt slowly.</summary>
        public float PileBlend = 1.5f;
        private float _blendS, _blendP;      // as recorded

        /// <summary>The two as text, for the scene. Without (a recording of an older version): one blend for all goo.</summary>
        public string Blends
        {
            get { var c = System.Globalization.CultureInfo.InvariantCulture; return _blendS.ToString("R", c) + ";" + _blendP.ToString("R", c); }
            set
            {
                _blendS = _blendP = 0f;
                var f = (value ?? "").Split(';');
                var c = System.Globalization.CultureInfo.InvariantCulture; var any = System.Globalization.NumberStyles.Float;
                float s, p;
                if (f.Length == 2 && float.TryParse(f[0], any, c, out s) && float.TryParse(f[1], any, c, out p)) { _blendS = s; _blendP = p; }
            }
        }

        public readonly List<byte[]> Tail = new List<byte[]>();
        private int _loops;
        private float _last = -1f;

        public bool Ready => !Recording && Frames.Count > 0;
        public long Bytes { get { long b = 0; foreach (var f in Frames) if (f != null) b += f.Length; foreach (var f in Tail) if (f != null) b += f.Length; return b; } }

        /// <summary>Seconds the kept pass lasts.</summary>
        public float Length => Frames.Count / Fps;

        /// <summary>Seconds over which the seam is blended in this recording.</summary>
        public float BlendTime => Tail.Count / Fps;

        /// <summary>The loop that ends the kept pass is starting: the goo carries on into the blend's tail, uncleared.</summary>
        public bool KeepsGoo => Recording && (Blend > 0f || _piles) && _loops == Prewarm && Frames.Count > 0;

        public void Drop()
        {
            Eras.Clear();
            Frames.Clear();
            Tail.Clear();
            Recording = false;
            Steady(false);
        }

        public void Start(GooSystem sys)
        {
            if (!TimelineClock.Installed) return;
            Eras.Clear();
            Frames.Clear();
            Tail.Clear();
            Ids = sys.Emitters.ConvertAll(e => e.Id).ToArray();
            Recording = true;
            _loops = 0;
            _last = -1f;
            _piles = sys.Emitters.Exists(e => e.Keep > 0f) && PileBlend > 0f;
            if (sys.Emitters.Exists(e => e.Keep > 0f))
            {
                // from the pile that lies there: only the goo of other sources goes
                sys.BackToLive();
                foreach (var e in sys.Emitters)
                    if (e.Keep <= 0f) { sys.Strands.ClearEmitter(e.Index, sys.ProtectPaint); sys.Pools.ClearEmitter(e.Index, sys.ProtectPaint); e.Reset(); e.Fill.Clear(0f); }
            }
            else
            {
                sys.ForgetLive();
                sys.Strands.Clear(sys.ProtectPaint);
                sys.Pools.Clear(sys.ProtectPaint);
                foreach (var e in sys.Emitters) { e.Reset(); e.Fill.Clear(0f); }
            }
            TimelineClock.Restart();
        }

        private bool _piles;

        public bool Playing(GooSystem sys) => Ready && Enabled && TimelineClock.Installed;

        /// <summary>After each frame: keeps it while recording.</summary>
        public void Take(GooSystem sys)
        {
            if (!Recording) return;
            Steady(TimelineClock.IsPlaying);
            if (!TimelineClock.IsPlaying) return;
            float t = TimelineClock.PlaybackTime;
            if (_last >= 0f && t < _last - 0.02f) _loops++;
            _last = t;
            // a moment just before the end is the first frame of the next loop, not one more of this
            int loops = _loops, end = Mathf.RoundToInt(TimelineClock.Duration * Fps);
            if (end > 0 && Mathf.RoundToInt(t * Fps) >= end)
            {
                // a pass that starts cleared has not been cleared yet at that moment
                if (loops < Prewarm && !_piles) return;
                loops++; t = 0f;
            }
            if (loops < Prewarm) return;
            if (loops > Prewarm)
            {
                // on into the next loop for the blend: at most half the pass
                _blendS = Mathf.Min(Blend, Frames.Count / Fps * 0.5f);
                _blendP = _piles ? Mathf.Max(_blendS, Mathf.Min(PileBlend, (Frames.Count - 1) / Fps)) : _blendS;
                float most = Mathf.Max(_blendS, _blendP);
                if (loops == Prewarm + 1 && t < most - 0.5f / Fps)
                {
                    int j = Mathf.RoundToInt(t * Fps);
                    while (Tail.Count <= j) Tail.Add(null);
                    Tail[j] = GooState.Frame(sys, Era(sys));
                    return;
                }
                Recording = false;
                Steady(false);
                Missing = Frames.FindAll(f => f == null).Count + Tail.FindAll(f => f == null).Count;
                Fill(Frames);
                Fill(Tail);
                return;
            }
            int i = Mathf.RoundToInt(t * Fps);
            while (Frames.Count <= i) Frames.Add(null);
            Frames[i] = GooState.Frame(sys, Era(sys));
            if (Ids.Length != sys.Emitters.Count) Ids = sys.Emitters.ConvertAll(e => e.Id).ToArray();
        }

        /// <summary>Frames the game skipped get their neighbour's.</summary>
        private static void Fill(List<byte[]> frames)
        {
            byte[] last = null;
            for (int i = 0; i < frames.Count; i++) { if (frames[i] != null) last = frames[i]; else frames[i] = last; }
            last = null;
            for (int i = frames.Count - 1; i >= 0; i--) { if (frames[i] != null) last = frames[i]; else frames[i] = last; }
            if (last == null) frames.Clear();
        }

        private bool _steady;

        /// <summary>While it records, each frame is exactly 1/60 s however long it takes: a hitch would lose frames of the loop.</summary>
        private void Steady(bool on)
        {
            if (on == _steady) return;
            if (on && Time.captureFramerate != 0) return;            // an export does this already
            if (on) Time.captureFramerate = (int)Fps;
            else if (Time.captureFramerate == (int)Fps) Time.captureFramerate = 0;
            _steady = on;
        }

        public int Missing;      // frames the game skipped while this was recorded

        private int Index(float t) => Mathf.Clamp(Mathf.RoundToInt(Within(t) * Fps), 0, Frames.Count - 1);

        /// <summary>The last half frame of the loop shows the first frame of the next, not the last one twice.</summary>
        private float Within(float t) => Frames.Count > 1 && Mathf.RoundToInt(t * Fps) >= Frames.Count && Mathf.Abs(Frames.Count - TimelineClock.Duration * Fps) < 0.6f ? 0f : t;

        public void Show(GooSystem sys)
        {
            int i = Index(TimelineClock.PlaybackTime);
            if (Frames[i] == null) return;
            Put(sys, Frames[i]);
            sys.Present();
        }

        /// <summary>One recorded state, put where the characters are now.</summary>
        public void Put(GooSystem sys, byte[] frame)
        {
            GooState.Show(sys, frame, GooState.FrameVersion, Ids);
            sys.PlaceSurfaces(0f, true);
            OntoNow(sys);
            sys.Strands.FollowSkin();
            sys.Pools.FollowSkin(sys.Strands.Skin);
            sys.Strands.Lengths();
        }

        /// <summary>
        /// At `t` in the seam: the pass's own frame, drawn at `w`, and the continuation of the pass's last frame, at 1 - w.
        /// </summary>
        public bool Blending(float t, out float w, out float wp, out byte[] pass, out byte[] tail)
        {
            w = wp = 1f; pass = tail = null;
            if (Recording || Tail.Count == 0 || Frames.Count == 0) return false;
            float T = BlendTime;
            t = Within(t);
            int j = Mathf.RoundToInt(t * Fps);
            if (t >= T || j >= Tail.Count) return false;
            pass = Frames[Index(t)]; tail = Tail[j];
            if (pass == null || tail == null) return false;
            // eased, so neither picture comes or goes with a kink
            float s = _blendP > 0f ? _blendS : T, l = _blendP > 0f ? _blendP : T;
            w = s > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / s)) : 1f;
            wp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / l));
            return true;
        }
    }
}
