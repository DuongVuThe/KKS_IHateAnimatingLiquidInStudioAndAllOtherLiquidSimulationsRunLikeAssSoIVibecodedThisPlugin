// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using KKAPI.Studio;
using KKAPI.Studio.SaveLoad;
using UnityEngine;


namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin (formerly String Goo): stringy, bubbly goo for Studio.
    ///
    /// Not a fluid: strings of blobs that stretch, thin out, gather into heads and snap, stick to skin as webs,
    /// and pile up in slow heaps. Drawn flat, as camera-facing splats merged and cut in one pass, so it costs
    /// little and merges with rounded edges.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("CharaStudio")]
    [BepInDependency(KKAPI.KoikatuAPI.GUID)]
    [BepInDependency(TimelineClock.TimelineGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class GooPlugin : BaseUnityPlugin
    {
        /// <summary>Kept from String Goo: scenes, Timeline keys and the config file are saved under it.</summary>
        public const string Guid = "studio.string.goo";
        public const string Name = "IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin";
        public const string Version = "1.0.5";

        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyboardShortcut> WindowHotkey;
        internal static ConfigEntry<KeyboardShortcut> KeyClear, KeyClearAll, KeyDraw, KeyNext, KeyPrevious;
        internal static ConfigEntry<bool> InMirrors, InScreens;
        internal static ConfigEntry<string> ClosedFolds;
        internal static ConfigEntry<bool> PairStill;
        internal static ConfigEntry<float> PairBend, PairSwing;

        private void Awake()
        {
            Log = Logger;
            WindowHotkey = Config.Bind("General", "WindowHotkey", new KeyboardShortcut(KeyCode.G, KeyCode.LeftControl, KeyCode.LeftAlt), "Opens the plugin window.");
            InMirrors = Config.Bind("General", "GooInMirrors", true, "Goo is seen in mirrors and in water that mirrors. Each mirror in view then takes a little longer to draw.");
            InScreens = Config.Bind("General", "GooInScreens", true, "Goo is seen by the cameras of Studio items, such as a camera with its monitor. Each of them that has goo in view then takes a little longer to draw.");
            KeyClear = Config.Bind("Shortcuts", "Clear this", KeyboardShortcut.Empty, "Takes away the goo of the source that is open in the window, as its button does. Works with the window closed too.");
            KeyClearAll = Config.Bind("Shortcuts", "Clear all", KeyboardShortcut.Empty, "Takes away all goo, as its button does. Works with the window closed too.");
            KeyDraw = Config.Bind("Shortcuts", "Start or stop drawing", KeyboardShortcut.Empty, "Turns the brush on or off. Opens the window if it is closed, because the brush needs it.");
            KeyNext = Config.Bind("Shortcuts", "Next goo", KeyboardShortcut.Empty, "Opens the goo source after this one.");
            KeyPrevious = Config.Bind("Shortcuts", "Previous goo", KeyboardShortcut.Empty, "Opens the goo source before this one.");
            ClosedFolds = Config.Bind("General", "ClosedFolds", "", "Which sections of the window are folded (kept by the window).");
            PairStill = Config.Bind("New two-point strings", "NoPhysics", false, "New two-point strings keep their shape (as last chosen in the window).");
            PairBend = Config.Bind("New two-point strings", "BendsDown", 0.1f, "How far they hang, times the way between their ends (as last chosen in the window).");
            PairSwing = Config.Bind("New two-point strings", "Swings", 0f, "How much they swing behind a moving body, 0 to 1 (as last chosen in the window).");
            if (!StudioAPI.InsideStudio) return;

            GooSystem.Create();
            GooWindow.Create();
            StudioSaveLoadApi.RegisterExtraBehaviour<GooSceneData>(Guid);
            // KKAPI refuses Timeline registration while plugins are still loading
            StartCoroutine(RegisterWhenReady());
            Log.LogInfo(Name + " " + Version + " loaded. Timeline " + (TimelineClock.Installed ? "found." : "not found."));
        }

        private System.Collections.IEnumerator RegisterWhenReady()
        {
            yield return null;
            GooInterpolables.RegisterAll();
            MaskPass.Hook();
            StudioUndo.Hook();
        }

        private void OnApplicationQuit() { ParallelFor.Shutdown(); }
    }
}
