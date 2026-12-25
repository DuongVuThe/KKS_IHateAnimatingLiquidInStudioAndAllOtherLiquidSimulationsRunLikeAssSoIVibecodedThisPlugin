# How to use the plugin

Pictures and clips on this page were made in Koikatsu Studio. Koikatsu Sunshine has the same window and the same buttons.

**Start here**

1. [Install and open the window](#1-install-and-open-the-window)
2. [Your first goo, in a minute](#2-your-first-goo-in-a-minute)
3. [The window](#3-the-window)

**What you can make**

4. [Pour, squirt, burst, fade burst](#4-pour-squirt-burst-fade-burst)
5. [Strings](#5-strings)
6. [Painting by hand](#6-painting-by-hand)
7. [Rain](#7-rain)
8. [Puddles and baths](#8-puddles-and-baths)
9. [Bubbles](#9-bubbles)

**Finishing**

10. [Colour and look](#10-colour-and-look)
11. [Timeline and video](#11-timeline-and-video)
12. [Speed](#12-speed)
13. [Saving](#13-saving)
14. [When something looks wrong](#14-when-something-looks-wrong)
15. [Koikatsu and Koikatsu Sunshine](#15-koikatsu-and-koikatsu-sunshine)

---

## 1. Install and open the window

1. Copy the DLL for your game to `BepInEx/plugins`. The name of the Koikatsu one starts with `KK_`, the Koikatsu Sunshine one with `KKS_`.
2. Start Studio (`CharaStudio.exe`).
3. Press **Ctrl+Alt+G**. The window opens. The same keys close it.

You can change the keys in the BepInEx settings (`WindowHotkey`). If you want to animate goo, install the Timeline plugin as well.

## 2. Your first goo, in a minute

Goo comes out of a **goo source**. A source sits on an item or a folder in your scene, and the goo falls on whatever you tell it to land on.

![Honey squirting onto a ball](media/first.gif)

1. Add an item for the goo to land on, for example a sphere, and a **folder** above it. The folder is where the goo comes out.
2. Select the folder in the Workspace and press **+ New** in the plugin window. The source now sits on the folder and points down.
3. Select the sphere in the Workspace. In the plugin window open the **Surfaces** page and press **Add selected**.
4. Press **SQUIRT**.
5. Click a name under **PHYSICS PRESETS** on the right, for example Honey or Slime, and press **SQUIRT** again.

![The buttons for the first goo](media/w_first.png)

| | |
|---|---|
| **1** | **+ New** makes a source on the selected item or folder |
| **2** | The **Surfaces** page |
| **3** | **Add selected**: goo lands on the item or character you selected |
| **4** | **SQUIRT** |

Goo always lands on the floor too, unless you switch **Floor** off on the Surfaces page.

> **Goo goes straight through my item.** It isn't on the list of that source yet. Do step 3. Each source has its own list.

**Goo from a character.** A source can't sit on a character itself. Parent a folder or an item to the body part in the Workspace, then put the source on that folder. The source follows the body.

## 3. The window

![The parts of the window](media/w_parts.png)

| | |
|---|---|
| **1** | The source you are editing. **◄ ►** go to the other sources, **+ New** adds one, **Remove** deletes this one |
| **2** | Actions. Press one and it happens now |
| **3** | **Clear this** takes away the goo of this source, **CLEAR ALL** takes away all goo, **Undo clear** brings it back. **Freeze** stops all goo where it is |
| **4** | Pages with the settings |
| **5** | Presets. They are the quickest way to a good result |

Each page has sections that fold when you click their title. **Reset** in a title puts that section back to its defaults.

Drag the title to move the window. Drag the triangle in the bottom right corner to make it larger or smaller.

### A slider row

![A slider row](media/w_slider.png)

| | |
|---|---|
| **1** | The slider covers the useful range |
| **2** | The number box also takes values beyond the slider's ends |
| **3** | **R** puts the default back. A gold name means the value was changed |
| **4** | **O** offers this setting in Timeline's list |
| **5** | **K** puts a key with this value at Timeline's cursor |
| **6** | **?** explains the setting |

O and K are there only when the Timeline plugin is installed.

### The pages

| Page | What is on it |
|---|---|
| **Source** | What it is (goo, rain or puddle), its name, what it sits on and which way it points |
| **Shooting** | Settings of POUR, SQUIRT, BURST, FADE BURST and BUBBLES. For rain this page is called **Rain**, for a puddle **Puddle** |
| **Strings** | How strings stretch and snap, and STRINGS between two points |
| **Landing** | How goo sticks, slides, drips and piles up |
| **Look** | Colour, opacity, shading, outline, draw order |
| **Surfaces** | What goo lands on, the paint brushes, and two-point strings |
| **Timeline** | Keys, loops, and recording a pass |
| **Speed** | How long goo takes per frame, and how to make it lighter |

### Presets

**PHYSICS PRESETS** change how goo moves and leave its colour alone. **SHADER PRESETS** change the colour and the look and leave the movement alone. Pick one of each.

To keep your own settings, type a name under **YOURS** and press **Save new**.

## 4. Pour, squirt, burst, fade burst

**POUR** starts a steady flow. The button then says **STOP**.

![Pouring](media/pour.gif)

- **Speed** and **Amount** change how much comes out. Below 0.6 the goo swells into drops, above that it pours as a rope.
- **Pulsing** makes the flow come in pulses.

**SQUIRT** gives a few strong pulses, one after the other (see the clip in [chapter 2](#2-your-first-goo-in-a-minute)). Set how many with **Pulses** and how far apart with **Interval**.

**BURST** lets one big load go at once. It tears into strings as it flies.

![A burst](media/burst.gif)

- **Strength** is how fast it leaves, **Spread angle** how wide it goes (0 is straight, 180 is all round).

**FADE BURST** is a burst that turns see-through and is gone after a moment. It leaves nothing behind.

![Fade bursts](media/fade.gif)

- **Fades after** and **Fade time** set how long it lasts.
- By default it flies through everything. Switch **Pass through surfaces** off if it should land.

**Which way does it point?** On the **Source** page, click the button that says **-Y** to go through the six directions. **Aim up/down** and **Aim left/right** turn it further. Turning the folder in Studio works too.

## 5. Strings

### From the source to another point

![Strings between two balls](media/strings.gif)

1. On the **Source** page, select a second item or folder in the Workspace and press **Set to selected** under **OTHER END**.
2. Press **STRINGS**.

The strings hang between the two places and stretch when you move one of them. On the **Strings** page, **Strands** is how many there are and **Snaps at** the length at which they break.

### Between two points you click

These strings form when two places come close and snap when they move apart, again and again. They suit animations.

![Two-point strings snapping and forming again](media/twopoint.gif)

1. Add both items (or characters) on the **Surfaces** page.
2. In the **PAINT** section switch on **Paint with the left mouse button** and choose **Two points**.
3. Click the first place, then the second. You may turn the camera between the two clicks. A short right click starts again.
4. Switch the brush off.

![Settings of a two-point string](media/w_twopoint.png)

- **Snaps at (cm)** is how far apart they break, **Forms at (cm)** how close they must come to form again.
- **Strings** is how many run side by side, **Thickness** how thick they are.
- **Pass through surfaces** lets them hang through things that are in the way.

These strings are simulated. If the two places stay apart, a string sags and may tear by itself after a second or two, before it reaches **Snaps at**.

**No physics (keeps its shape)** turns a string into a simple curve between its ends. Use it when a string should stay as long as the places are apart, or when a fast movement throws the strings about. **Bends down** sets how far they hang, **Swings** how much they trail behind a movement.

![Strings without physics](media/still.gif)

## 6. Painting by hand

![Painting on a ball, erasing, and undo](media/paint.gif)

1. Add what you want to paint on, on the **Surfaces** page.
2. In the **PAINT** section switch on **Paint with the left mouse button**.
3. Choose a brush and draw on the surface.

![The brushes](media/w_paint.png)

| Brush | What it does |
|---|---|
| **Splat** | A splat where you click |
| **Drip line** | A line of drops |
| **Strand** | A thin strand |
| **Smear** | A thin streak |
| **Juice strand** | A crooked strand that ends in a drop |
| **Juice around** | One click makes strands in all directions |
| **Erase** | Takes goo away. **Only this source** leaves the goo of other sources |
| **Puddle** | Real water in the shape you draw. See [Paint a puddle](#paint-a-puddle) |
| **Two points** | See [Strings](#between-two-points-you-click) |

- **Size:** turn the mouse wheel over the surface.
- **Camera:** hold **Ctrl** and drag, or start dragging beside the surface. The right and middle mouse buttons work as always.
- **Undo:** **Ctrl+Z** or **Undo stroke** takes back the last 20 strokes, one at a time.
- Painted goo stays when you press CLEAR ALL. To remove it as well, press **Clear painted goo too**.

Switch the brush off when you are done.

## 7. Rain

![Rain on a ball and the floor](media/rain.gif)

1. Put a folder above your scene, select it and press **+ New**.
2. On the **Source** page choose **Rain / shower**.
3. Add what gets wet on the **Surfaces** page.
4. Press **RAIN**.

![The Rain page](media/w_rain.png)

- **Area X** and **Area Z** are the size of the area it falls from. For a shower make it small.
- **Density** is how much it rains, **Power** how hard. Both are under the buttons on every page, so you can key them to let rain build up.
- **Wind X** and **Wind Z** push it sideways.
- Drops splash and leave wet patches that dry. **Stays on surfaces** makes some drops stay and run down.

## 8. Puddles and baths

![A ball dropped into a puddle](media/puddle.gif)

1. Put a folder where the water should be, just above the floor. Select it and press **+ New**.
2. On the **Source** page choose **Puddle / bath**.
3. On the **Surfaces** page add what should make waves: items or characters.

The faster something hits the water, the higher the waves. A hard hit splashes.

![The Puddle page](media/w_puddle.png)

- **Size X** and **Size Z** set its size.
- **Puddle** has an uneven, rounded edge. For a bath choose **Rectangle** and lay it over the tub.
- **Depth** makes waves faster and higher. With 0 it is a flat film.
- **Splash amount** is how much water a hard hit throws up. 0 is none.
- **CALM** stops the ripples at once.

### Paint a puddle

![Painting a puddle, a second stroke that joins it, and a ball dropped in](media/paintpuddle.gif)

Draw the water with the brush instead of setting a size. You don't need a source or a folder first.

1. On the **Surfaces** page, in the **PAINT** section, switch on **Paint with the left mouse button** and choose **Puddle**.
2. Draw on the floor. The first stroke makes a puddle and a folder for it, and the window opens its **Puddle** page.
3. Draw more. Strokes that touch become one piece of water.
4. Switch the brush off. On the **Surfaces** page add what should make waves.

![The Puddle page of a painted puddle](media/w_paintpuddle.png)

| | |
|---|---|
| **1** | **Painted**: the shape is the one you draw. Click it on any puddle source to draw that one |
| **2** | The brush for this puddle, on or off |
| **3** | **Add water** and **Rub out**. **Another puddle** starts a new one with the next stroke, with its own level and settings |
| **4** | **Brush size**, or turn the mouse wheel over the surface |
| **5** | **Undo stroke** (or **Ctrl+Z**), and **Clear shape** |

- **On an item:** first add it on the **Surfaces** page of the source you have open. Water stays level, so it needs a fairly flat place: a table works, a wall doesn't.
- **Move it:** move or turn the puddle's folder in the Workspace. Put the folder under an item and the water goes along.
- **Erase** in the PAINT section cuts painted water too.
- **Uneven edge** makes the edge less smooth. With 0 it follows your brush exactly.

> **The water doesn't show on an item.** Studio's own basic shapes are drawn very late, over the water. Painting on them sets this right by itself. If you move a puddle onto one later, raise **Draw order** on the **Puddle** page until the water shows.

## 9. Bubbles

![Bubbles](media/bubbles.gif)

Press **BUBBLES**. Bubbles grow at the source, push each other and pop. The settings are on the **Shooting** page.

- **Bubbles a press** and **Bubble size** set how many and how big.
- **Steady, a second** keeps them coming without pressing.
- Switch **Stick to the source** off and they fly away. A **Gravity** below 0 makes them rise.

## 10. Colour and look

Start with a **shader preset** on the right. The same goo with six of them:

![Six shader presets](media/looks.png)

Then change what you want on the **Look** page. Each source has its own look.

![The Look page](media/w_look.png)

- **COLOUR:** red, green, blue, and how see-through thin goo is.
- **OPACITY** and **SHADING:** how solid and how shiny it is.
- **OUTLINE AND EDGES:** a line round the goo, for a drawn look.
- **CLEAR LIQUID:** hardly any fill, a bright rim and glints.

### Goo and glass

Goo is drawn over everything see-through, so it shows in front of a glass that is really in front of it. Under **DRAW ORDER** set the render queue to **3000** and goo is sorted together with see-through things.

![Goo behind glass with Last and with 3000](media/order.png)

### Goo with any shader

Under **DRAWN WITH** choose **Material of an item (any shader)**, select an item and press **Set to selected item**. The goo becomes a mesh with that item's material. Change the shader, colours and textures on the item with MaterialEditor. The item can be hidden.

![Goo drawn with an item's material](media/material.png)

## 11. Timeline and video

You need the Timeline plugin.

### Set keys

1. Put Timeline's cursor where something should happen.
2. Press the small **K** beside an action, for example beside **BURST**. The key is set, and the track is made if there is none.

For a slider, press the **K** in its row. If you want to work in Timeline's own list, press **O** first: it only offers the sliders you picked. The buttons are always offered.

![A burst keyed in Timeline](media/timeline.gif)

Triggers (squirt, burst, strings, clear) fire once each time their value goes from 0 to 1, and again in every loop.

![The Timeline page](media/w_timeline.png)

### Loops

Goo that is left over goes on into the next loop. To start clean each time, switch on **Clear at loop start** on the **Timeline** page.

### Record a pass

Goo is a simulation, so it is a little different every time. Recording keeps one pass, frame by frame. After that you can scrub, and a video shows exactly what you saw.

1. On the **Timeline** page open the **RECORD** section (it starts folded), press **Record a pass** and let it play.
2. Leave **Use it** on.
3. If you change something, record again.

**Loop blend** melts the end of the loop into its start, so the loop has no jump. **Loops before** plays the loop first, so that goo is already there.

To keep the recording in the scene file, switch on **Save it in the scene** and confirm with **Yes**.

### Export a video

Record a pass, then export with VideoExport. For a seamless loop, switch **Realign** off and set **Prewarm** to 3 in VideoExport.

### Bursts that follow a movement

If a movement is already keyed in Timeline, the plugin can key a fade burst at each stroke. Select the movement's key at its deepest point, open **FADE BURST FROM A MOVEMENT** on the **Timeline** page, press **Use Timeline selection**, then **Write keys**.

## 12. Speed

![The Speed page](media/w_speed.png)

The **Speed** page shows how many milliseconds goo takes per frame. If your scene gets slow:

- Press **Fast** under **DETAIL**.
- Lower **Max blobs**. Each source has its own limit.
- Lower **Drawing detail** if goo fills much of the screen.
- Add only the parts goo touches: use **Scan selected** on the **Surfaces** page and tick single meshes.

If a scene is too slow for goo to keep up, goo runs slower on screen. An exported video still shows the full speed.

## 13. Saving

Everything is saved in the Studio scene: sources, settings, the goo that is lying there, strings and keys. Someone who opens the scene needs the plugin too.

Your own presets are kept in `BepInEx/config`, in `StringGoo.presets.txt` and `StringGoo.shaders.txt`.

## 14. When something looks wrong

| What you see | What to do |
|---|---|
| Nothing comes out | Check on the **Source** page that the source sits on something, and that **Freeze** is off |
| Goo falls through an item or character | Select it and press **Add selected** on the **Surfaces** page. Each source has its own list |
| Goo comes out the wrong way | Click the **-Y** button on the **Source** page |
| Goo lands in the air, or under the floor | Set **Floor height** on the **Surfaces** page |
| A puddle on an item can't be seen | Raise **Draw order** on the **Puddle** page |
| Goo shows in front of glass | Set **DRAW ORDER** to 3000 on the **Look** page |
| Old goo disappears | The source reached **Max blobs** (Speed page), or goo reached its **Lifetime** (Shooting page) |
| The camera doesn't turn | The brush is on. Hold **Ctrl** and drag, or switch it off |
| Timeline doesn't list a slider | Press **O** in the slider's row |
| Goo piles up from loop to loop | Switch on **Clear at loop start** |
| The video looks different from the screen | Record a pass first |
| Two-point strings fly about | Switch on **No physics (keeps its shape)** |

## 15. Koikatsu and Koikatsu Sunshine

The two versions do the same, with three small differences:

- Goo that follows Squish, Jiggle or BubbleBody works in Koikatsu Sunshine only, because those plugins exist only there.
- In Koikatsu, goo drawn with an item's material can have at most 65,000 corners. The window tells you when some is left out. Lower **Mesh detail** then.
- In Koikatsu, a square puddle stops at **Detail** 253 instead of 256.
