# IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin

A Koikatsu Sunshine Studio (CharaStudio) plugin for stringy, sticky, dripping goo, rain and puddles that you can pose, animate with Timeline and save in your scene.

It is not a real fluid simulation. The goo is a set of strings made of small blobs that stretch, thin out, gather into heads and snap, stick to skin and items, and pile up in slow heaps. It is drawn flat in one pass, so it stays fast enough to animate in Studio.

Formerly called String Goo.

## What it can do

- **Goo sources:** add a source to any item or character and choose goo, rain (a shower) or a puddle (a bath).
- **Shooting:** pour, squirt, burst and fade burst (juice strands), with control over speed, spread, thickness and stickiness.
- **Strings:** strings between a source and another point, such as saliva between lips, that stretch, sag and snap.
- **Sticking:** goo lands on skin and items, hangs as webs, drips, and gathers into creeping heaps.
- **Paint tool:** draw juice strands or juice around a spot directly on a body, and erase them.
- **Rain:** drops with splashes, crowns, trails and wet patches that dry over time.
- **Puddles:** water surfaces that ripple when something lands in them.
- **Bubbles:** bubbles in the goo, and on bodies when BubbleBody is installed.
- **Look:** a built-in flat look with colour, opacity, shading, outline, clear "love juice" and draw order (render queue), or a mesh drawn with any item's material through MaterialEditor.
- **Surfaces:** choose which meshes goo lands on (add the selected item, or scan meshes), plus a floor and DynamicBone Plane Collider planes.
- **Timeline:** key the actions and settings, record a pass so scrubbing and video exports play back the same every time, and turn a movement into fade burst keys.
- **Presets:** built-in and your own physics and look presets.
- **Speed:** detail and speed options for slower PCs.
- **Saving:** everything is saved in the Studio scene.
- **Clear and freeze:** clear all goo (with undo), or freeze it in place.

Open the window in Studio with **Ctrl+Alt+G** (you can change it in the BepInEx config).

## Requirements

- Koikatsu Sunshine with BepInEx 5
- KKSAPI (KKAPI) and ExtensibleSaveFormat (both in KKS_ModdingAPI)
- Optional: Timeline, MaterialEditor, BubbleBody, NodesConstraints, DynamicBone Plane Collider, Screencap or VideoExport

## Install

Copy `KKS_IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin.dll` to `BepInEx/plugins`.

Scenes made with String Goo still load, because the plugin keeps its old ID (`studio.string.goo`).

## Build

1. Copy the game DLLs listed in the `.csproj` into `lib/` (from the game's `KoikatsuSunshine_Data/Managed` folder and from BepInEx), or pass another folder with `-p:GameLib=<folder>`.
2. Run `dotnet build -c Release`. The DLL is written to `bin/`.

The shaders live in `unity/` (a Unity 5.6.2f1 project). The built shader bundle, `build/stringgoo.unity3d`, is already included and is embedded in the DLL. Run `build.ps1 -unity <path to Unity.exe>` only if you change a shader.

## Credits

Rain splash pictures by Michael Dashow and Applesplosion, under CC BY 4.0. See `CREDITS.txt`.
