// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Linq;
using KKAPI.Studio;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    // 0.20.1: GUILayout without its garbage
    using GUILayout = Lay;
    using static Lay;

    /// <summary>The list of meshes in the Surfaces tab: what selected objects, or all in the scene, are made of, to tick what goo lands on.</summary>
    internal class MeshScan
    {
        internal class Row
        {
            public string Path, Group, Name;
            public int Tris;
            public bool On, Shown;
        }

        internal class Thing
        {
            public int Key;
            public string Name;
            public bool Chara, Open;
            public bool[] Groups = new bool[MeshFinder.Groups.Length];      // ticked as a group: also holds after a change of outfit
            public readonly List<Row> Rows = new List<Row>();
        }

        internal readonly List<Thing> Things = new List<Thing>();
        private string _find = "";
        private Vector2 _scroll;

        public bool Any => Things.Count > 0;
        public int Meshes => Things.Sum(t => t.Rows.Count);

        public void Close() { Things.Clear(); }

        public void Selected(GooSystem sys) { Read(sys, StudioAPI.GetSelectedObjects().Where(MeshFinder.Usable), true); }

        public void Scene(GooSystem sys)
        {
            var dic = Singleton<Studio.Studio>.Instance?.dicObjectCtrl;
            if (dic != null) Read(sys, dic.Values.Where(MeshFinder.Usable).ToList(), false);
        }

        private void Read(GooSystem sys, IEnumerable<ObjectCtrlInfo> objects, bool tick)
        {
            Things.Clear();
            _scroll = Vector2.zero;
            MeshFinder.ReadRoots();
            foreach (var o in objects)
            {
                int key = Place.KeyOf(o);
                var t = new Thing { Key = key, Name = Place.NameOf(key), Chara = o is OCIChar };
                // what is picked already shows as ticked
                // of the source open in the window
                var em = GooWindow.Selected;
                bool known = sys.SurfacesOf(em).Contains(key);
                HashSet<string> picked;
                sys.PickedOf(em).TryGetValue(key, out picked);
                if (picked == null && t.Chara && (known || tick)) picked = MeshFinder.Usual;
                for (int g = 0; g < t.Groups.Length && t.Chara; g++) t.Groups[g] = picked != null && picked.Contains(MeshFinder.Groups[g]);
                foreach (var f in MeshFinder.Of(o))
                {
                    var smr = f.Rend as SkinnedMeshRenderer;
                    var mf = smr == null ? f.Rend.GetComponent<MeshFilter>() : null;
                    var m = smr != null ? smr.sharedMesh : mf != null ? mf.sharedMesh : null;
                    if (m == null) continue;
                    int n = 0;
                    for (int i = 0; i < m.subMeshCount; i++) n += (int)m.GetIndexCount(i) / 3;
                    var r = new Row { Path = f.Path, Group = f.Group, Name = f.Rend.name, Tris = n, Shown = f.Rend.enabled && f.Rend.gameObject.activeInHierarchy };
                    if (known) r.On = picked == null || picked.Contains(r.Path) || (r.Group != "" && picked.Contains(r.Group));
                    else r.On = tick && (t.Chara ? picked != null && picked.Contains(r.Group) : r.Shown);
                    t.Rows.Add(r);
                }
                if (t.Rows.Count == 0) continue;
                t.Rows.Sort((a, b) => b.Tris.CompareTo(a.Tris));
                Things.Add(t);
            }
            if (Things.Count == 1) Things[0].Open = true;
        }

        public void TickAll(bool on)
        {
            foreach (var t in Things) TickThing(t, on);
        }

        private bool Matches(Row r) => _find == "" || r.Name.IndexOf(_find, System.StringComparison.OrdinalIgnoreCase) >= 0;

        internal void TickThing(Thing t, bool on)
        {
            foreach (var r in t.Rows) if (Matches(r)) Tick(t, r, on);
            if (_find == "" && t.Chara) for (int g = 0; g < t.Groups.Length; g++) t.Groups[g] = on;
        }

        internal void Tick(Thing t, Row r, bool on)
        {
            r.On = on;
            int g = System.Array.IndexOf(MeshFinder.Groups, r.Group);
            // one of a group taken out: the others stay, but as single meshes
            if (!on && g >= 0) t.Groups[g] = false;
        }

        internal void TickGroup(Thing t, int g, bool on)
        {
            t.Groups[g] = on;
            foreach (var r in t.Rows) if (r.Group == MeshFinder.Groups[g]) r.On = on;
        }

        /// <summary>What is ticked is what goo lands on from now on. Says what it did.</summary>
        public string Add(GooSystem sys)
        {
            int objects = 0, meshes = 0;
            foreach (var t in Things)
            {
                var set = new HashSet<string>();
                for (int g = 0; g < t.Groups.Length && t.Chara; g++) if (t.Groups[g]) set.Add(MeshFinder.Groups[g]);
                foreach (var r in t.Rows) if (r.On) { meshes++; if (r.Group == "" || !set.Contains(r.Group)) set.Add(r.Path); }
                if (set.Count == 0) continue;
                objects++;
                sys.AddSurface(t.Key, !t.Chara && t.Rows.All(r => r.On) ? null : set, GooWindow.Selected);
            }
            Things.Clear();
            return objects == 0 ? "Nothing was ticked." : meshes + " meshes of " + objects + " object" + (objects == 1 ? "" : "s") + " added.";
        }

        public static string Say(HashSet<string> pick, bool chara)
        {
            if (pick == null && chara) pick = MeshFinder.Usual;
            if (pick == null) return "all of it";
            var l = new List<string>();
            for (int g = 0; g < MeshFinder.Groups.Length; g++) if (pick.Contains(MeshFinder.Groups[g])) l.Add(MeshFinder.GroupNames[g]);
            int n = pick.Count(p => !p.StartsWith("@"));
            if (n > 0) l.Add(n + " mesh" + (n == 1 ? "" : "es"));
            return string.Join(", ", l.ToArray());
        }

        // ------------------------------------------------------------------ drawing

        private const float H = 22f;
        private readonly List<KeyValuePair<Thing, Row>> _lines = new List<KeyValuePair<Thing, Row>>();

        /// <summary>Only the lines in view are drawn: a whole scene can have thousands.</summary>
        public void Draw(GUIStyle on, GUIStyle dim, GUIStyle warn)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Find", GUILayout.Width(34));
            _find = GUILayout.TextField(_find, GUILayout.Width(160));
            int ticked = Things.Sum(t => t.Rows.Count(r => r.On));
            GUILayout.Label(Things.Count + " objects, " + Meshes + " meshes, " + ticked + " ticked", ticked > 400 ? warn : dim);
            GUILayout.EndHorizontal();

            if (Event.current.type == EventType.Layout)
            {
                _lines.Clear();
                foreach (var t in Things)
                {
                    if (_find != "" && !t.Rows.Any(Matches)) continue;
                    _lines.Add(new KeyValuePair<Thing, Row>(t, null));
                    if (t.Open || _find != "") foreach (var r in t.Rows) if (Matches(r)) _lines.Add(new KeyValuePair<Thing, Row>(t, r));
                }
            }
            float view = Mathf.Min(260f, _lines.Count * H + 8f);
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(view));
            var all = GUILayoutUtility.GetRect(10f, _lines.Count * H, GUILayout.ExpandWidth(true));
            int first = Mathf.Max(0, (int)(_scroll.y / H) - 1), last = Mathf.Min(_lines.Count, first + (int)(view / H) + 3);
            for (int i = first; i < last; i++)
            {
                var q = new Rect(all.x, all.y + i * H, all.width, H);
                var t = _lines[i].Key;
                var r = _lines[i].Value;
                if (r != null)
                {
                    bool now = GUI.Toggle(new Rect(q.x + 34f, q.y, q.width - 34f, H), r.On, " " + r.Name + "  (" + r.Tris + " triangles" + (r.Shown ? "" : ", hidden now") + (r.Group != "" ? ", " + MeshFinder.GroupNames[System.Array.IndexOf(MeshFinder.Groups, r.Group)] : "") + ")");
                    if (now != r.On) Tick(t, r, now);
                    continue;
                }
                if (GUI.Button(new Rect(q.x, q.y, 22f, H - 2f), t.Open ? "-" : "+")) t.Open = !t.Open;
                int n = t.Rows.Count(x => x.On);
                float w = t.Chara ? 170f : q.width - 30f;
                bool some = GUI.Toggle(new Rect(q.x + 26f, q.y, w, H), n > 0, " " + t.Name + "  (" + n + " of " + t.Rows.Count + ")");
                if (some != n > 0) TickThing(t, some);
                if (!t.Chara) continue;
                float gw = (q.width - 200f) / t.Groups.Length;
                for (int g = 0; g < t.Groups.Length; g++)
                    if (GUI.Button(new Rect(q.x + 198f + g * gw, q.y, gw - 2f, H - 2f), MeshFinder.GroupNames[g], t.Groups[g] ? on : GUI.skin.button)) TickGroup(t, g, !t.Groups[g]);
            }
            GUILayout.EndScrollView();
        }
    }
}
