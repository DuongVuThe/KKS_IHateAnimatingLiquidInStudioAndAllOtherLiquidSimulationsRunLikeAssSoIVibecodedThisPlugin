// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// The item whose material an emitter's goo is drawn with.
    ///
    /// The item's shared material is used itself, not a copy: whatever MaterialEditor changes on the item (shader,
    /// colour, textures, sliders) is on the goo at once, and MaterialEditor saves it with the item. Only which item
    /// and which of its materials is kept here.
    /// </summary>
    internal class ShaderSource
    {
        public int Key = -1;
        public string MaterialName = "";      // "" = the first one
        public string Problem = "";

        private Material _mat;
        private float _look;

        public bool IsSet => Key >= 0;

        public void Set(ObjectCtrlInfo oci)
        {
            Key = oci is OCIItem ? Place.KeyOf(oci) : -1;
            MaterialName = "";
            _mat = null;
            _look = 0f;
        }

        private static string Clean(string n) => n == null ? "" : n.Replace("(Instance)", "").Replace("(Clone)", "").Trim();

        public List<string> Names()
        {
            var l = new List<string>();
            foreach (var m in Materials()) { string n = Clean(m.name); if (!l.Contains(n)) l.Add(n); }
            return l;
        }

        private IEnumerable<Material> Materials()
        {
            var item = Place.Lookup(Key) as OCIItem;
            if (item == null || item.objectItem == null) yield break;
            foreach (var r in item.objectItem.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null) yield return m;
        }

        /// <summary>The material now, or null when there is none to use (the goo then draws itself the built-in way).</summary>
        public Material Current()
        {
            if (!IsSet) { Problem = "no item picked"; return null; }
            // MaterialEditor may swap in a new material object at any time
            if (_mat != null && Time.realtimeSinceStartup < _look) return _mat;
            _look = Time.realtimeSinceStartup + 0.1f;
            _mat = null;
            foreach (var m in Materials())
                if (MaterialName == "" || Clean(m.name) == MaterialName) { _mat = m; break; }
            Problem = _mat != null ? "" : Place.Lookup(Key) == null ? "the item is gone" : "the item has no such material";
            return _mat;
        }
    }
}
