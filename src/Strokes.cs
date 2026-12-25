// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.19.0: the last strokes of the brush, to take them back one by one. What a stroke painted carries its number
    /// (Node.Stroke, Piece.Stroke), also when it is divided or runs into a heap; what it rubbed out is kept here.
    /// </summary>
    internal class StrokeLog
    {
        private const int Most = 20;

        private struct Blob { public Node N; public Emitter Em; }
        private struct Lump { public Piece P; public Emitter Em; }
        private struct Cut { public int A, B; public Link L; }      // A, B: the blobs' own numbers (Node.Uid)

        private class Stroke
        {
            public int Id, Made;
            public string What;
            public GooPair Pair;
            public bool Water;                                  // it changed the shape of painted puddles
            public Emitter Puddle, From;                        // the puddle source it made, and the source selected before
            public readonly List<Blob> Blobs = new List<Blob>();
            public readonly List<Lump> Lumps = new List<Lump>();
            public readonly List<Cut> Cuts = new List<Cut>();
            public readonly HashSet<int> Pairs = new HashSet<int>();     // two-point strings the eraser cut
        }

        private readonly List<Stroke> _done = new List<Stroke>();
        private readonly HashSet<int> _gone = new HashSet<int>();
        private Stroke _now;
        private int _next = 1;

        public int Count => _done.Count;
        public string Last => _done.Count > 0 ? _done[_done.Count - 1].What : null;
        public bool Open => _now != null;

        public void Clear() { _done.Clear(); _now = null; }

        public void Begin(StrandSolver S, string what)
        {
            End(S);
            _now = new Stroke { Id = _next++, What = what, Made = S.StrokeMade };
        }

        /// <summary>What is made from now on belongs to the open stroke, or no longer does.</summary>
        public void Mark(StrandSolver S, bool on) { S.StrokeNow = on && _now != null ? _now.Id : 0; }

        public void Made(GooPair p) { if (_now != null) _now.Pair = p; }

        /// <summary>The number of the open stroke; 0: none is open.</summary>
        public int NowId => _now != null ? _now.Id : 0;
        /// <summary>0.20.0: the open stroke painted or rubbed out water.</summary>
        public void Water() { if (_now != null) _now.Water = true; }
        /// <summary>0.20.0: the open stroke began a puddle, a source on a folder of its own.</summary>
        public void Puddle(Emitter made, Emitter from) { if (_now != null) { _now.Puddle = made; _now.From = from; _now.Water = true; } }
        /// <summary>The source that was selected before the puddle that Undo just took away was made.</summary>
        public Emitter Back;

        /// <summary>The puddle a stroke made goes with the stroke, and its folder, unless something else is on that now.</summary>
        private static void Unmake(GooSystem sys, Emitter e)
        {
            if (!sys.Emitters.Contains(e) || e.Shape.Dabs.Count > 0) return;
            var folder = Place.Lookup(e.Src.Key) as Studio.OCIFolder;
            int key = e.Src.Key;
            sys.RemoveEmitter(e);
            if (folder == null || folder.name != e.Name || folder.treeNodeObject == null || folder.treeNodeObject.childCount > 0) return;
            foreach (var o in sys.Emitters) if (o.Src.Key == key || o.Second.Key == key) return;
            Studio.Studio.DeleteNode(folder.treeNodeObject);
        }

        /// <summary>The stroke is done. One that did nothing is not kept.</summary>
        public void End(StrandSolver S)
        {
            S.StrokeNow = 0;
            var s = _now;
            _now = null;
            if (s == null) return;
            if (S.StrokeMade == s.Made && s.Pair == null && s.Blobs.Count == 0 && s.Lumps.Count == 0 && s.Pairs.Count == 0 && !s.Water) return;
            _done.Add(s);
            if (_done.Count > Most) _done.RemoveAt(0);
        }

        /// <summary>The eraser is about to take these blobs: they are kept, and what they were tied to.</summary>
        public void Erasing(GooSystem sys, List<int> nodes)
        {
            if (_now == null || nodes.Count == 0) return;
            var S = sys.Strands;
            _gone.Clear();
            foreach (int i in nodes)
            {
                // a two-point string is not put back blob by blob: it joins again
                if (S.N[i].Pair != 0) { _now.Pairs.Add(GooPair.IdOf(S.N[i].Pair)); continue; }
                _gone.Add(i);
                _now.Blobs.Add(new Blob { N = S.N[i], Em = Of(sys, S.N[i].Em) });
            }
            for (int l = 0; l < S.LCount; l++)
            {
                if (!S.L[l].Alive || S.L[l].Sheet) continue;
                int a = S.L[l].A, b = S.L[l].B;
                if (!_gone.Contains(a) && !_gone.Contains(b)) continue;
                if (S.N[a].St == Ns.Dead || S.N[b].St == Ns.Dead) continue;
                _now.Cuts.Add(new Cut { A = S.N[a].Uid, B = S.N[b].Uid, L = S.L[l] });
            }
        }

        public void Erasing(GooSystem sys, ref Piece p)
        {
            if (_now != null) _now.Lumps.Add(new Lump { P = p, Em = Of(sys, p.Em) });
        }

        private static Emitter Of(GooSystem sys, int em) => em >= 0 && em < sys.Emitters.Count ? sys.Emitters[em] : null;

        /// <summary>Its place among the sources now; -2: it is gone.</summary>
        private static int Now(GooSystem sys, Emitter e, int em)
        {
            if (em < 0) return -1;
            int at = e != null ? sys.Emitters.IndexOf(e) : -1;
            return at < 0 ? -2 : at;
        }

        private static bool There(StrandSolver S, int surf) => surf < 0 || (surf < S.Skin.Meshes.Count && S.Skin.Meshes[surf].Alive);

        /// <summary>Takes the last stroke back: what it painted goes, what it rubbed out returns to its place. What it was, or null.</summary>
        public string Undo(GooSystem sys)
        {
            var S = sys.Strands;
            End(S);
            Back = null;
            if (_done.Count == 0) return null;
            var s = _done[_done.Count - 1];
            _done.RemoveAt(_done.Count - 1);
            if (s.Pair != null && sys.Pairs.List.Contains(s.Pair)) sys.Pairs.Remove(sys, s.Pair);
            for (int i = 0; i < S.NCount; i++) if (S.N[i].Stroke == s.Id) S.KillNode(i);
            for (int i = 0; i < sys.Pools.Count; i++) if (sys.Pools.A[i].Alive && sys.Pools.A[i].Stroke == s.Id) sys.Pools.Kill(i);
            if (s.Water) foreach (var e in sys.Emitters) e.Shape.Undo(s.Id);
            if (s.Puddle != null) { Back = s.From; Unmake(sys, s.Puddle); }
            foreach (int id in s.Pairs) { var p = sys.Pairs.ById(id); if (p != null) p.JoinAll = true; }
            S.DropDead();
            if (s.Blobs.Count > 0) PutBack(sys, s);
            foreach (var l in s.Lumps)
            {
                int em = Now(sys, l.Em, l.P.Em);
                if (em > -2 && There(S, l.P.Surf)) sys.Pools.PutBack(l.P, em);
            }
            S.Recount();
            S.Lengths();
            return s.What;
        }

        private void PutBack(GooSystem sys, Stroke s)
        {
            var S = sys.Strands;
            var at = new Dictionary<int, int>();
            if (s.Cuts.Count > 0) for (int i = 0; i < S.NCount; i++) if (S.N[i].St != Ns.Dead) at[S.N[i].Uid] = i;
            bool was = S.Unlimited;
            S.Unlimited = true;
            try
            {
                foreach (var b in s.Blobs)
                {
                    int em = Now(sys, b.Em, b.N.Em);
                    if (em == -2 || !There(S, b.N.Surf)) continue;
                    int i = S.NewNode(b.N.P, Vector3.zero, b.N.Vol, em, b.N.Life);
                    if (i < 0) break;
                    var n = b.N;
                    n.Em = (sbyte)em;
                    n.O = n.P; n.V = Vector3.zero;
                    n.Mate = -1; n.Holder = -1;
                    S.N[i] = n;
                    at[n.Uid] = i;
                }
            }
            finally { S.Unlimited = was; }
            foreach (var c in s.Cuts)
            {
                int a, b;
                if (!at.TryGetValue(c.A, out a) || !at.TryGetValue(c.B, out b)) continue;
                int l = S.NewLink(a, b, c.L.Rest, c.L.Web);
                if (l >= 0) S.L[l].Hold = Mathf.Max(0.1f, c.L.Hold);
            }
        }

        /// <summary>A mesh was swapped for another (BubbleBody): what was rubbed out on it goes to the same place of the new one.</summary>
        public void Refit(StrandSolver S, int surf)
        {
            foreach (var s in _done) Refit(S, surf, s);
            if (_now != null) Refit(S, surf, _now);
        }

        private static void Refit(StrandSolver S, int surf, Stroke s)
        {
            for (int k = s.Blobs.Count - 1; k >= 0; k--)
            {
                var b = s.Blobs[k];
                if (b.N.St != Ns.Stuck || b.N.Surf != surf) continue;
                if (Refit(S, surf, ref b.N.At, b.N.P, b.N.N)) s.Blobs[k] = b; else s.Blobs.RemoveAt(k);
            }
            for (int k = s.Lumps.Count - 1; k >= 0; k--)
            {
                var l = s.Lumps[k];
                if (l.P.Surf != surf) continue;
                if (Refit(S, surf, ref l.P.At, l.P.P, l.P.N)) s.Lumps[k] = l; else s.Lumps.RemoveAt(k);
            }
        }

        private static bool Refit(StrandSolver S, int surf, ref Anchor at, Vector3 p, Vector3 n)
        {
            if (S.Skin.Carry(surf, ref at)) return true;
            GooHit h;
            if (!S.Skin.ClosestOn(surf, p, 0.015f, n, out h)) return false;
            at = h.At;
            return true;
        }
    }

    /// <summary>
    /// 0.19.0: Studio undoes on Ctrl+Z too (the last move of an object). While the key takes back a stroke of the brush,
    /// Studio's own undo is left out.
    /// </summary>
    internal static class StudioUndo
    {
        public static void Hook()
        {
            try
            {
                var m = AccessTools.Method(typeof(Studio.UndoRedoManager), "Undo");
                new Harmony(GooPlugin.Guid + ".undo").Patch(m, new HarmonyMethod(typeof(StudioUndo), nameof(Before)));
            }
            catch (System.Exception x) { GooPlugin.Log.LogWarning("Ctrl+Z on a brush stroke also undoes in Studio: " + x.Message); }
        }

        private static bool Before()
        {
            var w = GooWindow.Instance;
            return w == null || !w.TakesUndo;
        }
    }
}
