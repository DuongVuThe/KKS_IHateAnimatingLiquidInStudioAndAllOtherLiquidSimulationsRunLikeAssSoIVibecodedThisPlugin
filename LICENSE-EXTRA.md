# Licence, in plain words

Copyright (C) 2026 DuongVuThe

The code in this repository is free software under the **GNU General Public License, version 3**. The full text is in [LICENSE](LICENSE). This page adds permissions to it (section 7 of that licence allows this). It takes no right away from you.

**In short:** use it, copy it, change it, share it, even sell it. You don't have to credit anyone. If you share a plugin that contains or builds on this code, its source must be open too, under the same licence. What you make with the plugin in Studio is yours.

## What the GPL asks of you

- **You share your version, or a project that uses this code:** give people its complete source code, and put it under the GPL version 3 as well. Keep the licence texts with it, and say that you changed it.
- **You only use it yourself:** you owe nothing. You don't have to publish anything.
- There is no warranty.

## Extra permissions

### 1. No credit needed

You may leave out the copyright notice above and don't have to name the author. The licence itself still applies and has to stay with the code.

### 2. The game and other plugins

You may combine this code with the following and share the result, even though their licences are different or closed:

- the games Koikatsu and Koikatsu Sunshine, with their own files
- the Unity engine
- the plugins and libraries this code loads into or talks to: BepInEx, Harmony, the modding API (KKAPI, KKSAPI), ExtensibleSaveFormat, Sideloader, Timeline, MaterialEditor, NodesConstraints, DynamicBone Plane Collider, BubbleBody, Squish, Jiggle, Screencap and VideoExport

You don't have to supply the source code of those. This is only about parts like these, which the plugin needs or works with. It does not allow you to build a closed plugin on this code.

### 3. Pictures, videos and scenes

Pictures and videos of scenes that use the plugin, and the Studio scenes themselves, are not covered by the GPL. You may use, share and sell them, also commercially, without credit to this plugin and without sharing any source.

There is one exception, for the rain pictures.

## The rain pictures are not mine

The splashes, crowns and wet patches of rain and puddles use pictures by two other artists. They are under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), not under the GPL, and the permissions above don't cover them. CC BY 4.0 allows commercial use too, but asks for credit:

- **You share the plugin or its files:** keep [CREDITS.txt](CREDITS.txt) with it.
- **You publish a picture or video in which rain splashes, puddle crowns or wet patches can be seen:** add this line, for example in the description:

> Rain splash pictures: "Raindrop Animations" by Michael Dashow (https://mdashow.itch.io/) and "Watercolor Splatter" by Applesplosion, CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/), cut and scaled

Goo, strings, bubbles, falling drops and the water of puddles don't use these pictures. If you don't want to give this credit, switch the pictures off:

- in every rain source, set **Splash strength** and **Wet patch size** to 0 (**Look** page)
- in every puddle source, set **Splash amount** to 0 (**Puddle** page); this also stops the water from splashing
