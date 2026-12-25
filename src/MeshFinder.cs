// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    internal struct FoundMesh
    {
        public Renderer Rend;
        public string Path;          // under the object; the second of the same path ends in #2
        public string Group;         // of a character: one of MeshFinder.Groups. Of an item: ""
    }

    /// <summary>
    /// The meshes of items and characters.
    ///
    /// A mesh belongs to the nearest Studio object above it: Studio parents objects inside each other, so an item in
    /// a character's hand hangs under the character's bones and still is an object of its own.
    /// </summary>
    internal static class MeshFinder
    {
        public static readonly string[] Groups = { "@body", "@face", "@hair", "@clothes", "@acc" };
        public static readonly string[] GroupNames = { "Body", "Face", "Hair", "Clothes", "Accessories" };
        /// <summary>What a character collides with when nothing was picked.</summary>
        public static readonly HashSet<string> Usual = new HashSet<string> { "@body", "@clothes" };

        /// <summary>Items and characters.</summary>
        public static bool Usable(ObjectCtrlInfo oci) => oci is OCIItem || oci is OCIChar;

        public static ChaControl Chara(ObjectCtrlInfo oci) => (oci as OCIChar)?.charInfo;

        public static Transform RootOf(ObjectCtrlInfo oci)
        {
            var c = oci as OCIChar;
            if (c != null) return c.charInfo != null ? c.charInfo.transform : null;
            return oci is OCIItem ? oci.guideObject?.transformTarget : null;
        }

        private static readonly HashSet<Transform> _roots = new HashSet<Transform>();

        /// <summary>Where each object in the scene begins. Before a round of Of().</summary>
        public static void ReadRoots()
        {
            _roots.Clear();
            var dic = Singleton<Studio.Studio>.Instance?.dicObjectCtrl;
            if (dic == null) return;
            foreach (var kv in dic)
            {
                var t = RootOf(kv.Value);
                if (t == null) t = kv.Value.guideObject?.transformTarget;
                if (t != null) _roots.Add(t);
            }
        }

        private static bool Mine(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (t == root) return true;
                if (_roots.Contains(t)) return false;
            }
            return false;
        }

        // never a surface: drawn lines, eyes, and the stand-ins the game uses for shadows and silhouettes
        private static readonly string[] Not = { "shadow", "silhouette", "simple", "noseline", "eyeline", "mayuge", "hitomi", "sirome", "namida", "tooth", "o_gag" };

        private static bool Surface(string name)
        {
            foreach (var n in Not) if (name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        public static List<FoundMesh> Of(ObjectCtrlInfo oci)
        {
            var l = new List<FoundMesh>();
            var root = RootOf(oci);
            if (root == null) return l;
            var cha = Chara(oci);
            var seen = new Dictionary<string, int>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer || r is MeshRenderer) || r.name.StartsWith("stringgoo") || !Mine(r.transform, root)) continue;
                string group = "";
                if (cha != null)
                {
                    group = GroupOf(cha, r);
                    if (group == null) continue;
                }
                string path = Place.PathFrom(root, r.transform);
                int n;
                seen.TryGetValue(path, out n);
                seen[path] = ++n;
                if (n > 1) path += "#" + n;
                l.Add(new FoundMesh { Rend = r, Path = path, Group = group });
            }
            return l;
        }

        private static string GroupOf(ChaControl c, Renderer r)
        {
            if (r == c.rendFace) return "@face";
            if (!Surface(r.name) || r == c.rendSimpleBody || r == c.rendSimpleTongue) return null;
            var t = r.transform;
            if (Under(t, c.objClothes)) return "@clothes";
            if (Under(t, c.objAccessory)) return "@acc";
            if (Under(t, c.objHair)) return "@hair";
            // the rest of a head is eyes, lines and the inside of the mouth
            if (c.objHead != null && t.IsChildOf(c.objHead.transform)) return null;
            if (c.objBody != null && t.IsChildOf(c.objBody.transform)) return "@body";
            return null;
        }

        private static bool Under(Transform t, GameObject[] gs)
        {
            if (gs == null) return false;
            foreach (var g in gs) if (g != null && t.IsChildOf(g.transform)) return true;
            return false;
        }

        /// <summary>Changes when the character gets another body, head, hair, piece of clothing or accessory.</summary>
        public static int Outfit(ChaControl c)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + (c.objBody != null ? c.objBody.GetInstanceID() : 0);
                h = h * 31 + (c.objHead != null ? c.objHead.GetInstanceID() : 0);
                h = Add(h, c.objHair); h = Add(h, c.objClothes); h = Add(h, c.objAccessory);
                return h;
            }
        }

        private static int Add(int h, GameObject[] gs)
        {
            unchecked
            {
                if (gs != null) foreach (var g in gs) h = h * 31 + (g != null ? g.GetInstanceID() : 0);
                return h;
            }
        }
    }
}
