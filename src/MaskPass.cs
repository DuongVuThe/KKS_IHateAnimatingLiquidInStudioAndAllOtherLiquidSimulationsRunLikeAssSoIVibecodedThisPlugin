// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using HarmonyLib;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.13.0: with Screencap's "blackout" (Cutout) transparency, which VideoExport uses too, the scene is rendered once
    /// more as a mask: everything black on white. That render sends no callbacks and runs the goo's commands as they
    /// were, so bright goo stayed bright in the mask and came out dark, or black, in the picture. While the mask is made
    /// the goo is drawn black (the composite shader's _GooMask, a global).
    /// </summary>
    internal static class MaskPass
    {
        private static readonly int Mask = Shader.PropertyToID("_GooMask");

        public static void Hook()
        {
            try
            {
                var t = AccessTools.TypeByName("alphaShot.AlphaShot2");
                var m = t != null ? AccessTools.Method(t, "PerformCapture") : null;
                if (m == null || System.Array.FindIndex(m.GetParameters(), p => p.Name == "captureMask") < 0) return;
                new Harmony(GooPlugin.Guid + ".mask").Patch(m, new HarmonyMethod(typeof(MaskPass), nameof(Before)), null, null, new HarmonyMethod(typeof(MaskPass), nameof(After)), null);
            }
            catch (System.Exception x) { GooPlugin.Log.LogWarning("Pictures with Cutout transparency may show bright goo dark: " + x.Message); }
        }

        private static void Before(bool captureMask) { Shader.SetGlobalFloat(Mask, captureMask ? 1f : 0f); }

        private static void After() { Shader.SetGlobalFloat(Mask, 0f); }
    }
}
