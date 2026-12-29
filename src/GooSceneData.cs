// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExtensibleSaveFormat;
using KKAPI.Studio.SaveLoad;
using KKAPI.Utilities;
using Studio;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Emitters, settings and the goo itself, saved with the scene. Objects are stored by their scene key and
    /// mapped through the loaded-items table, so an imported scene's goo lands on the imported items.
    /// Numbers are stored by name: a file from an older or newer version keeps what both know.
    /// </summary>
    internal class GooSceneData : SceneCustomFunctionController
    {
        private const int Format = 1;

        protected override void OnSceneSave()
        {
            var sys = GooSystem.Instance;
            if (sys == null || (sys.Emitters.Count == 0 && sys.Strands.Alive == 0 && sys.Pools.Alive == 0))
            {
                SetExtendedData(null);
                return;
            }
            var data = new PluginData { version = Format };
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Format);
                WriteFloats(w, SceneNumbers(sys));
                // for versions before 0.5.0, which have one list for all goo: every item some goo lands on
                var union = new List<int>(sys.ExtraObjects);
                foreach (var e in sys.Emitters) foreach (int k in e.Surfaces) if (!union.Contains(k)) union.Add(k);
                w.Write(union.Count);
                foreach (int k in union) w.Write(k);
                w.Write(sys.Emitters.Count);
                foreach (var e in sys.Emitters)
                {
                    w.Write(e.Id);
                    w.Write(e.Name ?? "");
                    var d = new Dictionary<string, float>();
                    foreach (var p in Params.All) d[p.Key] = e.P[(int)p.Id];
                    WriteFloats(w, d);
                    WritePlace(w, e.Src); WritePlace(w, e.Second);
                    w.Write(e.Shader.Key); w.Write(e.Shader.MaterialName ?? "");
                }
                var picks = new Dictionary<int, HashSet<string>>(sys.Picked);
                foreach (var e in sys.Emitters) foreach (var kv in e.Picked) if (!picks.ContainsKey(kv.Key)) picks[kv.Key] = kv.Value;
                WritePicked(w, picks);
                // 0.5.0: what each source has for itself (older versions stop reading before this)
                w.Write(PerSource);
                w.Write(1);
                WriteList(w, sys.ExtraObjects, sys.Picked);
                foreach (var e in sys.Emitters)
                {
                    WriteFloats(w, SourceNumbers(e));
                    WriteList(w, e.Surfaces, e.Picked);
                }
                data.data["setup"] = ms.ToArray();
            }
            // 0.13.0: the movements fade bursts are keyed from (a line each: the source's id, then the setup)
            var strokes = sys.Emitters.Where(e => e.Strokes.IsSet).Select(e => e.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + e.Strokes.Write()).ToArray();
            if (strokes.Length > 0) data.data["strokes"] = string.Join("\n", strokes);
            // 0.22.0: what goo only lands on from outside: a line each, the source's id (-1: the scene's own list), then the
            // Studio keys; and the piles that keep their size: the source's id, then m3
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var outside = sys.Emitters.Where(e => e.Outside.Count > 0).Select(e => Keys(e.Id, e.Outside)).ToList();
            if (sys.Outside.Count > 0) outside.Add(Keys(-1, sys.Outside));
            if (outside.Count > 0) data.data["outside"] = string.Join("\n", outside.ToArray());
            var piles = sys.Emitters.Where(e => e.Keep > 0f).Select(e => e.Id.ToString(inv) + "\t" + e.Keep.ToString("R", inv)).ToArray();
            if (piles.Length > 0) data.data["piles"] = string.Join("\n", piles);
            data.data["pileblend"] = sys.Rec.PileBlend;
            // 0.20.0: the shapes of painted puddles: the source's id, then the brush's touches
            var shapes = sys.Emitters.Where(e => e.Shape.HasWater).ToList();
            if (shapes.Count > 0)
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms))
                {
                    w.Write(shapes.Count);
                    foreach (var e in shapes) { var b = e.Shape.Write(); w.Write(e.Id); w.Write(b.Length); w.Write(b); }
                    w.Flush();
                    data.data["puddles"] = ms.ToArray();
                }
            data.data["goo"] = sys.SaveState();
            if (sys.Rec.Ready && sys.Rec.SaveInScene)
            {
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms))
                {
                    w.Write(sys.Rec.Frames.Count);
                    foreach (var f in sys.Rec.Frames) { w.Write(f.Length); w.Write(f); }
                    // 0.5.0: the seam blend and its tail (older versions stop reading before this)
                    w.Write(sys.Rec.Blend);
                    w.Write(sys.Rec.Tail.Count);
                    foreach (var f in sys.Rec.Tail) { w.Write(f.Length); w.Write(f); }
                    data.data["recording"] = ms.ToArray();
                    data.data["recver"] = GooState.FrameVersion;
                    data.data["recems"] = string.Join(",", sys.Rec.Ids.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                    data.data["recblend"] = sys.Rec.Blends;
                    // which mesh each number in the frames means
                    data.data["recrest"] = sys.Rec.WriteEras();
                    data.data["recmeshes"] = string.Join("\n", sys.Strands.Skin.Meshes.Select(m => (m.Rend != null ? m.OwnerKey : -1) + "|" + m.Path).ToArray());
                }
            }
            SetExtendedData(data);
        }

        protected override void OnSceneLoad(SceneOperationKind operation, ReadOnlyDictionary<int, ObjectCtrlInfo> loadedItems)
        {
            var sys = GooSystem.Instance;
            if (sys == null) return;
            if (operation != SceneOperationKind.Import) sys.RemoveAll();
            if (operation != SceneOperationKind.Import) { _load++; sys.Loading = false; }
            if (operation == SceneOperationKind.Clear) return;
            var data = GetExtendedData();
            object raw;
            if (data == null || !data.data.TryGetValue("setup", out raw) || !(raw is byte[])) return;
            System.Func<int, int> map = k =>
            {
                ObjectCtrlInfo o;
                return k >= 0 && loadedItems != null && loadedItems.TryGetValue(k, out o) && o?.objectInfo != null ? o.objectInfo.dicKey : -1;
            };
            bool import = operation == SceneOperationKind.Import;
            var ids = new Dictionary<int, int>();
            try
            {
                using (var r = new BinaryReader(new MemoryStream((byte[])raw)))
                {
                    if (r.ReadInt32() > Format) { GooPlugin.Log.LogWarning("Goo saved by a newer version."); return; }
                    var nums = ReadFloats(r);
                    if (!import) ApplyNumbers(sys, nums);
                    int n = r.ReadInt32();
                    var fileKeys = new List<int>();
                    var filePicked = new Dictionary<int, HashSet<string>>();
                    var made = new List<Emitter>();
                    for (int i = 0; i < n; i++)
                    {
                        int k = map(r.ReadInt32());
                        if (k >= 0 && !fileKeys.Contains(k)) fileKeys.Add(k);
                        if (k >= 0 && !sys.ExtraObjects.Contains(k)) sys.ExtraObjects.Add(k);
                    }
                    n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        int id = r.ReadInt32();
                        var e = sys.AddEmitter(sys.ById(id) == null ? id : -1);
                        string name = r.ReadString();
                        var d = ReadFloats(r);
                        Place a = ReadPlace(r, map), b = ReadPlace(r, map);
                        int sk = map(r.ReadInt32());
                        string mat = r.ReadString();
                        made.Add(e);
                        if (e == null) continue;
                        ids[id] = e.Id;
                        e.Name = name;
                        // what older versions did not know is off, so their scenes look as they did
                        if (!d.ContainsKey(Pm.BurstJoin.ToString())) e.P[(int)Pm.BurstJoin] = 0f;
                        // 0.12.0: a puddle saved round before then was an exact oval
                        if (!d.ContainsKey(Pm.PudUneven.ToString())) e.P[(int)Pm.PudUneven] = 0f;
                        // 0.18.0: a puddle was a flat film that nothing splashed out of
                        float kind;
                        if (!d.ContainsKey(Pm.PudDepth.ToString()) && d.TryGetValue(Pm.Kind.ToString(), out kind) && kind > 1.5f) e.P[(int)Pm.PudDepth] = e.P[(int)Pm.PudFoam] = e.P[(int)Pm.PudSplash] = 0f;
                        // 0.13.0: a fade burst was ordinary goo before
                        if (!d.ContainsKey(Pm.FbKeep.ToString())) e.P[(int)Pm.FbKeep] = 0f;
                        // 0.24.0: a fill was a flat slice before
                        if (!d.ContainsKey(Pm.FsDepth.ToString())) e.P[(int)Pm.FsDepth] = 0f;
                        foreach (var p in Params.All) { float v; if (d.TryGetValue(p.Key, out v)) e.P[(int)p.Id] = v; }
                        a.CopyTo(e.Src); b.CopyTo(e.Second);
                        e.Shader.Key = sk; e.Shader.MaterialName = mat;
                    }
                    // from 0.3 on: single meshes of items
                    if (r.BaseStream.Position < r.BaseStream.Length)
                    {
                        n = r.ReadInt32();
                        for (int i = 0; i < n; i++)
                        {
                            int k = map(r.ReadInt32()), c = r.ReadInt32();
                            var set = new HashSet<string>();
                            for (int j = 0; j < c; j++) set.Add(r.ReadString());
                            if (k >= 0) { sys.Picked[k] = set; filePicked[k] = set; }
                        }
                    }
                    // from 0.5.0 on: each source's own look, clearing, limit and surfaces
                    bool own = r.BaseStream.Position < r.BaseStream.Length && r.ReadString() == PerSource;
                    if (own)
                    {
                        r.ReadInt32();
                        var keys = new List<int>(); var picked = new Dictionary<int, HashSet<string>>();
                        ReadList(r, map, keys, picked);
                        if (!import) { sys.ExtraObjects.Clear(); sys.ExtraObjects.AddRange(keys); sys.Picked.Clear(); foreach (var kv in picked) sys.Picked[kv.Key] = kv.Value; }
                        foreach (var e in made)
                        {
                            var d = ReadFloats(r);
                            keys = new List<int>(); picked = new Dictionary<int, HashSet<string>>();
                            ReadList(r, map, keys, picked);
                            if (e == null) continue;
                            ApplySource(e, d);
                            e.TakeSurfaces(keys, picked, null);
                        }
                    }
                    else
                    {
                        // a scene of an older version: each source has what the scene had for all goo
                        foreach (var e in made)
                        {
                            if (e == null) continue;
                            ApplySource(e, ScenewideAsSource(nums));
                            e.TakeSurfaces(fileKeys, filePicked, null);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                GooPlugin.Log.LogError("Could not read the saved goo: " + ex);
                return;
            }
            object st;
            if (data.data.TryGetValue("strokes", out st) && st is string)
                foreach (var line in ((string)st).Split('\n'))
                {
                    int tab = line.IndexOf('\t'), id;
                    if (tab < 0 || !int.TryParse(line.Substring(0, tab), out id) || !ids.ContainsKey(id)) continue;
                    var e = sys.ById(ids[id]);
                    var s = StrokeSetup.Read(line.Substring(tab + 1), map);
                    if (e != null && s != null) e.Strokes = s;
                }
            object ou;
            if (data.data.TryGetValue("outside", out ou) && ou is string)
                foreach (var line in ((string)ou).Split('\n'))
                {
                    var f = line.Split('\t');
                    int id, k;
                    if (!int.TryParse(f[0], out id) || (id < 0 && import)) continue;
                    var e = id >= 0 && ids.ContainsKey(id) ? sys.ById(ids[id]) : null;
                    if (id >= 0 && e == null) continue;
                    for (int i = 1; i < f.Length; i++) if (int.TryParse(f[i], out k) && map(k) >= 0) sys.OutsideOf(e).Add(map(k));
                }
            object pl;
            if (data.data.TryGetValue("piles", out pl) && pl is string)
                foreach (var line in ((string)pl).Split('\n'))
                {
                    int tab = line.IndexOf('\t'), id; float v;
                    if (tab < 0 || !int.TryParse(line.Substring(0, tab), out id) || !ids.ContainsKey(id)) continue;
                    var e = sys.ById(ids[id]);
                    if (e != null && float.TryParse(line.Substring(tab + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) e.Keep = Mathf.Max(0f, v);
                }
            if (!import && data.data.TryGetValue("pileblend", out pl)) sys.Rec.PileBlend = System.Convert.ToSingle(pl);
            object pu;
            if (data.data.TryGetValue("puddles", out pu) && pu is byte[])
                try
                {
                    using (var r = new BinaryReader(new MemoryStream((byte[])pu)))
                        for (int i = r.ReadInt32(); i > 0; i--)
                        {
                            int id = r.ReadInt32(), at;
                            var b = r.ReadBytes(r.ReadInt32());
                            var e = ids.TryGetValue(id, out at) ? sys.ById(at) : null;
                            if (e != null) e.Shape.Read(b);
                        }
                }
                catch (System.Exception ex) { GooPlugin.Log.LogError("Could not read the painted puddles: " + ex); }
            if (import) return;
            object goo, rec, recm;
            data.data.TryGetValue("goo", out goo);
            data.data.TryGetValue("recording", out rec);
            data.data.TryGetValue("recmeshes", out recm);
            object ver;
            int recver = data.data.TryGetValue("recver", out ver) ? System.Convert.ToInt32(ver) : 1;
            object rece;
            data.data.TryGetValue("recems", out rece);
            object recr;
            data.data.TryGetValue("recrest", out recr);
            object recb;
            data.data.TryGetValue("recblend", out recb);
            sys.Rec.Blends = recb as string;
            StartCoroutine(Later(goo as byte[], rec as byte[], recr as byte[], recm as string, rece as string, recver, map, ids, ++_load));
        }

        private static string Keys(int id, HashSet<int> keys)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return id.ToString(inv) + "\t" + string.Join("\t", keys.Select(k => k.ToString(inv)).ToArray());
        }

        private static int _load;       // loads so far: one that is overtaken by the next gives up

        protected override void OnObjectDeleted(ObjectCtrlInfo objectCtrlInfo)
        {
            GooSystem.Instance?.Deleted(Place.KeyOf(objectCtrlInfo));
        }

        /// <summary>Items finish building over the frames after the load event.</summary>
        private static IEnumerator Later(byte[] goo, byte[] rec, byte[] recr, string recm, string rece, int recver, System.Func<int, int> map, Dictionary<int, int> ids, int load)
        {
            var sys = GooSystem.Instance;
            sys.Loading = true;
            for (int i = 0; i < 12; i++) yield return null;
            if (load != _load) yield break;
            sys.RefreshSurfaces();
            foreach (var e in sys.Emitters) e.Evaluate(1f / 60f);
            // the recording first: it puts the meshes into its own order
            try { if (rec != null) ReadRecording(sys, rec, recr, recm, rece, recver, map, ids); }
            catch (System.Exception ex)
            {
                sys.Rec.Drop();
                GooPlugin.Log.LogError("Could not read the saved recording: " + ex);
            }
            try { if (goo != null) GooState.Read(sys, goo, map, id => ids.ContainsKey(id) ? ids[id] : id); }
            catch (System.Exception ex) { GooPlugin.Log.LogError("Could not put the saved goo back: " + ex); }
            finally { sys.Loading = false; }
            GooPlugin.Log.LogInfo("Goo restored: " + sys.Emitters.Count + " emitter(s), " + sys.Strands.Alive + " blobs, " + sys.Pools.Alive + " pool pieces.");
        }

        private static void ReadRecording(GooSystem sys, byte[] rec, byte[] rests, string meshes, string ems, int recver, System.Func<int, int> map, Dictionary<int, int> ids)
        {
            if (recver > GooState.FrameVersion) { GooPlugin.Log.LogWarning("Goo recorded by a newer version."); return; }
            // the frames carry mesh numbers: the meshes must get the same numbers again
            if (!string.IsNullOrEmpty(meshes))
            {
                var list = sys.Strands.Skin.Meshes;
                var sorted = new List<SkinMesh>();
                foreach (var line in meshes.Split('\n'))
                {
                    int bar = line.IndexOf('|');
                    int key = map(int.Parse(line.Substring(0, bar)));
                    string path = line.Substring(bar + 1);
                    sorted.Add(list.FirstOrDefault(x => x.Rend != null && x.OwnerKey == key && x.Path == path && !sorted.Contains(x)) ?? new SkinMesh(null));
                }
                foreach (var m in list) if (!sorted.Contains(m)) sorted.Add(m);
                for (int i = 0; i < sys.Strands.NCount; i++)
                    if (sys.Strands.N[i].Surf >= 0) sys.Strands.N[i].Surf = sorted.IndexOf(list[sys.Strands.N[i].Surf]);
                for (int i = 0; i < sys.Pools.Count; i++)
                    if (sys.Pools.A[i].Surf >= 0) sys.Pools.A[i].Surf = sorted.IndexOf(list[sys.Pools.A[i].Surf]);
                list.Clear();
                list.AddRange(sorted);
            }
            using (var r = new BinaryReader(new MemoryStream(rec)))
            {
                int n = r.ReadInt32();
                sys.Rec.Drop();
                // which emitter each number in the frames means; before 0.4 the scene's own order
                var order = string.IsNullOrEmpty(ems) ? ids.Keys.ToList() : ems.Split(',').Select(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToList();
                sys.Rec.Ids = order.Select(x => ids.ContainsKey(x) ? ids[x] : x).ToArray();
                if (recver < 2)
                    foreach (var m in sys.Strands.Skin.Meshes)
                        if (m.Alive) { m.Users++; m.Frame(sys.Strands.Skin.MostOf(m), true, true); }
                for (int i = 0; i < n; i++)
                {
                    var f = r.ReadBytes(r.ReadInt32());
                    sys.Rec.Frames.Add(recver < GooState.FrameVersion ? GooState.Convert(sys, f, recver) : f);
                }
                // a recording of an older version has no blend
                if (r.BaseStream.Position < r.BaseStream.Length)
                {
                    sys.Rec.Blend = r.ReadSingle();
                    int t = r.ReadInt32();
                    for (int i = 0; i < t; i++)
                    {
                        var f = r.ReadBytes(r.ReadInt32());
                        sys.Rec.Tail.Add(recver < GooState.FrameVersion ? GooState.Convert(sys, f, recver) : f);
                    }
                }
                if (rests != null) sys.Rec.ReadEras(rests);
                sys.Rec.SaveInScene = true;
            }
        }

        // ------------------------------------------------------------------ pieces

        private static readonly FieldInfo[] LookFields = typeof(GooLook).GetFields(BindingFlags.Instance | BindingFlags.Public);

        private static void LookNumbers(GooLook look, Dictionary<string, float> d)
        {
            foreach (var f in LookFields)
            {
                if (f.FieldType == typeof(float)) d["look." + f.Name] = (float)f.GetValue(look);
                else if (f.FieldType == typeof(Color))
                {
                    var c = (Color)f.GetValue(look);
                    d["look." + f.Name + ".r"] = c.r; d["look." + f.Name + ".g"] = c.g; d["look." + f.Name + ".b"] = c.b;
                }
            }
        }

        private static void ApplyLook(GooLook look, Dictionary<string, float> d)
        {
            foreach (var f in LookFields)
            {
                float v, g, b;
                if (f.FieldType == typeof(float)) { if (d.TryGetValue("look." + f.Name, out v)) f.SetValue(look, v); }
                else if (f.FieldType == typeof(Color) && d.TryGetValue("look." + f.Name + ".r", out v) && d.TryGetValue("look." + f.Name + ".g", out g) && d.TryGetValue("look." + f.Name + ".b", out b))
                    f.SetValue(look, new Color(v, g, b, 1f));
            }
        }

        private static Dictionary<string, float> SceneNumbers(GooSystem s)
        {
            var d = new Dictionary<string, float>();
            LookNumbers(s.Look, d);
            d["frozen"] = s.Frozen ? 1 : 0; d["floor"] = s.FloorOn ? 1 : 0; d["floory"] = s.FloorY; d["planes"] = s.UsePlanes ? 1 : 0;
            d["clearloop"] = s.ClearAtLoop ? 1 : 0; d["protect"] = s.ProtectPaint ? 1 : 0; d["clearfade"] = s.ClearFade; d["speed"] = s.SimSpeed; d["followscale"] = s.FollowScale ? 1 : 0; d["lod"] = s.Lod ? 1 : 0; d["maxblobs"] = s.Strands.MaxNodes; d["detail"] = s.Strands.Skin.Detail;
            return d;
        }

        private static void ApplyNumbers(GooSystem s, Dictionary<string, float> d)
        {
            ApplyLook(s.Look, d);
            System.Func<string, float, float> n = (k, v) => d.ContainsKey(k) ? d[k] : v;
            s.Frozen = n("frozen", 0) > 0.5f; s.FloorOn = n("floor", 1) > 0.5f; s.FloorY = n("floory", 0); s.UsePlanes = n("planes", 1) > 0.5f;
            s.ClearAtLoop = n("clearloop", 0) > 0.5f; s.ProtectPaint = n("protect", 1) > 0.5f; s.ClearFade = n("clearfade", 0); s.SimSpeed = n("speed", 1); s.FollowScale = n("followscale", 1) > 0.5f; s.Lod = n("lod", 1) > 0.5f; s.Strands.MaxNodes = Mathf.Clamp((int)n("maxblobs", 1200), 200, StrandSolver.HardMax); s.Strands.Skin.Detail = Mathf.Clamp((int)n("detail", 1), 0, 2);
        }

        private const string PerSource = "per-source";

        /// <summary>What a source has for itself, as numbers by name.</summary>
        private static Dictionary<string, float> SourceNumbers(Emitter e)
        {
            var d = new Dictionary<string, float>();
            LookNumbers(e.Look, d);
            d["clearloop"] = e.ClearAtLoop ? 1 : 0; d["clearfade"] = e.ClearFade; d["maxblobs"] = e.MaxBlobs;
            d["floor"] = e.FloorOn ? 1 : 0; d["planes"] = e.UsePlanes ? 1 : 0;
            return d;
        }

        private static void ApplySource(Emitter e, Dictionary<string, float> d)
        {
            ApplyLook(e.Look, d);
            // 0.17.0: a saved FADE BURST gets the new flight (its new settings' defaults), and its highlights too
            if (!d.ContainsKey("look.Shine") && e[Pm.FbKeep] > 0.5f && e.Look.Glint > 0f) e.Look.Shine = 0.8f;
            System.Func<string, float, float> n = (k, v) => d.ContainsKey(k) ? d[k] : v;
            e.ClearAtLoop = n("clearloop", 0) > 0.5f; e.ClearFade = n("clearfade", 0);
            e.MaxBlobs = Mathf.Clamp((int)n("maxblobs", 1200), 200, StrandSolver.HardMax);
            e.FloorOn = n("floor", 1) > 0.5f; e.UsePlanes = n("planes", 1) > 0.5f;
        }

        /// <summary>A scene of an older version: what it had for all goo, as one source's numbers.</summary>
        private static Dictionary<string, float> ScenewideAsSource(Dictionary<string, float> scene) => scene;

        private static void WriteList(BinaryWriter w, List<int> keys, Dictionary<int, HashSet<string>> picked)
        {
            w.Write(keys.Count);
            foreach (int k in keys) w.Write(k);
            WritePicked(w, picked);
        }

        private static void WritePicked(BinaryWriter w, Dictionary<int, HashSet<string>> picked)
        {
            w.Write(picked.Count);
            foreach (var kv in picked)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Count);
                foreach (var path in kv.Value) w.Write(path);
            }
        }

        private static void ReadList(BinaryReader r, System.Func<int, int> map, List<int> keys, Dictionary<int, HashSet<string>> picked)
        {
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) { int k = map(r.ReadInt32()); if (k >= 0 && !keys.Contains(k)) keys.Add(k); }
            n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                int k = map(r.ReadInt32()), c = r.ReadInt32();
                var set = new HashSet<string>();
                for (int j = 0; j < c; j++) set.Add(r.ReadString());
                if (k >= 0) picked[k] = set;
            }
        }

        private static void WriteFloats(BinaryWriter w, Dictionary<string, float> d)
        {
            w.Write(d.Count);
            foreach (var kv in d) { w.Write(kv.Key); w.Write(kv.Value); }
        }

        private static Dictionary<string, float> ReadFloats(BinaryReader r)
        {
            var d = new Dictionary<string, float>();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) { string k = r.ReadString(); d[k] = r.ReadSingle(); }
            return d;
        }

        private static void WritePlace(BinaryWriter w, Place p)
        {
            w.Write(p.Key); w.Write(p.Axis);
            w.Write(p.Offset.x); w.Write(p.Offset.y); w.Write(p.Offset.z); w.Write(p.Pitch); w.Write(p.Yaw);
        }

        private static Place ReadPlace(BinaryReader r, System.Func<int, int> map)
        {
            var p = new Place { Key = r.ReadInt32(), Axis = r.ReadInt32() };
            p.Offset = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            p.Pitch = r.ReadSingle(); p.Yaw = r.ReadSingle();
            p.Key = map(p.Key);
            return p;
        }
    }
}
