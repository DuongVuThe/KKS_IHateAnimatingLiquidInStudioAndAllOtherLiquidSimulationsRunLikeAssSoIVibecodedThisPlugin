// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>Everything about an emitter that is a number. The window, Timeline, presets and scenes all read this list.</summary>
    internal enum Pm
    {
        // pour
        Emitting, Speed, Rate, Thickness, Spread, Scatter, Lifetime, StayOn, OutletWidth, OutletLength, OutletAngle, Pulse, PulseRate,
        // squirt
        Pulses, Interval, RopeTime, Fade, Vary,
        // burst
        BurstMl, BurstSpeed, BurstSpread, BurstHold, BurstFingers, BurstDrops, BurstUneven, BurstDrop, BurstTime, BurstCling, BurstJoin,
        // strings
        Gravity, Stretch, Snap, Head, Beads, AirDrag, Wobble, Runny,
        // surface
        Grip, Slide, DripSize, Web, WebReach, Bridge, LieWidth, MeltTime, WebCells, Smear, StreakLife,
        // between
        Strands, Sag, MaxLength, ShotSpeed,
        // bubbles
        Bubbles, BubbleSize, Froth, PopTime,
        // pool
        PoolOn, StackHeight, SpreadSpeed, SinkTime, Coil, EdgeThick, PoolLimit, Lobes,
        // drawing
        ColR, ColG, ColB, Clear, Material, MeshDetail, UvScale,
        // fade burst (0.9.0)
        FadeAfter, FadeTime, FadeThrough,
        // kind of source, rain, puddle (0.10.0)
        Kind, FallIn,
        RainX, RainZ, RainRound, RainRate, RainSize, RainSizeVary, RainSpeed, RainSpread, WindX, WindZ, RainStreak,
        SplashDrops, SplashSpeed, SplashSize, SplashLife, RainStick, WetLife,
        PudX, PudZ, PudRound, PudEdge, PudDetail, WaveSpeed, RippleFade, RippleStrength, IdleWaves, IdleSize, Refraction, RippleHeight,
        // rain trails and strength (0.10.1)
        TrailWidth, TrailAlpha, RainDensity, RainPower,
        // splash pictures and wet patches (0.11.0)
        SprSize, SprAlpha, WetSize, WetPatchLife, WetAlpha,
        // own sizes and looks of each rain part, puddle shapes (0.12.0)
        DropLook, DropStretch, DropAlpha, RainR, RainG, RainB, RainBright, RainLight,
        SprHeight, SprCrown, SprVary, SprR, SprG, SprB, SprBright, SprLight,
        WetVary, WetDark, WetSkinDark, WetShine, WetR, WetG, WetB,
        PudCorner, PudUneven, PudSeed, PudReflect, PudSpec,
        // juice: a fade burst that keeps its shape, drawn juice that wavers (0.13.0)
        FbKeep, FbStrands, FbReach, FbThick, FbVary, FbCrook, FbMiddle, FbOut, FbFall, FbDrops, Quiver, QuiverRate,
        // bubbles that come out of a source, push one another and pop (0.14.0)
        BbCount, BbOver, BbSteady, BbSize, BbVary, BbArea, BbStick, BbSpeed, BbSpread, BbGravity, BbPush, BbTouch, BbLife, BbLifeVary,
        BbFill, BbRim, BbGlint, BbContour,
        // bubbles drawn as the goo is (0.15.0)
        BbGoo,
        // a fade burst flies on, breaks up, and no two are alike (0.17.0)
        FbFly, FbBreak, FbVaried,
        // a puddle with depth, and what splashes out of it (0.18.0)
        PudDepth, PudBottom, PudFoam, PudSplash, PudSplashV, PudSplashSize,
        // a puddle's shape painted by hand (0.20.0)
        PudPaint, PudQueue,
        // the scene mirrored in a puddle (0.21.0)
        PudMirror, PudMirrorA,
        // goo pumped into a flat, unseen shape (0.23.0)
        FlAmount, FlSpeed, FlTime, FlPulses, FlJet, FlFirst, FlCling, FlThick, FlGravity, FlDetail,
        FsLength, FsW0, FsW1, FsW2, FsW3, FsW4, FsRound, FsBend, FsHang, FsOpen, FsStretch, FsWobble, FsSlosh, FsFace, FsOver,
        FlGravTurn, FlGravOwn,
        // half a balloon instead of a slice, and folds in the goo (0.24.0)
        FsDepth, FlAim, FlLayer, FlFolds, FlTones,
        FlSurge, FlRag, FlSplash, FlThreads,
        // a puddle as an ocean (0.25.0)
        SeaHigh, SeaLong, SeaDir, SeaMix, SeaSharp, SeaSmall, SeaSpeed, SeaWhite, SeaTrail, SeaLace, SeaBody, SeaClear, SeaShore, SeaBreak, SeaWash, SeaDry, SeaSlope,
        // the whole of a fill, bigger or smaller (1.0.0)
        FsSize,
        // a see-through skin round a fill, and how it swings (1.0.4)
        BsOn, BsR, BsG, BsB, BsSee, BsEdge, BsShine, BsThin, BsSwells, BsSag, BsWeight, BsPush, BsBounce, BsSpeed, BsFirm, BsFollow, BsBob, BsNeck, BsHit, BsSoft, BsDraw, FlSwirl, FlWhirl, FlKeep,
        Count
    }

    internal class ParamDef
    {
        public Pm Id;
        public string Key, Label, Group, Tip;
        public float Default, Min, Max;       // Min, Max: the slider, what is sensible
        public float Least, Most;             // what may be typed: past these something breaks
        public bool Toggle;
    }

    internal static class Params
    {
        public static readonly ParamDef[] All = new ParamDef[(int)Pm.Count];

        private static void D(Pm id, string group, string label, float def, float min, float max, string tip = "", bool toggle = false)
        {
            All[(int)id] = new ParamDef { Id = id, Key = id.ToString(), Label = label, Group = group, Default = def, Min = min, Max = max, Tip = tip, Toggle = toggle };
            Limits(min, max, out All[(int)id].Least, out All[(int)id].Most);
        }

        /// <summary>
        /// 0.13.0: a slider's ends are only what is sensible; its number box takes more. Real limits: nothing that
        /// cannot be below 0 goes there (sizes not to 0 either), and a share (a slider up to 1) stays a share.
        /// </summary>
        public static void Limits(float min, float max, out float least, out float most)
        {
            least = min < 0f ? -1e6f : 0.02f * min;
            most = max == 1f ? 1f : 1e6f;
        }

        private static void Limit(float least, float most, params Pm[] ids)
        {
            foreach (var id in ids) { All[(int)id].Least = least; All[(int)id].Most = most; }
        }

        static Params()
        {
            const string e = "Pour", s = "Squirt", u = "Burst", t = "Strings", k = "Surface", w = "Between", b = "Bubbles", p = "Pool", c = "Colour", m = "Shader";

            D(Pm.Emitting, e, "Pouring", 0, 0, 1, "Steady flow on or off", true);
            D(Pm.Speed, e, "Speed", 0.2f, 0, 8, "How fast it leaves, m/s. Below 0.6 it swells into drops, above it pours as a rope");
            D(Pm.Rate, e, "Amount", 1f, 0.05f, 5, "How much goo, 1 = normal");
            D(Pm.Thickness, e, "Thickness", 0.0065f, 0.0015f, 0.03f, "Radius of a rope, m");
            D(Pm.Spread, e, "Spread", 2f, 0, 45, "Degrees to either side");
            D(Pm.Scatter, e, "Scatter", 0f, 0, 1, "Loose droplets beside the rope");
            D(Pm.Lifetime, e, "Lifetime", 60f, 0.5f, 300, "Seconds until it fades");
            D(Pm.StayOn, e, "Cling to source", 1, 0, 1, "The end of a string stays on the source until it snaps", true);
            D(Pm.OutletWidth, e, "Outlet width", 0.001f, 0.0005f, 0.1f, "Slow pouring: size of the opening it comes out of");
            D(Pm.OutletLength, e, "Outlet length", 0.001f, 0.0005f, 0.3f, "");
            D(Pm.OutletAngle, e, "Outlet angle", 0, -180, 180, "");
            D(Pm.Pulse, e, "Pulsing", 0, 0, 1, "0 = steady, 1 = only in pulses");
            D(Pm.PulseRate, e, "Pulse rate", 1f, 0.1f, 5, "Per second");

            D(Pm.Pulses, s, "Pulses", 3, 1, 20, "Pulses per squirt");
            D(Pm.Interval, s, "Interval", 0.5f, 0.1f, 3, "Seconds between pulses");
            D(Pm.RopeTime, s, "Pulse length", 0.2f, 0.02f, 0.8f, "Seconds");
            D(Pm.Fade, s, "Fade", 0.2f, 0, 1, "How much weaker the later pulses are");
            D(Pm.Vary, s, "Vary", 0.15f, 0, 1, "Random differences between pulses");

            D(Pm.BurstMl, u, "Amount", 60f, 2, 400, "ml that leave at once");
            D(Pm.BurstSpeed, u, "Strength", 2.6f, 0.2f, 12, "How fast the tips leave, m/s; the root stays at the source");
            D(Pm.BurstSpread, u, "Spread angle", 60f, 0, 180, "Degrees around the source's axis: 0 = straight, 180 = all round");
            D(Pm.BurstHold, u, "Hold together", 0.25f, 0, 1.5f, "Seconds it stays one mass before it tears into strings, when Stays joined is 0; otherwise how long its strings pull on each other");
            D(Pm.BurstJoin, u, "Stays joined", 0.15f, 0, 1, "Metres it travels as one sheet, at any strength, before it opens into strings; the tips first. 0 = as before version 0.4");
            D(Pm.BurstFingers, u, "Fingers", 14, 3, 40, "Strings it tears into");
            D(Pm.BurstDrops, u, "Drops", 0.1f, 0, 1, "Share that flies off as loose drops");
            D(Pm.BurstUneven, u, "Unevenness", 0.5f, 0, 1, "A few go much further");
            D(Pm.BurstDrop, u, "Drop size", 1f, 0.3f, 3, "");
            D(Pm.BurstTime, u, "Duration", 0f, 0, 1, "Seconds; 0 = all at once");
            D(Pm.BurstCling, u, "Root cling", 1f, 0, 1, "How long it stays tied to the source; 1 = until it snaps by itself");

            D(Pm.Gravity, t, "Gravity", 6f, -2, 12, "Downward pull, m/s2");
            D(Pm.Stretch, t, "Stretch", 0.35f, 0, 1, "How easily a string lengthens");
            D(Pm.Snap, t, "Snap", 0.14f, 0.03f, 0.6f, "Snaps when thinner than this share of the thickness");
            D(Pm.Head, t, "Heads", 0.8f, 0, 3, "How fast goo gathers into heads");
            D(Pm.Beads, t, "Beads", 0.6f, 0, 3, "How strongly thin parts bead up");
            D(Pm.AirDrag, t, "Air drag", 0.4f, 0, 5, "");
            D(Pm.Wobble, t, "Wobble", 0.25f, 0, 2, "How wavy a rope leaves the source");
            D(Pm.Runny, t, "Runny", 0f, 0, 1, "Thin like water or blood instead of stringy: a stream breaks into drops, nothing hangs in strings, drops run on skin. 0 = goo");

            D(Pm.Grip, k, "Grip", 0.6f, 0, 1, "How much thin goo holds its place");
            D(Pm.Slide, k, "Slide", 0.8f, 0, 12, "How fast heavy heads run down");
            D(Pm.DripSize, k, "Drip size", 1.15f, 0.4f, 4, "How heavy a head gets before it lets go under an overhang");
            D(Pm.Web, k, "Web", 0.4f, 0, 2, "Side arms and cross links where it lands");
            D(Pm.WebReach, k, "Web reach", 0.028f, 0.005f, 0.1f, "Length of the arms, m");
            D(Pm.Bridge, k, "Bridge", 0.6f, 0, 1, "Strings between two surfaces it touches");

            D(Pm.LieWidth, k, "Lying width", 0.45f, 0, 1, "A string lying on something is never drawn thinner than this share of the thickness");
            D(Pm.MeltTime, k, "Melt time", 6f, 0, 60, "Seconds a string lies on level ground before it melts into a pool; goo that piles up melts at once");
            D(Pm.WebCells, k, "Web cells", 0f, 0, 2, "Closed, rounded holes where a thick blob lands");
            D(Pm.Smear, k, "Smear", 0f, 0, 1, "A drop that runs leaves a streak behind and gets smaller as it goes, until it stops");
            D(Pm.StreakLife, k, "Streak lasts", 60f, 0, 300, "Seconds a streak stays before it fades; 0 = until cleared");

            D(Pm.Strands, w, "Strands", 6, 1, 30, "Strings between the two ends");
            D(Pm.Sag, w, "Sag", 0.15f, 0, 2, "");
            D(Pm.MaxLength, w, "Snaps at", 0.5f, 0.05f, 3, "Length at which they snap, m");
            D(Pm.ShotSpeed, w, "Shot speed", 1.5f, 0, 8, "How fast the strings fly from the source to the other end, m/s; 0 = they are there at once, as before 0.4.3");

            D(Pm.Bubbles, b, "Bubbles", 0.4f, 0, 3, "");
            D(Pm.BubbleSize, b, "Bubble size", 1f, 0.3f, 3, "");
            D(Pm.Froth, b, "Froth", 0.3f, 0, 2, "Small bubbles at the rim of a pool");
            D(Pm.PopTime, b, "Pop time", 1.1f, 0.2f, 6, "Seconds a bubble lasts");

            D(Pm.PoolOn, p, "Pool", 1, 0, 1, "Goo that lands flat piles up into a pool", true);
            D(Pm.StackHeight, p, "Stack height", 0.45f, 0.05f, 1.5f, "How steep the heap can stand before it creeps");
            D(Pm.SpreadSpeed, p, "Spread speed", 1f, 0, 6, "");
            D(Pm.SinkTime, p, "Sink time", 3f, 0.2f, 15, "Seconds until a landed piece melts into the heap");
            D(Pm.Coil, p, "Coiling", 0.6f, 0, 2, "How much a falling string coils as it lands");
            D(Pm.EdgeThick, p, "Edge thickness", 1f, 0.3f, 3, "");
            D(Pm.PoolLimit, p, "Pool size limit", 400, 40, 900, "Most pieces in all the pools of this emitter");
            D(Pm.Lobes, p, "Lobes", 0f, 0, 2, "Goo that falls fast splashes outward: a star instead of a round pool");

            D(Pm.ColR, c, "Red", 1f, 0, 1, "");
            D(Pm.ColG, c, "Green", 0.72f, 0, 1, "");
            D(Pm.ColB, c, "Blue", 0.22f, 0, 1, "");
            D(Pm.Clear, c, "See-through", 0.35f, 0, 1, "How clear thin goo is");

            D(Pm.Material, m, "Use the item's material", 0, 0, 1, "Draw this goo with the material (and shader) of the item picked below", true);
            D(Pm.MeshDetail, m, "Mesh detail", 1f, 0.3f, 2, "Finer = smoother, slower");
            D(Pm.UvScale, m, "Texture size", 0.1f, 0.01f, 1, "Metres one texture covers");
            const string fb = "Fade burst";
            D(Pm.FadeAfter, fb, "Fades after", 0.3f, 0, 6, "Seconds a FADE BURST's goo flies before it starts to vanish");
            D(Pm.FadeTime, fb, "Fade time", 0.5f, 0.05f, 6, "Seconds it takes to vanish: it slowly turns see-through");
            D(Pm.FadeThrough, fb, "Pass through surfaces", 1f, 0, 1, "On: it lands on nothing and flies through bodies, items and the floor", true);

            // 0.13.0
            D(Pm.FbKeep, fb, "Keeps its shape", 1, 0, 1, "On: strands that shoot out, let go and fly on as they are, breaking up, until they have faded (juice). Off: the same goo as BURST, which tears into strings and beads and falls", true);
            D(Pm.FbStrands, fb, "Strands", 7, 0, 30, "Crooked strands per burst");
            D(Pm.FbReach, fb, "Reach", 0.12f, 0.01f, 0.6f, "How far they shoot out, m");
            D(Pm.FbThick, fb, "Strand thickness", 0.0045f, 0.0005f, 0.02f, "Radius of a strand, m, where it is thickest, near its tip; its root is fine");
            D(Pm.FbVary, fb, "Uneven width", 0.7f, 0, 1, "How much a strand swells into bellies and thins into necks along its way, and how different the strands are; 0 = the same all along");
            D(Pm.FbCrook, fb, "Crooked", 0.5f, 0, 1.5f, "How bent the strands are; 0 = straight");
            D(Pm.FbMiddle, fb, "Open middle", 0.5f, 0, 0.95f, "Share of the Spread angle round the axis that stays empty: what goes in is there");
            D(Pm.FbOut, fb, "Shoots out in", 0.15f, 0.02f, 1, "Seconds until the strands are nearly as far as they go");
            D(Pm.FbFall, fb, "Falls", 0.05f, 0, 1, "How much they are pulled down: 1 = 1.5 m/s2, whatever Gravity is; 0 = not at all");
            D(Pm.FbDrops, fb, "Round drops", 6, 0, 40, "Drops that fly on past the strands");
            D(Pm.FbFly, fb, "Keeps flying", 0.6f, 0, 3, "How fast they go on once they are out, m/s: they let go of the source and fly on by themselves, slowing gently, while they fade. 0 = they stop where they are");
            D(Pm.FbBreak, fb, "Breaks up", 0.6f, 0, 1, "Strands tear into dashes and drops, from the root outwards. 0 = they stay in one piece, 1 = into many short ones, early");
            D(Pm.FbVaried, fb, "Different each time", 0.7f, 0, 1, "How different one burst is from the next: how many strands and drops, how big, how it leans, and which strands are long");
            const string ju = "Juice";
            D(Pm.Quiver, ju, "Quiver", 0, 0, 4, "How far drawn juice and a burst that keeps its shape waver to the side, mm; 0 = still");
            D(Pm.QuiverRate, ju, "Quiver speed", 2, 0.2f, 8, "Wavers a second (fitted to Timeline's length, so that a loop has no jump)");

            // 0.14.0
            const string bb = "Foam", bl = "Foam look";
            D(Pm.BbCount, bb, "Bubbles a press", 14, 1, 60, "How many one press of BUBBLES makes");
            D(Pm.BbOver, bb, "Over", 0.4f, 0, 3, "Seconds in which they come, one after the other; 0 = all at once");
            D(Pm.BbSteady, bb, "Steady, a second", 0, 0, 60, "Bubbles that keep coming without pressing, so many a second; 0 = none. Key it to let foam start and stop");
            D(Pm.BbSize, bb, "Bubble size", 0.005f, 0.001f, 0.04f, "Radius of a bubble, m");
            D(Pm.BbVary, bb, "Size randomness", 0.5f, 0, 1, "How different in size the bubbles are: many small ones and a few big ones. 0 = all the same, 0.5 = from half to 1.7 times Bubble size, 1 = from a quarter to 3 times");
            D(Pm.BbArea, bb, "Area", 0.015f, 0, 0.2f, "How far around the source they form, m");
            D(Pm.BbStick, bb, "Stick to the source", 1, 0, 1, "On: they gather at the source, go along with it and push one another out into a cluster. Off: they fly off, and gravity moves them", true);
            D(Pm.BbSpeed, bb, "Speed", 0.4f, 0, 4, "How fast they leave the source, m/s");
            D(Pm.BbSpread, bb, "Spread", 40, 0, 180, "Degrees they may leave off the source's axis");
            D(Pm.BbGravity, bb, "Gravity", 0.5f, -3, 10, "Downward pull, m/s2; 0 = they float where they come to rest, below 0 they rise");
            D(Pm.BbPush, bb, "Push apart", 1, 0, 1, "How strongly bubbles that touch push one another away; 0 = they go through each other");
            D(Pm.BbTouch, bb, "Touch surfaces", 1, 0, 1, "On: bodies, items and the floor (Surfaces page) stop them: a flying bubble sits where it lands and goes along with the body until it pops. Off: they pass through everything", true);
            D(Pm.BbLife, bb, "Lasts", 1.5f, 0.1f, 15, "Seconds until a bubble pops");
            D(Pm.BbLifeVary, bb, "Lasts spread", 0.5f, 0, 1, "Some pop this much sooner or later, at random");
            D(Pm.BbGoo, bl, "Use the goo's shader", 0, 0, 1, "On: each bubble is drawn as a ball of this source's goo, with its colour, opacity, shading, highlights and outline, or with the item's material when the goo has one. Off: the clear bubble look below", true);
            D(Pm.BbFill, bl, "Bubble fill", 0.25f, 0, 1, "How much of the source's colour is in the bubbles; 0 = only their rim and glints show. With the goo's shader: 0 = a thin skin of goo, see-through in the middle, 1 = a solid ball");
            D(Pm.BbRim, bl, "Bubble rim", 0.9f, 0, 1, "The bright line along a bubble's edge");
            D(Pm.BbGlint, bl, "Bubble glints", 1, 0, 1, "The hard highlights on a bubble");
            D(Pm.BbContour, bl, "Bubble contour", 0.8f, 0, 1, "A soft dark line round a bubble, so that it shows on pale skin. It has the outline's colour (Look)");

            // 0.10.0
            D(Pm.Kind, "Kind", "Kind", 0, 0, 2, "0 goo, 1 rain or shower, 2 puddle or bath");
            D(Pm.FallIn, k, "Falls into puddles", 1, 0, 1, "Goo or rain that falls into a puddle source's area vanishes into it and ripples it", true);
            const string r = "Rain", sp = "Splash", pd = "Puddle", wv = "Waves";
            D(Pm.RainX, r, "Area X", 0.6f, 0.01f, 5, "Width of the area the drops start from, m (along the item's X)");
            D(Pm.RainZ, r, "Area Z", 0.6f, 0.01f, 5, "Depth of that area, m");
            D(Pm.RainRound, r, "Round area", 0, 0, 1, "A disc (an ellipse) instead of a rectangle", true);
            D(Pm.RainRate, r, "Drops a second", 120, 0, 2000, "How many drops start each second");
            D(Pm.RainSize, r, "Drop size", 0.0012f, 0.0003f, 0.006f, "Radius of a drop, m");
            D(Pm.RainSizeVary, r, "Size spread", 0.4f, 0, 1, "Drops this much smaller or bigger at random");
            D(Pm.RainSpeed, r, "Start speed", 2f, 0, 12, "How fast they leave the area, m/s");
            D(Pm.RainSpread, r, "Spread", 4, 0, 60, "Degrees they may leave off the source's axis");
            D(Pm.WindX, r, "Wind X", 0, -5, 5, "Sideways push, m/s, along the world's X");
            D(Pm.WindZ, r, "Wind Z", 0, -5, 5, "Along the world's Z");
            D(Pm.RainStreak, r, "Trail length", 1, 0, 4, "A falling drop draws a thin trail behind it, as long as the way it came in this many 30ths of a second; 0 = no trails");
            // 0.10's droplets: no longer used (0.11.0 splashes are pictures); kept so scenes and keys still load
            const string old = "Old splash";
            D(Pm.SplashDrops, old, "Splash drops", 4, 0, 10, "Not used since 0.11.0");
            D(Pm.SplashSpeed, old, "Splash speed", 0.8f, 0, 4, "Not used since 0.11.0");
            D(Pm.SplashSize, old, "Splash droplet size", 0.45f, 0.1f, 1, "Not used since 0.11.0");
            D(Pm.SplashLife, sp, "Splash lasts", 0.3f, 0.05f, 2, "Seconds a splash takes to play");
            D(Pm.RainStick, sp, "Stays on surfaces", 0f, 0, 1, "Share of the drops that also stay where they land as goo that may run down (0 = none: only wet patches)");
            D(Pm.WetLife, sp, "Wet drops last", 3f, 0.2f, 60, "Seconds a drop that stayed lasts before it fades");
            D(Pm.PudX, pd, "Size X", 0.8f, 0.05f, 6, "Width, m (along the item's X)");
            D(Pm.PudZ, pd, "Size Z", 0.6f, 0.05f, 6, "Depth, m");
            D(Pm.PudRound, pd, "Puddle shape", 1, 0, 1, "On: a puddle, an oval with an uneven, rounded edge; off: a rectangle", true);
            D(Pm.PudEdge, pd, "Soft edge", 0.02f, 0, 0.5f, "How wide its edge fades, m");
            D(Pm.PudDetail, pd, "Detail", 128, 32, 256, "Cells along the longer side: finer ripples, slower");
            D(Pm.Refraction, pd, "Refraction", 0.6f, 0, 2, "How much what is under it is bent by the waves");
            D(Pm.WaveSpeed, wv, "Wave speed", 0.35f, 0.05f, 2, "How fast ripples run, m/s. With Depth above 0 the depth decides that, and this is how much faster or slower than real: 0.35 = as real water");
            D(Pm.RippleFade, wv, "Ripple fade", 1.5f, 0, 10, "How fast ripples die down, per second");
            D(Pm.RippleStrength, wv, "Ripple strength", 1f, 0, 5, "How strongly bodies and drops stir it");
            D(Pm.RippleHeight, wv, "Ripple height", 1f, 0, 5, "How high waves are drawn, times their real height");
            D(Pm.IdleWaves, wv, "Idle waves", 0.3f, 0, 3, "A gentle wobble even when nothing touches it; 0 = still");
            D(Pm.IdleSize, wv, "Idle wave size", 0.12f, 0.02f, 1, "Length of those waves, m");
            // 0.10.1
            D(Pm.TrailWidth, r, "Trail width", 0.7f, 0.1f, 2, "Width of a drop's trail, times the drop");
            D(Pm.TrailAlpha, r, "Trail strength", 0.5f, 0, 1, "How visible the trails are");
            const string rp = "Rain power";
            D(Pm.RainDensity, rp, "Density", 1, 0, 5, "How much rain: times Drops a second (Rain page). Key it to let rain build up or die down");
            D(Pm.RainPower, rp, "Power", 1, 0, 4, "How hard it comes down: times Start speed (Rain page), and bigger splashes");
            // 0.11.0
            D(Pm.SprSize, sp, "Splash size", 3f, 0.5f, 15f, "Width of a splash, cm, for a drop of Drop size (bigger drops splash bigger)");
            D(Pm.SprAlpha, sp, "Splash strength", 0.8f, 0, 1, "How visible splashes are; 0 = none");
            D(Pm.WetSize, sp, "Wet patch size", 1.5f, 0, 10, "Width of the wet patch a drop leaves on something hard, cm; 0 = none");
            D(Pm.WetPatchLife, sp, "Wet patches last", 2.5f, 0.2f, 20, "Seconds a wet patch takes to dry");
            D(Pm.WetAlpha, sp, "Wet patch strength", 0.5f, 0, 1, "How much darker and shinier a wet patch makes what it is on");
            // 0.12.0: what was fixed in 0.11.0 (the defaults are those numbers, so scenes look as they did)
            const string rc = "Rain colour";
            D(Pm.DropLook, r, "Drop drawn size", 1.3f, 0.3f, 5, "How big a falling drop is drawn, times its size (Drop size, Rain page)");
            D(Pm.DropStretch, r, "Drop stretch", 1, 1, 5, "How much longer than wide a falling drop is drawn, along its fall");
            D(Pm.DropAlpha, r, "Drop strength", 0.8f, 0, 1, "How visible the falling drops are; 0 = only their trails");
            D(Pm.RainR, rc, "Red", 1, 0, 1, "The drops' and trails' colour, times the source's colour (white = as the source)");
            D(Pm.RainG, rc, "Green", 1, 0, 1, "");
            D(Pm.RainB, rc, "Blue", 1, 0, 1, "");
            D(Pm.RainBright, rc, "Brightness", 1, 0, 3, "How bright the drops and trails are drawn");
            D(Pm.RainLight, rc, "Scene light", 1, 0, 1, "How much the scene's light colours the drops and trails; 0 = their own colour only");
            D(Pm.SprHeight, sp, "Splash height", 1, 0.25f, 4, "How tall a splash is, times its usual height (half its width)");
            D(Pm.SprCrown, sp, "Crown size", 0.85f, 0.2f, 3, "Size of the crown a drop makes in a puddle or goo, times Splash size");
            D(Pm.SprVary, sp, "Splash size spread", 0.2f, 0, 1, "Splashes this much smaller or bigger at random");
            D(Pm.SprR, rc, "Red", 1, 0, 1, "The splashes' colour, times the source's colour (white = as the source)");
            D(Pm.SprG, rc, "Green", 1, 0, 1, "");
            D(Pm.SprB, rc, "Blue", 1, 0, 1, "");
            D(Pm.SprBright, rc, "Brightness", 1, 0, 3, "How bright the splashes are drawn");
            D(Pm.SprLight, rc, "Scene light", 1, 0, 1, "How much the scene's light colours the splashes; 0 = their own colour only");
            D(Pm.WetVary, sp, "Patch size spread", 0.25f, 0, 1, "Wet patches this much smaller or bigger at random");
            D(Pm.WetDark, rc, "Darkening", 0.8f, 0, 1, "How much darker a wet patch makes the floor, items and clothes");
            D(Pm.WetSkinDark, rc, "Darkening on skin", 0.12f, 0, 1, "How much darker it makes bare skin (skin mostly shines when wet)");
            D(Pm.WetShine, rc, "Shine", 1, 0, 3, "How much a wet patch shines");
            D(Pm.WetR, rc, "Red", 1, 0, 1, "The colour a wet patch tints what it is on; white = only darker");
            D(Pm.WetG, rc, "Green", 1, 0, 1, "");
            D(Pm.WetB, rc, "Blue", 1, 0, 1, "");
            D(Pm.PudCorner, pd, "Rounded corners", 0, 0, 1, "How round the rectangle's corners are: 0 sharp, 1 as round as its shorter side allows");
            D(Pm.PudUneven, pd, "Uneven edge", 0.35f, 0, 1, "How uneven the puddle's edge is; 0 = exactly the oval, or what you painted");
            D(Pm.PudSeed, pd, "Outline", 0, 0, 99, "Which uneven outline: each whole number is another");
            D(Pm.PudReflect, pd, "Sky reflection", 1, 0, 2, "How much of the sky's light it takes on where it is seen from the side. For a real reflection turn on Mirror the scene");
            D(Pm.PudSpec, pd, "Highlights", 1, 0, 3, "How bright the light's highlight on the water is");

            // 0.18.0
            D(Pm.PudDepth, pd, "Depth", 0.1f, 0, 1, "How deep it is, m. Deeper water makes faster, higher waves that last longer, and its colour gets stronger towards the deep middle. 0 = a flat film, as puddles were before");
            D(Pm.PudBottom, pd, "See the real bottom", 0, 0, 1, "On: a bath. What is in the water fades the deeper it is. Off: a puddle on a flat floor, whose depth is only painted", true);
            D(Pm.PudFoam, wv, "Foam", 0.3f, 0, 1, "White foam on high, steep waves (only with Depth above 0)");
            D(Pm.PudSplash, wv, "Splash amount", 1f, 0, 5, "How much water a hard hit throws up; 0 = none. Hits come from the bodies and items on its Surfaces page, and from goo and rain that fall in fast");
            D(Pm.PudSplashV, wv, "Splash from speed", 0.4f, 0.05f, 5, "A body must hit the water this fast, m/s, before it splashes. Faster hits throw more, higher");
            D(Pm.PudSplashSize, wv, "Splash drop size", 1.6f, 0.3f, 6, "Radius of a splashed drop, mm; some are smaller, a few bigger");
            D(Pm.PudPaint, pd, "Painted shape", 0, 0, 1, "On: its shape is what you paint with the brush, instead of an oval or a rectangle", true);
            D(Pm.PudMirror, pd, "Mirror the scene", 0, 0, 1, "On: characters, items, goo and the map are reflected in the water. The scene is drawn once more for each puddle that does this, so it costs speed", true);
            D(Pm.PudMirrorA, pd, "Mirror strength", 0.5f, 0, 1, "How strong the reflection is (its alpha), with Mirror the scene on: 0 = not seen, 1 = the water is a full mirror");
            D(Pm.PudQueue, pd, "Draw order", 3000, 2501, 5000, "When the water is drawn among see-through things. If an item hides water that lies on it, put this higher: Studio's basic shapes are drawn at 4907, so 4908 puts water over them");

            // 0.23.0
            const string fl = "Fill", fs = "Fill shape";
            D(Pm.FlAmount, fl, "Amount", 70, 1, 100, "How much one press of FILL pumps in, % of the shape as it is then. Pressing again adds more");
            D(Pm.FlSpeed, fl, "Strength", 1.8f, 0.2f, 12, "How fast the jet comes in, m/s. Fast goo hits the far end, runs on along the wall and fills up from there");
            D(Pm.FlTime, fl, "Duration", 1.1f, 0.05f, 6, "Seconds one press takes");
            D(Pm.FlPulses, fl, "Pulses", 1, 1, 12, "In how many spurts it comes");
            D(Pm.FlJet, fl, "Jet thickness", 3, 0.5f, 20, "How thick the jet is at least, mm. It gets thicker when a lot has to come in fast");
            D(Pm.FlFirst, fl, "Walls first", 0.5f, 0, 1, "How strongly goo is drawn along the wall to where it is still dry. 0 = only its own speed spreads it, 1 = the whole wall is coated before it fills up");
            D(Pm.FlCling, fl, "Cling", 0.5f, 0, 1, "How well it holds on to the wall: how thick a coat stays there, and how slowly that runs down");
            D(Pm.FlThick, fl, "Thickness", 0.8f, 0, 1, "0 = runs like water, 0.5 = like cream, 0.8 = like honey or melted cheese, 1 = a lump that hardly flows");
            D(Pm.FlGravity, fl, "Gravity", 0.5f, -1, 2, "How strongly goo in the shape is pulled down; 1 = as real, 0 = it floats, below 0 = it rises. Goo outside has its own gravity (Strings page)");
            D(Pm.FlGravTurn, fl, "Gravity direction", 0, -180, 180, "Degrees the pull is turned to the side, as you see it: 0 = down, 90 = to the right, -90 = to the left, 180 = up");
            D(Pm.FlGravOwn, fl, "Gravity turns with the shape", 0, 0, 1, "On: the pull belongs to the shape. Gravity direction 0 = towards its far end, 180 = towards its opening, whichever way it lies. Off: down is down", true);
            D(Pm.FlAim, fl, "Aim to the back", 0.35f, 0, 1, "With Depth: 0 = the jet flies to the far end, 1 = straight on to the back wall");
            D(Pm.FlLayer, fl, "Layer", 0.6f, 0.1f, 1.5f, "With Depth: how thick goo lies on the back wall before it spreads and slides down");
            D(Pm.FlFolds, fl, "Folds", 1f, 0, 2, "With Depth: streaks and creases that run along with the goo. 0 = smooth");
            D(Pm.FlTones, fl, "Flat tones", 1f, 0, 1, "With Depth: 0 = soft shading, 1 = a few clear tones side by side, as in a drawing");
            D(Pm.FlSurge, fl, "Surges", 1f, 0, 1, "With Depth: one press comes in several strong pushes, each fast and thick at first, then weaker until the next. 0 = the same force all the time");
            D(Pm.FlRag, fl, "Ragged", 1f, 0, 1.5f, "With Depth: how uneven the stream is: lumps and thin parts, cords beside each other, loose drops. 0 = smooth and even");
            D(Pm.FlSplash, fl, "Splash", 1f, 0, 2, "With Depth: how hard the stream bursts apart where it lands, and how many drops fly off. 0 = it spreads out softly");
            D(Pm.FlThreads, fl, "Threads", 1f, 0, 2, "With Depth: thin threads across the bare hollow and drips that hang from the goo. 0 = none");
            // 1.0.4
            D(Pm.FlSwirl, fl, "Swirl", 0f, 0, 2, "With Depth: whirls in the goo, beside each other and turning against each other. The pump, swinging and dents stir them up; Thickness says how fast they turn and how far they wind up. 0 = none");
            D(Pm.FlWhirl, fl, "Swirl size", 0.5f, 0, 1, "0 = many small whirls, 1 = a few big ones");
            D(Pm.FlKeep, fl, "Keeps swirling", 0.4f, 0, 1, "How much it goes on swirling by itself. 0 = it calms down soon after the last push, 1 = it never gets slower than half. Above 0 the goo never rests, which costs some speed");
            D(Pm.FlDetail, fl, "Detail", 1000, 300, 3000, "Blobs that would fill the whole shape: more = finer, slower. Counts from the next time it is empty");
            D(Pm.FsSize, fs, "Size", 1f, 0.1f, 5, "All of it bigger or smaller, the goo in it too, as if an item is scaled. 1 = as the sliders below say");
            D(Pm.FsLength, fs, "Length", 9.94f, 1, 40, "From the opening to the far end, cm");
            D(Pm.FsW0, fs, "Width: opening", 1.5f, 0.2f, 10, "cm");
            D(Pm.FsW1, fs, "Width: near the opening", 8.47f, 0.5f, 40, "cm");
            D(Pm.FsW2, fs, "Width: middle", 9.97f, 0.5f, 40, "cm");
            D(Pm.FsW3, fs, "Width: near the end", 9.24f, 0.5f, 40, "cm");
            D(Pm.FsW4, fs, "Width: end", 5.41f, 0.5f, 40, "cm");
            D(Pm.FsDepth, fs, "Depth", 1, 0, 1, "0 = a flat slice. Above 0 = half of the shape, open to you: goo runs over its curved back wall and the jet flies in front of it. 1 = half round. Counts from the next time it is empty");
            D(Pm.FsRound, fs, "Roundness", 2, 0, 2, "0 = a flat bottom as a bottle has, 1 = a round bottom, 2 = round all over, as a ball");
            D(Pm.FsBend, fs, "Bend", 0, -180, 180, "Degrees it is bent to the side from the opening to the end");
            D(Pm.FsHang, fs, "Sides hang down", 0, 0, 1.5f, "How far the sides hang back past the opening: goo gathers there");
            D(Pm.FsOpen, fs, "Opening", 0, 0, 1, "0 = closed: all of it stays inside. Open: too much goo, a squeeze or tipping it over lets it run out, as this source's ordinary goo");
            D(Pm.FsStretch, fs, "Stretch", 0, 0, 2, "0 = hard as glass. Above 0 the wall gives way where goo hits it, and all of it swells once it is full");
            D(Pm.FsWobble, fs, "Wobble", 0.5f, 0, 1, "How long a wall that was hit swings (with Stretch)");
            D(Pm.FsSlosh, fs, "Slosh", 1, 0, 3, "How much the goo is thrown about when the source moves or turns; 0 = not at all");
            D(Pm.FsFace, fs, "Turn to the camera", 1, 0, 1, "On: the flat side turns round the source's aim to face the camera. Off: it lies in the item's own plane", true);
            D(Pm.FsOver, fs, "Draw over everything", 1, 0, 1, "On: bodies and items in front of it do not hide it. Off: they do", true);

            // 1.0.4
            const string bs = "Balloon skin";
            D(Pm.BsOn, bs, "Skin", 0, 0, 1, "A see-through skin round the shape, as a balloon's, over the goo in it. It is there while the balloon is empty, too", true);
            D(Pm.BsR, bs, "Red", 1f, 0, 1, "");
            D(Pm.BsG, bs, "Green", 0.45f, 0, 1, "");
            D(Pm.BsB, bs, "Blue", 0.62f, 0, 1, "");
            D(Pm.BsSee, bs, "See-through", 0.65f, 0, 1, "How clearly goo shows through. What is behind takes on the skin's colour. 0 = nothing to be seen of it, 1 = as clear as glass");
            D(Pm.BsEdge, bs, "Edge", 0.6f, 0, 1, "How much denser the skin looks towards its outline");
            D(Pm.BsShine, bs, "Shine", 0.6f, 0, 1, "Highlights on the skin. 0 = dull");
            D(Pm.BsThin, bs, "Thins out", 0.4f, 0, 1, "How much paler and clearer the skin gets as it is stretched");
            D(Pm.BsSwells, bs, "Swells", 1f, 1, 5, "How many times bigger it is when full: it starts as big as FILL SHAPE says and grows with the goo in it. The opening stays as wide as it is. 1 = stays the same");
            D(Pm.BsWeight, bs, "Goo weight", 0f, 0, 1, "How heavy the goo in it is. The heavier and fuller, the further it hangs down, the longer its neck gets, the slower it swings, and the flatter and wider it lies on things. 0 = as if filled with air, 1 = very heavy. How fast goo runs down inside is Gravity in FILL");
            D(Pm.BsSag, bs, "Sag", 0f, 0, 1, "How far its own weight pulls it down: it tips over at its neck. 0 = it stands stiff, 1 = it hangs straight down. It goes where the goo's gravity goes (Gravity direction)");
            D(Pm.BsPush, bs, "Pump push", 0f, 0, 1.5f, "How hard each push of goo throws it forward: longer, slimmer and straighter for a moment");
            D(Pm.BsBounce, bs, "Bounce", 0.6f, 0, 1, "How long it goes on swinging. 0 = it settles at once");
            D(Pm.BsSpeed, bs, "Swing speed", 1f, 0.2f, 3, "Low = heavy and slow, high = light and quick");
            D(Pm.BsFirm, bs, "Firm when full", 0.5f, 0, 1, "How much the pressure straightens and stiffens it as it fills");
            D(Pm.BsFollow, bs, "Follows the item", 0f, 0, 1.5f, "How much it is thrown about when its item moves or turns. 0 = not at all");
            D(Pm.BsBob, bs, "Bobs by itself", 0f, 0, 2, "Swings a little all the time while it is limp, and less the fuller it is. 0 = not at all");
            D(Pm.BsNeck, bs, "Neck", 0.35f, 0.1f, 1, "Which part of its length bends when it sags and swings, from the opening on. Low = it tips over right at the opening and the body keeps its shape; 1 = it bends along its whole length");
            D(Pm.BsDraw, bs, "Neck stretch", 0.5f, 0, 1.5f, "How much longer and slimmer the weight of the goo draws the neck (with Goo weight). 0 = it keeps its length");
            D(Pm.BsHit, bs, "Collision", 0, 0, 1, "On: what is ticked for this goo on the Surfaces page, the floor and Plane Collider planes push dents into it, and it comes to lie on them. It is flat and faces the camera: things dent it where they cross that flat piece", true);
            D(Pm.BsSoft, bs, "Softness", 0.5f, 0, 1, "With Collision: high = it is dented deeply and stays where it is; low = it is hardly dented and is pushed aside");

            // 0.25.0
            const string se = "Ocean", racing = " Better not keyed: while it changes, the waves race";
            D(Pm.SeaHigh, se, "Sea waves", 0, 0, 3, "How high the waves are from trough to crest, m. 0 = no ocean, a puddle as before");
            D(Pm.SeaLong, se, "Wave length", 4, 0.3f, 30, "From crest to crest, m. Longer waves run faster. For natural waves some 15 to 40 times Sea waves." + racing);
            D(Pm.SeaDir, se, "Direction", 0, -180, 180, "Where the waves roll to, degrees: 0 = towards the item's front, where the beach is, 90 = to its right." + racing);
            D(Pm.SeaMix, se, "Mixed directions", 0.35f, 0, 1, "0 = long, neat rows; 1 = waves from all sides, a confused sea");
            D(Pm.SeaSharp, se, "Sharp crests", 0.5f, 0, 1, "0 = round, soft swell; 1 = pointed crests between wide troughs");
            D(Pm.SeaSmall, se, "Small waves", 1, 0, 3, "Fine ripples of the wind on the big waves. 0 = as smooth as oil");
            D(Pm.SeaSpeed, se, "Sea speed", 1, 0, 3, "1 = as fast as real water." + racing);
            D(Pm.SeaWhite, se, "Whitecaps", 0.2f, 0, 1, "How many crests turn white: 0 = none, 1 = nearly all");
            D(Pm.SeaTrail, se, "Foam trails", 3, 0.1f, 12, "Seconds foam stays on the water behind a crest while it thins out into lace");
            D(Pm.SeaLace, se, "Foam size", 0.3f, 0.05f, 3, "How big the holes in the foam are, m");
            D(Pm.SeaBody, se, "Foam on bodies", 0.6f, 0, 2, "White water round the bodies and items on its Surfaces page where waves run past them");
            D(Pm.SeaClear, se, "Water clarity", 3, 0.5f, 30, "How many metres one sees into the water. With Sea waves on this takes the place of See-through. What shows the bottom: the scene's own with See the real bottom on, or the floor it lies on, as if it were Depth deep");
            D(Pm.SeaShore, se, "Shore", 0, 0, 40, "0 = open sea. Above 0: a beach on the item's front side, and this is how wide the shallows before it are, m. Waves turn towards it, rise and break there");
            D(Pm.SeaBreak, se, "Breakers", 0.7f, 0, 1.5f, "With Shore: how much waves rise and lean forward before they break, and how white they turn");
            D(Pm.SeaWash, se, "Wash", 1.5f, 0, 10, "With Shore: how far water runs up the beach before it drains back, m. That much of the item's front side is beach");
            D(Pm.SeaDry, se, "Wet sand", 10, 0, 30, "With Shore: seconds until the sand the water leaves behind is dry again. It fades where it lies. 0 = no wet sand");
            D(Pm.SeaSlope, se, "Beach slope", 0, 0, 30, "With Shore: how steep the beach is, degrees, so that the wash lies on it. 0 = a flat floor");

            // counts: whole ones, and no more than a frame can bear
            Limit(0, 30, Pm.SeaHigh);
            Limit(0.1f, 500, Pm.SeaLong);
            Limit(-3600, 3600, Pm.SeaDir);
            Limit(0, 20, Pm.SeaSmall, Pm.SeaSpeed);
            Limit(0.05f, 60, Pm.SeaTrail);
            Limit(0.01f, 50, Pm.SeaLace);
            Limit(0, 10, Pm.SeaBody);
            Limit(0.02f, 500, Pm.SeaClear);
            Limit(0, 3, Pm.SeaBreak);
            Limit(0, 300, Pm.SeaDry);
            Limit(0, 60, Pm.SeaSlope);
            Limit(1, 50, Pm.FlPulses);
            Limit(60, FillSim.Most, Pm.FlDetail);
            Limit(0.02f, 60, Pm.FlTime);
            Limit(0.1f, 500, Pm.FlAmount);
            Limit(0.05f, 30, Pm.FlSpeed);
            Limit(0, 4, Pm.FsStretch);
            Limit(0.01f, 100, Pm.FsSize);
            Limit(0.1f, 50, Pm.BsSwells);
            Limit(0, 3, Pm.BsSag, Pm.BsWeight);
            Limit(0, 5, Pm.BsPush, Pm.BsFollow, Pm.BsBob);
            Limit(0.05f, 6, Pm.BsSpeed);
            Limit(0.08f, 1, Pm.BsNeck);
            Limit(0, 1, Pm.BsSoft, Pm.FlKeep, Pm.FlWhirl);
            Limit(0, 6, Pm.FlSwirl);
            Limit(0, 4, Pm.BsDraw);
            Limit(0, 2, Pm.FsRound);
            Limit(-300, 300, Pm.FsBend);
            Limit(1, 500, Pm.Pulses);
            Limit(1, 60, Pm.BurstFingers);
            Limit(1, 200, Pm.Strands);
            Limit(40, 5000, Pm.PoolLimit);
            Limit(0, 200, Pm.FbStrands);
            Limit(0, 1000, Pm.FbDrops);
            Limit(0, 30, Pm.FbFly);
            Limit(0, 1, Pm.FbBreak, Pm.FbVaried);
            Limit(1, BubbleSet.Most, Pm.BbCount);
            Limit(0, 2000, Pm.BbSteady);
            Limit(0.0002f, 0.5f, Pm.BbSize);
            Limit(0, 60, Pm.BbOver);
            Limit(0, 180, Pm.BbSpread);
            Limit(0.02f, 3600, Pm.BbLife);
            Limit(0, 20000, Pm.RainRate);
            Limit(0, 20, Pm.RainDensity);
            Limit(32, 256, Pm.PudDetail);
            Limit(0, 20, Pm.PudDepth);
            Limit(2001, 5000, Pm.PudQueue);
            Limit(0, 20, Pm.PudSplash);
            Limit(0.2f, 6, Pm.MeshDetail);
            // angles of a cone
            Limit(0, 180, Pm.BurstSpread, Pm.Spread);
            Limit(0, 80, Pm.RainSpread);
            // seconds, though their sliders end at 1
            Limit(0, 60, Pm.BurstTime);
            Limit(0.02f, 60, Pm.FbOut);
            Limit(0, 10, Pm.FbFall);
            Limit(0, 0.95f, Pm.FbMiddle);
            Limit(0.02f, 10, Pm.UvScale);
            Limit(0, 2, Pm.Kind);
        }

        public static float[] Defaults()
        {
            var v = new float[(int)Pm.Count];
            for (int i = 0; i < v.Length; i++) v[i] = All[i].Default;
            return v;
        }
    }
}
