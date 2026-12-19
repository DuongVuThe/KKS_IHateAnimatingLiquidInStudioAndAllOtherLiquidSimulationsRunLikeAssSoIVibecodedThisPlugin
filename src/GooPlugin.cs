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
        public const string Version = "0.15.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyboardShortcut> WindowHotkey;
        internal static ConfigEntry<string> ClosedFolds;

        private void Awake()
        {
            Log = Logger;
            WindowHotkey = Config.Bind("General", "WindowHotkey", new KeyboardShortcut(KeyCode.G, KeyCode.LeftControl, KeyCode.LeftAlt), "Opens the plugin window.");
            ClosedFolds = Config.Bind("General", "ClosedFolds", "", "Which sections of the window are folded (kept by the window).");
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
        }

        private void OnApplicationQuit() { ParallelFor.Shutdown(); }
    }
}
