// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// Named sets of numbers, two kinds: physics (how an emitter's goo moves) and shader (its colour and the built-in
    /// look of all goo). The built-in ones, and the user's own in text files. Never an object.
    /// </summary>
    internal static class GooPresets
    {
        private static string PhysicsFile => Path.Combine(BepInEx.Paths.ConfigPath, "StringGoo.presets.txt");
        private static string ShaderFile => Path.Combine(BepInEx.Paths.ConfigPath, "StringGoo.shaders.txt");
        private static readonly Dictionary<string, Dictionary<string, float>> Own = new Dictionary<string, Dictionary<string, float>>();
        private static readonly Dictionary<string, Dictionary<string, float>> OwnLooks = new Dictionary<string, Dictionary<string, float>>();
        private static bool _loaded;

        public static readonly Dictionary<string, Dictionary<string, float>> BuiltIn = new Dictionary<string, Dictionary<string, float>>();
        public static readonly Dictionary<string, Dictionary<string, float>> BuiltInLooks = new Dictionary<string, Dictionary<string, float>>();

        /// <summary>A physics preset leaves these alone: pouring on or off, and what a shader preset holds.</summary>
        private static bool Physics(ParamDef p) => p.Id != Pm.Emitting && p.Id != Pm.Kind && p.Group != "Colour" && p.Group != "Shader" && p.Group != "Puddle" && p.Group != "Waves" && p.Group != "Ocean" && p.Group != "Fill shape" && p.Group != "Balloon skin" && p.Group != "Rain power" && p.Group != "Rain colour" && p.Group != "Foam look";

        private static bool IsColour(string key) => key == "ColR" || key == "ColG" || key == "ColB" || key == "Clear";

        // ------------------------------------------------------------------ built in

        /// <summary>A physics preset: what is not named is the default.</summary>
        private static void B(string name, params object[] kv)
        {
            var d = new Dictionary<string, float>();
            foreach (var p in Params.All) if (Physics(p)) d[p.Key] = p.Default;
            var look = new Dictionary<string, float>();
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                var def = Params.All[(int)(Pm)kv[i]];
                float v = Mathf.Clamp(System.Convert.ToSingle(kv[i + 1], CultureInfo.InvariantCulture), def.Min, def.Max);
                if (Physics(def)) d[def.Key] = v; else if (IsColour(def.Key)) look[def.Key] = v;
            }
            BuiltIn[name] = d;
            // the colours of the presets from before 0.4.4 are shader presets of the same name now
            if (look.Count > 0) L(name, look);
        }

        /// <summary>A shader preset: a colour (may be empty) and a look, from the default look with these changes.</summary>
        private static void L(string name, Dictionary<string, float> colour, System.Action<GooLook> change = null)
        {
            var k = new GooLook();
            change?.Invoke(k);
            var d = new Dictionary<string, float>(colour);
            k.ToNumbers(d);
            BuiltInLooks[name] = d;
        }

        private static Dictionary<string, float> Col(float r, float g, float b, float clear) =>
            new Dictionary<string, float> { { "ColR", r }, { "ColG", g }, { "ColB", b }, { "Clear", clear } };

        static GooPresets()
        {
            // looks only: the colour of each goo stays
            L("Anime", new Dictionary<string, float>(), k => k.Preset(0));
            L("Ink", new Dictionary<string, float>(), k => k.Preset(1));
            L("Soft glossy", new Dictionary<string, float>(), k => k.Preset(2));
            L("Milky white", Col(1f, 0.97f, 0.9f, 0.2f), k => { k.AlphaHead = 0.98f; k.AlphaTail = 0.6f; k.Shade = 0.6f; k.Spec = 0.6f; k.SpecSize = 0.05f; k.EdgeSoft = 0.12f; k.Fresnel = 0.25f; });
            L("Fresh glossy", Col(0.98f, 0.98f, 0.96f, 0.35f), k => { k.AlphaHead = 0.95f; k.AlphaTail = 0.4f; k.Spec = 1f; k.SpecSize = 0.025f; k.Shade = 0.75f; k.Fresnel = 0.45f; k.Relief = 11f; });
            L("Clear wet", Col(0.95f, 0.97f, 1f, 0.85f), k => { k.AlphaHead = 0.6f; k.AlphaTail = 0.25f; k.Fresnel = 0.6f; k.Spec = 1f; k.SpecSize = 0.02f; k.Shade = 0.4f; k.Light = 0.5f; });
            L("Lotion cream", Col(1f, 0.98f, 0.94f, 0.05f), k => { k.AlphaHead = 1f; k.AlphaTail = 0.85f; k.Spec = 0.25f; k.SpecSize = 0.08f; k.Shade = 0.8f; k.EdgeSoft = 0.1f; k.Fresnel = 0.1f; });
            L("Folded cream", Col(0.80f, 0.753f, 0.631f, 0f), k => { k.AlphaHead = k.AlphaTail = 1f; k.Fresnel = 0f; k.Spec = 1f; k.SpecSize = 0.05f; k.SpecCol = new Color(0.99f, 0.95f, 0.9f); k.Shade = 1f; k.ShadeCol = new Color(0.765f, 0.70f, 0.59f); k.Light = 0f; });
            L("Manga white", Col(1f, 1f, 1f, 0.1f), k => { k.Preset(1); k.LineWidth = 1.8f; });

            // physics; the colours given here become the shader preset of the same name
            // 0.10.0: rain and shower (for sources of the Rain kind), and a look for water
            L("Water", Col(0.82f, 0.9f, 1f, 0.9f), k => { k.AlphaHead = 0.55f; k.AlphaTail = 0.25f; k.Fresnel = 0.65f; k.Spec = 1f; k.SpecSize = 0.018f; k.Shade = 0.35f; k.Light = 0.55f; k.Relief = 12f; });
            B("Rain", Pm.Runny, 1f, Pm.Gravity, 9.8f, Pm.AirDrag, 0.2f, Pm.Thickness, 0.002f, Pm.PoolOn, 0f, Pm.Bubbles, 0f, Pm.Web, 0f, Pm.Slide, 3f, Pm.Grip, 0.2f,
                Pm.RainX, 1.2f, Pm.RainZ, 1.2f, Pm.RainRate, 150f, Pm.RainSize, 0.0012f, Pm.RainSpeed, 2.5f, Pm.RainSpread, 3f, Pm.RainStreak, 1f,
                Pm.SplashLife, 0.3f, Pm.SprSize, 3f, Pm.SprAlpha, 0.8f, Pm.WetSize, 1.5f, Pm.WetPatchLife, 3f, Pm.WetAlpha, 0.5f, Pm.RainStick, 0f, Pm.WetLife, 4f);
            B("Shower", Pm.Runny, 1f, Pm.Gravity, 9.8f, Pm.AirDrag, 0.2f, Pm.Thickness, 0.0016f, Pm.PoolOn, 0f, Pm.Bubbles, 0f, Pm.Web, 0f, Pm.Slide, 4f, Pm.Grip, 0.15f,
                Pm.RainX, 0.15f, Pm.RainZ, 0.15f, Pm.RainRound, 1f, Pm.RainRate, 400f, Pm.RainSize, 0.0009f, Pm.RainSizeVary, 0.3f, Pm.RainSpeed, 3f, Pm.RainSpread, 12f, Pm.RainStreak, 0.6f,
                Pm.SplashLife, 0.25f, Pm.SprSize, 2f, Pm.SprAlpha, 0.7f, Pm.WetSize, 1f, Pm.WetPatchLife, 2f, Pm.WetAlpha, 0.45f, Pm.RainStick, 0f, Pm.WetLife, 3f);

            B("Honey", Pm.ColR, 1f, Pm.ColG, 0.66f, Pm.ColB, 0.12f, Pm.Clear, 0.6f, Pm.Stretch, 0.3f, Pm.Beads, 0.3f, Pm.Bubbles, 0.15f, Pm.StackHeight, 0.3f, Pm.Coil, 1f, Pm.Web, 0.15f);
            B("Syrup", Pm.ColR, 0.55f, Pm.ColG, 0.22f, Pm.ColB, 0.06f, Pm.Clear, 0.65f, Pm.Stretch, 0.55f, Pm.StackHeight, 0.15f, Pm.SpreadSpeed, 2.2f, Pm.SinkTime, 1f, Pm.Slide, 1.6f, Pm.Grip, 0.35f, Pm.Web, 0.1f, Pm.Bubbles, 0.1f);
            B("Slime", Pm.ColR, 0.35f, Pm.ColG, 0.95f, Pm.ColB, 0.25f, Pm.Clear, 0.45f, Pm.Thickness, 0.009f, Pm.Web, 1f, Pm.WebReach, 0.045f, Pm.Bubbles, 1.2f, Pm.Froth, 0.8f, Pm.Beads, 1f, Pm.StackHeight, 0.5f);
            B("Melted cheese", Pm.Thickness, 0.0055f, Pm.ColR, 1f, Pm.ColG, 0.8f, Pm.ColB, 0.28f, Pm.Clear, 0.05f, Pm.Stretch, 0.08f, Pm.Snap, 0.07f, Pm.Beads, 0.1f, Pm.Head, 0.4f, Pm.Strands, 14, Pm.Sag, 0.3f, Pm.MaxLength, 0.7f, Pm.Grip, 0.85f, Pm.Slide, 0.4f, Pm.StackHeight, 0.7f, Pm.Bubbles, 0.5f);
            B("Caramel", Pm.ColR, 0.82f, Pm.ColG, 0.46f, Pm.ColB, 0.14f, Pm.Clear, 0.15f, Pm.Stretch, 0.35f, Pm.StackHeight, 0.4f, Pm.Coil, 0.9f, Pm.Bubbles, 0.25f);
            B("Glue", Pm.Stretch, 0.18f, Pm.ColR, 0.97f, Pm.ColG, 0.97f, Pm.ColB, 0.95f, Pm.Clear, 0.4f, Pm.Thickness, 0.0045f, Pm.Strands, 10, Pm.Snap, 0.06f, Pm.Beads, 0.9f, Pm.Web, 0.7f);
            B("Paint drip", Pm.ColR, 0.85f, Pm.ColG, 0.1f, Pm.ColB, 0.12f, Pm.Clear, 0f, Pm.Stretch, 0.65f, Pm.Slide, 1.8f, Pm.Grip, 0.3f, Pm.Web, 0f, Pm.Bubbles, 0f, Pm.StackHeight, 0.1f, Pm.SpreadSpeed, 3f, Pm.SinkTime, 0.6f, Pm.OutletLength, 0.1f);
            B("Splash", Pm.ColR, 0.3f, Pm.ColG, 0.65f, Pm.ColB, 1f, Pm.Clear, 0.5f, Pm.BurstMl, 90f, Pm.BurstSpread, 70f, Pm.BurstSpeed, 2.8f, Pm.BurstFingers, 16f, Pm.Stretch, 0.5f, Pm.StackHeight, 0.12f, Pm.SpreadSpeed, 3f, Pm.SinkTime, 0.8f);
            B("Balloon pop", Pm.ColR, 0.95f, Pm.ColG, 0.25f, Pm.ColB, 0.5f, Pm.Clear, 0.1f, Pm.BurstMl, 120f, Pm.BurstSpread, 180f, Pm.BurstSpeed, 2f, Pm.BurstFingers, 26f, Pm.BurstHold, 0.15f, Pm.BurstDrops, 0.25f, Pm.Web, 0.8f);
            B("Slow spurt", Pm.ColR, 0.4f, Pm.ColG, 0.9f, Pm.ColB, 0.3f, Pm.Clear, 0.4f, Pm.Thickness, 0.008f, Pm.BurstMl, 80f, Pm.BurstSpread, 15f, Pm.BurstSpeed, 1.3f, Pm.BurstFingers, 8f, Pm.BurstHold, 0.5f, Pm.BurstDrops, 0f, Pm.BurstTime, 0.4f, Pm.Bubbles, 1f);
            B("Thick white", Pm.ColR, 1f, Pm.ColG, 0.96f, Pm.ColB, 0.83f, Pm.Clear, 0.25f, Pm.Thickness, 0.0042f, Pm.Speed, 1.8f, Pm.Wobble, 0.5f, Pm.Spread, 4f, Pm.Scatter, 0.1f,
                Pm.Pulses, 5, Pm.Interval, 0.5f, Pm.RopeTime, 0.18f, Pm.Fade, 0.5f, Pm.Vary, 0.4f,
                Pm.BurstMl, 26f, Pm.BurstSpeed, 1.5f, Pm.BurstSpread, 50f, Pm.BurstFingers, 10f, Pm.BurstUneven, 0.9f, Pm.BurstDrops, 0.04f, Pm.BurstDrop, 0.6f, Pm.BurstJoin, 0.1f, Pm.BurstHold, 0.2f,
                Pm.Stretch, 0.3f, Pm.Snap, 0.09f, Pm.Head, 1f, Pm.Beads, 0.8f, Pm.Web, 0.8f, Pm.WebCells, 0.9f, Pm.WebReach, 0.026f, Pm.LieWidth, 0.5f, Pm.Grip, 0.7f, Pm.Slide, 0.8f,
                Pm.Strands, 8, Pm.Sag, 0.25f, Pm.MaxLength, 0.35f, Pm.Bubbles, 0.12f, Pm.Lobes, 0.9f, Pm.StackHeight, 0.45f, Pm.Coil, 0.8f, Pm.SinkTime, 4f);
            B("Squirt bottle", Pm.ColR, 1f, Pm.ColG, 0.84f, Pm.ColB, 0.2f, Pm.Clear, 0f, Pm.Speed, 1.6f, Pm.Thickness, 0.004f, Pm.Pulses, 4, Pm.Wobble, 0.5f, Pm.Bubbles, 0f);

            // 0.4.4
            B("Thick cum", Pm.Thickness, 0.0055f, Pm.Speed, 1.4f, Pm.Rate, 1.4f, Pm.Wobble, 0.4f, Pm.Spread, 3f,
                Pm.Pulses, 5, Pm.Interval, 0.6f, Pm.RopeTime, 0.22f, Pm.Fade, 0.5f, Pm.Vary, 0.3f,
                Pm.BurstMl, 40f, Pm.BurstSpeed, 1.6f, Pm.BurstFingers, 8f, Pm.BurstJoin, 0.12f, Pm.BurstUneven, 0.7f,
                Pm.Stretch, 0.15f, Pm.Snap, 0.12f, Pm.Head, 1.3f, Pm.Beads, 0.5f, Pm.AirDrag, 0.6f,
                Pm.Grip, 0.85f, Pm.Slide, 0.4f, Pm.DripSize, 1.6f, Pm.Web, 0.5f, Pm.WebCells, 0.6f, Pm.LieWidth, 0.6f, Pm.MeltTime, 10f,
                Pm.StackHeight, 0.8f, Pm.SpreadSpeed, 0.5f, Pm.SinkTime, 6f, Pm.Coil, 0.9f, Pm.Lobes, 0.4f,
                Pm.Strands, 6, Pm.Sag, 0.2f, Pm.MaxLength, 0.25f, Pm.Bubbles, 0.1f);
            B("Runny cum", Pm.Thickness, 0.004f, Pm.Speed, 2f, Pm.Pulses, 4, Pm.Interval, 0.45f,
                Pm.BurstMl, 30f, Pm.BurstSpeed, 2.4f, Pm.BurstJoin, 0.05f,
                Pm.Stretch, 0.5f, Pm.Snap, 0.2f, Pm.Head, 0.6f, Pm.Beads, 1.2f, Pm.AirDrag, 0.3f,
                Pm.Grip, 0.35f, Pm.Slide, 1.6f, Pm.DripSize, 0.9f, Pm.Web, 0.2f, Pm.MeltTime, 2f,
                Pm.StackHeight, 0.15f, Pm.SpreadSpeed, 2.5f, Pm.SinkTime, 1.5f, Pm.Coil, 0.3f, Pm.Lobes, 1.2f,
                Pm.Strands, 4, Pm.Sag, 0.4f, Pm.MaxLength, 0.15f, Pm.Bubbles, 0.05f);
            B("Precum", Pm.Thickness, 0.0025f, Pm.Rate, 0.3f, Pm.Speed, 0.15f, Pm.OutletWidth, 0.002f, Pm.Pulses, 2,
                Pm.BurstMl, 6f, Pm.BurstSpeed, 1f,
                Pm.Gravity, 4f, Pm.Stretch, 0.85f, Pm.Snap, 0.04f, Pm.Head, 0.5f, Pm.Beads, 0.4f, Pm.AirDrag, 0.6f,
                Pm.Grip, 0.6f, Pm.Slide, 0.6f, Pm.DripSize, 0.8f, Pm.Web, 0.6f, Pm.WebReach, 0.04f, Pm.Bridge, 0.9f,
                Pm.StackHeight, 0.2f, Pm.SpreadSpeed, 1.5f,
                Pm.Strands, 3, Pm.Sag, 0.4f, Pm.MaxLength, 0.6f, Pm.ShotSpeed, 1f, Pm.Bubbles, 0f);
            B("Big load", Pm.Rate, 2.5f, Pm.Thickness, 0.0055f, Pm.Speed, 2.6f,
                Pm.Pulses, 8, Pm.Interval, 0.45f, Pm.RopeTime, 0.3f, Pm.Fade, 0.35f, Pm.Vary, 0.4f,
                Pm.BurstMl, 220f, Pm.BurstSpeed, 3.2f, Pm.BurstSpread, 55f, Pm.BurstFingers, 20f, Pm.BurstDrops, 0.12f, Pm.BurstJoin, 0.15f, Pm.BurstUneven, 0.7f,
                Pm.Stretch, 0.3f, Pm.Head, 1f, Pm.StackHeight, 0.6f, Pm.PoolLimit, 900f, Pm.Lobes, 0.9f,
                Pm.Strands, 10, Pm.MaxLength, 0.4f, Pm.Bubbles, 0.15f);
            B("Dribble", Pm.Speed, 0.25f, Pm.Rate, 1.2f, Pm.Pulse, 0.4f, Pm.PulseRate, 0.6f, Pm.OutletWidth, 0.003f, Pm.OutletLength, 0.006f, Pm.Thickness, 0.005f,
                Pm.Stretch, 0.4f, Pm.Snap, 0.08f, Pm.Head, 1.2f, Pm.DripSize, 1.3f, Pm.Grip, 0.75f, Pm.Slide, 0.6f, Pm.StackHeight, 0.5f);
            B("Drool", Pm.Thickness, 0.004f, Pm.Speed, 0.12f, Pm.Rate, 0.6f, Pm.Wobble, 0.4f,
                Pm.Gravity, 5f, Pm.Stretch, 0.7f, Pm.Snap, 0.05f, Pm.Head, 0.9f, Pm.Beads, 1.4f, Pm.AirDrag, 0.8f,
                Pm.Grip, 0.4f, Pm.Slide, 1.2f, Pm.DripSize, 0.9f, Pm.Web, 0.3f,
                Pm.StackHeight, 0.15f, Pm.SpreadSpeed, 2f,
                Pm.Strands, 5, Pm.Sag, 0.6f, Pm.MaxLength, 0.5f, Pm.Bubbles, 0.6f, Pm.BubbleSize, 0.6f, Pm.Froth, 0.6f);
            B("Lotion", Pm.Thickness, 0.006f, Pm.Speed, 1f,
                Pm.Stretch, 0.06f, Pm.Snap, 0.15f, Pm.Head, 1.5f, Pm.Beads, 0.1f,
                Pm.Grip, 0.9f, Pm.Slide, 0.25f, Pm.DripSize, 2f, Pm.Web, 0.1f, Pm.MeltTime, 20f,
                Pm.StackHeight, 1f, Pm.SpreadSpeed, 0.3f, Pm.SinkTime, 8f, Pm.Coil, 1.2f, Pm.Lobes, 0f,
                Pm.Strands, 3, Pm.MaxLength, 0.12f, Pm.Bubbles, 0.2f);
            B("Lube", Pm.Thickness, 0.004f, Pm.Speed, 1.2f,
                Pm.Stretch, 0.45f, Pm.Snap, 0.1f, Pm.Head, 0.4f, Pm.Beads, 0.6f,
                Pm.Grip, 0.1f, Pm.Slide, 2.8f, Pm.DripSize, 0.7f, Pm.Web, 0.15f, Pm.LieWidth, 0.8f, Pm.MeltTime, 1f,
                Pm.StackHeight, 0.08f, Pm.SpreadSpeed, 4f, Pm.SinkTime, 0.5f, Pm.Coil, 0.2f, Pm.Lobes, 0.6f,
                Pm.Strands, 6, Pm.Sag, 0.3f, Pm.MaxLength, 0.3f, Pm.Bubbles, 0.3f);
            B("Egg white", Pm.Thickness, 0.005f, Pm.Speed, 0.8f,
                Pm.Stretch, 0.8f, Pm.Snap, 0.04f, Pm.Head, 0.7f, Pm.Beads, 0.3f,
                Pm.Grip, 0.75f, Pm.Slide, 0.7f, Pm.Web, 1.2f, Pm.WebReach, 0.05f, Pm.Bridge, 1f, Pm.WebCells, 0.4f,
                Pm.StackHeight, 0.35f, Pm.SpreadSpeed, 1.2f,
                Pm.Strands, 12, Pm.Sag, 0.35f, Pm.MaxLength, 0.8f, Pm.Bubbles, 0.4f);
            B("Gel blobs", Pm.Thickness, 0.007f, Pm.Speed, 0.9f, Pm.Wobble, 0.1f,
                Pm.Stretch, 0.03f, Pm.Snap, 0.3f, Pm.Head, 2f, Pm.Beads, 0.05f,
                Pm.Grip, 0.95f, Pm.Slide, 0.15f, Pm.DripSize, 2.5f, Pm.Web, 0f, Pm.Bridge, 0.1f, Pm.MeltTime, 40f,
                Pm.StackHeight, 1.4f, Pm.SpreadSpeed, 0.15f, Pm.SinkTime, 12f, Pm.Coil, 0.2f, Pm.Lobes, 0f,
                Pm.Strands, 2, Pm.MaxLength, 0.08f, Pm.Bubbles, 0.3f, Pm.BubbleSize, 1.5f);

            // 0.6.0: a thin liquid that runs and smears instead of stringing
            B("Blood", Pm.ColR, 0.42f, Pm.ColG, 0.02f, Pm.ColB, 0.03f, Pm.Clear, 0.1f,
                Pm.Thickness, 0.0035f, Pm.Speed, 1f, Pm.Wobble, 0.2f, Pm.Spread, 4f, Pm.Scatter, 0.3f,
                Pm.Pulses, 4, Pm.Interval, 0.6f, Pm.RopeTime, 0.15f, Pm.Fade, 0.4f, Pm.Vary, 0.3f,
                Pm.BurstMl, 30f, Pm.BurstSpeed, 3f, Pm.BurstSpread, 120f, Pm.BurstFingers, 12f, Pm.BurstDrops, 0.9f, Pm.BurstDrop, 0.6f, Pm.BurstJoin, 0f, Pm.BurstHold, 0.05f, Pm.BurstUneven, 0.8f,
                Pm.Runny, 1f, Pm.Stretch, 0.9f, Pm.Snap, 0.35f, Pm.Head, 1.2f, Pm.Beads, 2f, Pm.AirDrag, 0.3f,
                Pm.Grip, 0.05f, Pm.Slide, 6f, Pm.DripSize, 0.6f, Pm.Web, 0f, Pm.Bridge, 0f, Pm.WebCells, 0f, Pm.LieWidth, 0.3f, Pm.MeltTime, 0.3f,
                Pm.Smear, 0.7f, Pm.StreakLife, 60f,
                Pm.StackHeight, 0.05f, Pm.SpreadSpeed, 6f, Pm.SinkTime, 0.4f, Pm.Coil, 0f, Pm.EdgeThick, 0.3f, Pm.Lobes, 1f,
                Pm.Strands, 3, Pm.Sag, 0.5f, Pm.MaxLength, 0.1f, Pm.Bubbles, 0f, Pm.Froth, 0f);
            // 0.13.0: love juice, as drawn: thin, clear, hangs on; its FADE BURST keeps its shape
            B("Love juice", Pm.Thickness, 0.0022f, Pm.Rate, 0.4f, Pm.Speed, 0.2f, Pm.OutletWidth, 0.002f, Pm.Wobble, 0.6f,
                Pm.BurstMl, 6f, Pm.BurstSpeed, 1.2f, Pm.BurstSpread, 80f, Pm.BurstUneven, 0.6f, Pm.BurstFingers, 8f, Pm.BurstJoin, 0f,
                Pm.FadeAfter, 0.2f, Pm.FadeTime, 0.9f, Pm.FadeThrough, 1f, Pm.FbKeep, 1f, Pm.FbStrands, 7f, Pm.FbReach, 0.12f, Pm.FbThick, 0.0045f, Pm.FbVary, 0.7f, Pm.FbCrook, 0.75f, Pm.FbMiddle, 0.5f, Pm.FbOut, 0.15f, Pm.FbFall, 0.05f, Pm.FbDrops, 6f,
                Pm.Gravity, 4f, Pm.Stretch, 0.75f, Pm.Snap, 0.05f, Pm.Head, 0.8f, Pm.Beads, 0.8f, Pm.AirDrag, 0.6f,
                Pm.Grip, 0.75f, Pm.Slide, 0.5f, Pm.DripSize, 1f, Pm.Web, 0.3f, Pm.WebReach, 0.03f, Pm.Bridge, 0.9f, Pm.MeltTime, 20f,
                Pm.StackHeight, 0.1f, Pm.SpreadSpeed, 2f, Pm.Strands, 4, Pm.Sag, 0.3f, Pm.MaxLength, 0.3f, Pm.Bubbles, 0f, Pm.Froth, 0f);
            L("Love juice", Col(0.96f, 0.98f, 1f, 0.95f), k =>
            {
                k.AlphaHead = 0.5f; k.AlphaTail = 0.35f; k.Fresnel = 0.3f; k.Shade = 0.1f; k.Spec = 1f; k.SpecSize = 0.03f; k.Light = 0.2f; k.Relief = 11f; k.EdgeSoft = 0.05f;
                k.Clarity = 0.93f; k.Rim = 0.9f; k.RimWidth = 2f; k.Glint = 1f; k.GlintSize = 0.14f; k.Glow = 0.35f; k.GlowWidth = 6f; k.Contour = 0.6f; k.Shine = 0.8f; k.Line = new Color(0.42f, 0.2f, 0.24f);
            });
            // deep and glossy, nearly opaque even where it is thin
            L("Blood", Col(0.42f, 0.02f, 0.03f, 0.1f), k => { k.AlphaHead = 1f; k.AlphaTail = 0.85f; k.Shade = 0.75f; k.Spec = 0.5f; k.SpecSize = 0.018f; k.Fresnel = 0.15f; k.Relief = 8f; k.EdgeSoft = 0.05f; k.Light = 0.3f; });
        }

        // ------------------------------------------------------------------ the user's own

        private static void Read(string path, Dictionary<string, Dictionary<string, float>> into)
        {
            if (!File.Exists(path)) return;
            Dictionary<string, float> at = null;
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.StartsWith("[") && line.EndsWith("]")) into[line.Substring(1, line.Length - 2)] = at = new Dictionary<string, float>();
                int eq = line.IndexOf('=');
                float v;
                if (at != null && eq > 0 && float.TryParse(line.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) at[line.Substring(0, eq)] = v;
            }
        }

        private static void Write(string path, Dictionary<string, Dictionary<string, float>> from)
        {
            var lines = new List<string>();
            foreach (var p in from)
            {
                lines.Add("[" + p.Key + "]");
                lines.AddRange(p.Value.Select(kv => kv.Key + "=" + kv.Value.ToString("R", CultureInfo.InvariantCulture)));
            }
            File.WriteAllLines(path, lines.ToArray());
        }

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            Read(PhysicsFile, Own);
            if (File.Exists(ShaderFile)) { Read(ShaderFile, OwnLooks); return; }
            // first time: the colours in the user's own presets become shader presets of the same name
            foreach (var p in Own)
            {
                var c = p.Value.Where(kv => IsColour(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (c.Count > 0) OwnLooks[p.Key] = c;
            }
            if (OwnLooks.Count > 0) Write(ShaderFile, OwnLooks);
        }

        private static string Clean(string name) => name.Replace("[", "(").Replace("]", ")").Trim();

        public static IEnumerable<string> OwnNames { get { Load(); return Own.Keys; } }
        public static IEnumerable<string> OwnLookNames { get { Load(); return OwnLooks.Keys; } }

        // ------------------------------------------------------------------ physics

        public static void Save(string name, Emitter e)
        {
            Load();
            name = Clean(name);
            if (name == "") return;
            var d = new Dictionary<string, float>();
            foreach (var p in Params.All) if (Physics(p)) d[p.Key] = e.P[(int)p.Id];
            Own[name] = d;
            Write(PhysicsFile, Own);
        }

        public static void Delete(string name) { Load(); if (Own.Remove(name)) Write(PhysicsFile, Own); }

        /// <summary>0.23.0: shapes for FILL: length, five widths, round end, stretch, wobble. The rest stays as it is.</summary>
        public static readonly Dictionary<string, float[]> Shapes = new Dictionary<string, float[]>
        {
            // 1.0.0: a ball of 10 cm, cut off flat at its opening; a new source starts with it (Params)
            { "Sphere", new[] { 9.94f, 1.5f, 8.47f, 9.97f, 9.24f, 5.41f, 2f, 0f, 0.5f } },
            { "Bottle", new[] { 17f, 2.2f, 2.8f, 7f, 7.5f, 7.5f, 0.25f, 0f, 0.5f } },
            { "Flask", new[] { 14f, 2.4f, 2.4f, 4f, 9f, 11f, 0.2f, 0f, 0.5f } },
            // 1.0.4: a slim neck that curves in, and a round heavy end
            { "Teardrop", new[] { 13f, 1.8f, 2.4f, 4.1f, 8.2f, 8.8f, 1f, 0f, 0.5f } },
            { "Glass", new[] { 11f, 7f, 6.8f, 6.5f, 6.2f, 5.8f, 0.15f, 0f, 0.5f } },
        };

        public static void PutShape(string name, Emitter e)
        {
            float[] v;
            if (!Shapes.TryGetValue(name, out v)) return;
            var to = new[] { Pm.FsLength, Pm.FsW0, Pm.FsW1, Pm.FsW2, Pm.FsW3, Pm.FsW4, Pm.FsRound, Pm.FsStretch, Pm.FsWobble };
            for (int i = 0; i < to.Length; i++) e.P[(int)to[i]] = v[i];
            e.P[(int)Pm.FsBend] = e.P[(int)Pm.FsHang] = 0f;
        }

        /// <summary>1.0.4: a balloon like a teardrop that goo is pumped into push by push, and that hangs and swings.</summary>
        public static void PutBalloon(Emitter e)
        {
            PutShape("Teardrop", e);
            var v = new object[]
            {
                Pm.BsOn, 1f, Pm.BsR, 1f, Pm.BsG, 0.45f, Pm.BsB, 0.62f, Pm.BsSee, 0.7f, Pm.BsEdge, 0.8f, Pm.BsShine, 0.55f, Pm.BsThin, 0.4f, Pm.BsSwells, 3.4f,
                Pm.BsSag, 0.15f, Pm.BsWeight, 0.5f, Pm.BsDraw, 0.5f, Pm.BsPush, 1.2f, Pm.BsBounce, 0.65f, Pm.BsSpeed, 1f, Pm.BsFirm, 0f, Pm.BsFollow, 0.6f, Pm.BsBob, 1f, Pm.BsNeck, 0.35f, Pm.BsHit, 1f, Pm.BsSoft, 0.75f,
                Pm.FsLength, 11.5f, Pm.FsW0, 1.6f, Pm.FsW1, 2.1f, Pm.FsW2, 3.6f, Pm.FsW3, 7.2f, Pm.FsW4, 7.8f, Pm.FsStretch, 0.3f, Pm.FsWobble, 0.6f, Pm.FsDepth, 1f,
                Pm.FlAmount, 85f, Pm.FlPulses, 8f, Pm.FlTime, 5.2f, Pm.FlSurge, 1f,
                Pm.FlSwirl, 1f, Pm.FlWhirl, 0.6f, Pm.FlKeep, 0.4f
            };
            for (int i = 0; i < v.Length; i += 2) e.P[(int)(Pm)v[i]] = (float)v[i + 1];
        }

        public static void Put(string name, Emitter e)
        {
            Load();
            Dictionary<string, float> d;
            if (!Own.TryGetValue(name, out d) && !BuiltIn.TryGetValue(name, out d)) return;
            foreach (var p in Params.All) { float v; if (Physics(p) && d.TryGetValue(p.Key, out v)) e.P[(int)p.Id] = v; }
            // newer than the preset: as before they were there
            foreach (var k in new[] { Pm.BurstJoin, Pm.Runny, Pm.Smear, Pm.StreakLife })
                if (!d.ContainsKey(k.ToString())) e.P[(int)k] = Params.All[(int)k].Default;
        }

        // ------------------------------------------------------------------ shader

        /// <summary>The selected goo's colour, the built-in look of all goo.</summary>
        public static void SaveLook(string name, Emitter e, GooLook look)
        {
            Load();
            name = Clean(name);
            if (name == "") return;
            var d = new Dictionary<string, float>();
            if (e != null) { d["ColR"] = e[Pm.ColR]; d["ColG"] = e[Pm.ColG]; d["ColB"] = e[Pm.ColB]; d["Clear"] = e[Pm.Clear]; }
            look.ToNumbers(d);
            OwnLooks[name] = d;
            Write(ShaderFile, OwnLooks);
        }

        public static void DeleteLook(string name) { Load(); if (OwnLooks.Remove(name)) Write(ShaderFile, OwnLooks); }

        /// <summary>Only what the preset holds changes: a look without a colour leaves each goo's colour as it is.</summary>
        public static void PutLook(string name, Emitter e, GooLook look)
        {
            Load();
            Dictionary<string, float> d;
            if (!OwnLooks.TryGetValue(name, out d) && !BuiltInLooks.TryGetValue(name, out d)) return;
            float v;
            if (e != null)
                foreach (var k in new[] { Pm.ColR, Pm.ColG, Pm.ColB, Pm.Clear })
                    if (d.TryGetValue(k.ToString(), out v)) e.P[(int)k] = v;
            look.FromNumbers(d);
            // 0.13.0: a preset from before then has no clear liquid
            var plain = new GooLook();
            foreach (var f in new[] { "Clarity", "Rim", "RimWidth", "Glint", "GlintSize", "Glow", "GlowWidth", "Contour", "Shine" })
                if (!d.ContainsKey("look." + f)) { var fi = typeof(GooLook).GetField(f); fi.SetValue(look, fi.GetValue(plain)); }
        }
    }
}
