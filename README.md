# IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin

A Studio (CharaStudio) plugin for Koikatsu and Koikatsu Sunshine, for stringy, sticky, dripping goo, rain and puddles that you can pose, animate with Timeline and save in your scene.

It is not a real fluid simulation. The goo is a set of strings made of small blobs that stretch, thin out, gather into heads and snap, stick to skin and items, and pile up in slow heaps. It is drawn flat in one pass, so it stays fast enough to animate in Studio.

**New here? The [illustrated guide](docs/GUIDE.md) shows every step with pictures and clips.**

## What it can do

- **Goo sources:** add a source to any item or character and choose goo, rain (a shower) or a puddle (a bath).
- **Shooting:** pour, squirt, burst and fade burst (juice strands that let go, fly on, break up and vanish), with control over speed, spread, thickness and stickiness.
- **Fill:** pump goo into half of an unseen ball or bottle. It comes in surges, bursts apart, runs down the curved inside with folds, drips and threads, and fills up; the shape can be keyed and squeezed, and opened to let the goo run out. Give it a see-through skin and it is a balloon: it swells, hangs from a long neck, bounces with each push of the pump, and is dented by what it touches.
- **Strings:** strings between a source and another point, such as saliva between lips, that stretch, sag and snap.
- **Two-point strings:** click two points to put strings between them. They can also run without physics: they keep their shape, and you set how far they hang and how much they swing.
- **Sticking:** goo lands on skin and items, hangs as webs, drips, and gathers into creeping heaps. In Koikatsu Sunshine it keeps its place on skin moved by Squish, Jiggle or BubbleBody.
- **Paint tool:** draw juice strands or juice around a spot directly on a body, and erase them. The camera stays free while the brush is on (Ctrl + drag turns it anywhere), the mouse wheel sets the brush size, and Ctrl+Z undoes strokes one by one (the last 20 are kept).
- **Rain:** drops with splashes, crowns, trails and wet patches that dry over time.
- **Puddles:** water with depth: an oval, a rectangle, or any shape you paint on the floor or an item. The faster something hits it, the higher the waves, with splashing drops and crowns. The water can mirror the scene, as strongly as you like.
- **Ocean:** turn a puddle of up to 100 m into a calm, rough or stormy sea, a beach with breakers and wet sand, or a clear lagoon, with whitecaps, foam trails and splashes on bodies. It loops without a seam.
- **Mirrors and monitors:** goo shows in Studio's mirror items and in the picture of camera items.
- **Bubbles:** bubbles in the goo, and on bodies when BubbleBody is installed (Koikatsu Sunshine).
- **Look:** a built-in flat look with colour, opacity, shading, outline, clear "love juice" and draw order (render queue), or a mesh drawn with any item's material through MaterialEditor.
- **Surfaces:** choose which meshes goo lands on (add the selected item, or scan meshes), and for each item whether goo from inside may fly out through it, plus a floor and DynamicBone Plane Collider planes.
- **Timeline:** key the actions and settings, record a pass so scrubbing and video exports play back the same every time, loop a pile while goo is still poured on it, and turn a movement into fade burst keys.
- **Presets:** built-in and your own physics and look presets.
- **Speed:** detail and speed options for slower PCs.
- **Saving:** everything is saved in the Studio scene.
- **Clear and freeze:** clear all goo (with undo), or freeze it in place.
- **Shortcuts:** keys of your own for clearing, drawing and going from one goo to the next.

Open the window in Studio with **Ctrl+Alt+G** (you can change it in the BepInEx config).

## Requirements

- Koikatsu or Koikatsu Sunshine, with BepInEx 5
- The modding API (KKAPI in Koikatsu, KKSAPI in Koikatsu Sunshine) and ExtensibleSaveFormat
- Optional: Timeline, MaterialEditor, BubbleBody (Koikatsu Sunshine only), NodesConstraints, DynamicBone Plane Collider, Screencap or VideoExport

## Install

Copy the DLL for your game to `BepInEx/plugins`:

- Koikatsu: `KK_IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin.dll`
- Koikatsu Sunshine: `KKS_IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin.dll`

## Licence

The code is open source under the [GNU GPL, version 3](LICENSE), with [extra permissions](LICENSE-EXTRA.md):

- You may use, copy, change, share and sell it. You don't have to credit anyone.
- If you share something that contains or builds on this code, its source must be open too, under the same licence.
- Pictures, videos and scenes you make with the plugin are yours, also for commercial use. Only the rain splash pictures need a credit line: see [LICENSE-EXTRA.md](LICENSE-EXTRA.md).

## Credits

Rain splash pictures by Michael Dashow and Applesplosion, under CC BY 4.0. See `CREDITS.txt`.
