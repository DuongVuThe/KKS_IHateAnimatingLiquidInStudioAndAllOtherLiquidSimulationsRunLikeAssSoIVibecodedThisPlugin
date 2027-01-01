# How to use the plugin

Pictures and clips on this page were made in Koikatsu Studio. Koikatsu Sunshine has the same window and the same buttons.

**Start here**

1. [Install and open the window](#1-install-and-open-the-window)
2. [Your first goo, in a minute](#2-your-first-goo-in-a-minute)
3. [The window](#3-the-window)

**What you can make**

4. [Pour, squirt, burst, fade burst](#4-pour-squirt-burst-fade-burst), [fill an unseen ball or bottle](#fill-an-unseen-ball-or-bottle), and [a balloon](#a-balloon)
5. [Strings](#5-strings)
6. [Painting by hand](#6-painting-by-hand)
7. [Rain](#7-rain)
8. [Puddles and baths](#8-puddles-and-baths), and [an ocean](#an-ocean)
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

The **−** button at the top right minimizes the window to a small **Goo** button, so you see your scene. Drag the button wherever you like. Click it, or press **Ctrl+Alt+G**, and the window is back. **×** closes the window.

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

### Shortcuts

You can put these on keys of your own: **Clear this**, **Clear all**, **Start or stop drawing**, **Next goo** and **Previous goo**.

None of them has a key at first. Set the ones you want in the plugin settings (F1 in Studio, if you have the Configuration Manager), under **Shortcuts**. They also work while the window is closed. **Start or stop drawing** opens it, because the brush needs it.

A letter key does nothing while you type in a box. Press **Enter** or **Esc** to leave the box.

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
| **Shooting** | Settings of POUR, SQUIRT, BURST, FADE BURST, FILL and BUBBLES. For rain this page is called **Rain**, for a puddle **Puddle** |
| **Strings** | How strings stretch and snap, and STRINGS between two points |
| **Landing** | How goo sticks, slides, drips and piles up |
| **Look** | Colour, opacity, shading, outline, draw order |
| **Surfaces** | What goo lands on, the paint brushes, and two-point strings |
| **Timeline** | Keys, loops, and recording a pass |
| **Speed** | How long goo takes per frame, and how to make it lighter |

### Outside only

Goo lands on both sides of an item. If a source sits inside something, its goo is caught at the wall and never gets out.

To let it out, open the **Surfaces** page and press **Outside only** in the row of that item. Goo from inside then flies out through the wall. If it falls back onto the item, it lands on the outside as usual.

![The button in the row of an item](media/w_outside.png)

![Red: Outside only is on. Blue: it is off](media/outside.gif)

- Each source has its own setting for each item or character.
- The outside is the side you see. A room is seen from inside, so goo lands on its inner walls.
- A flat sheet has one outer side. Goo that comes from behind goes through it.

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

### Fill an unseen ball or bottle

**FILL** pumps goo hard into a ball or a bottle that nobody sees. You look into half of it, as if it was cut open: goo shoots in, bursts apart at the far end, runs down the curved inside in thick arms and fills the shape up.

![Goo pumped into a ball, twice](media/fill.gif)

1. Make a source on a folder. The opening of the shape is at the source, and the shape points where the source aims. For a ball above its opening, turn **Aim up/down** until it points up.
2. On the **Shooting** page open the **FILL SHAPE** section. A dotted line shows the shape. You see it only while this section is open, and never in pictures or videos.
3. Click **Sphere**, **Bottle**, **Flask**, **Teardrop** or **Glass**, and change the shape with the sliders.
4. Press **FILL**. Press it again for more.

![The sections FILL and FILL SHAPE](media/w_fill.png)

The clips use the look **Folded cream** (**Look** page). It shows the folds best.

**The goo** (section **FILL**)

- **Amount** is how much one press pumps in, in percent of the shape. The line above the sliders says how full it is.
- **Strength** is how fast it shoots in. **Duration** is how long one shot takes.
- **Thickness** goes from water (0) over cream (0.5) and honey (0.8) to a lump (1).
- **Walls first** pulls the goo along the walls before it fills the middle. **Cling** is how much stays hanging on them.
- **Layer** is how thick goo lies on the back wall before it slides down. **Aim to the back** sends the stream to the far end (0) or straight on to the back wall (1).
- **Folds** draws streaks and creases into the goo. **Flat tones** goes from soft shading (0) to a few clear tones, like a drawing (1).
- **Gravity** is how strongly it is pulled down; at 0 it floats. **Gravity direction** turns "down" to the side or upwards. When you turn it, the goo lets go of the wall for a moment, runs over and settles again. With **Gravity turns with the shape** on, "down" turns along when you turn the source.

![The same goo with gravity turned to the side, and upwards](media/fillgravity.gif)

**The stream** (also in **FILL**)

- **Surges:** one press comes in several strong pushes. 0 = the same force all the time.
- **Ragged:** lumps, thin parts, cords and loose drops. 0 = a smooth stream.
- **Splash:** how hard it bursts apart where it lands. 0 = it spreads out softly.
- **Threads:** thin threads and drips that hang from the goo. 0 = none.

![Left: these four sliders at 0. Right: as they are set at the start. Half speed](media/fillstream.gif)

**Swirls** (also in **FILL**)

- **Swirl** makes whirls in the goo, side by side, turning against each other. The pump, swinging and dents stir them up. 0 = none.
- **Swirl size** goes from many small whirls (0) to a few big ones (1).
- **Keeps swirling** is how much it goes on by itself. At 0 it calms down soon after the last push. Above 0 the goo never rests, which costs a little time in every frame.
- **Thickness** also sets how fast they turn: thin goo makes quick, tight spirals, thick goo slow, broad curls.

![Thickness 0.3, 0.8 and 1](media/balloonthick.gif)

**The shape** (section **FILL SHAPE**)

- **Size** makes all of it bigger or smaller, and the goo in it too, as if you scale an item. 1 = the size the other sliders say.
- **Roundness** goes from a flat bottom, as a bottle has (0), over a round bottom (1) to round all over, as a ball (2).
- **Depth** makes the shape round at the back. At 0 it is a flat slice, and the sliders of the stream, **Aim to the back**, **Layer**, **Folds** and **Flat tones** do nothing. A new **Depth** counts from the next time the shape is empty.

- Every slider can have Timeline keys. When the shape changes, its walls push the goo along.
- **Opening** goes from closed to open. While it is open, goo runs out of it and becomes ordinary goo that hangs, drips and lands.
- **Stretch** makes the walls give way, like a balloon. At 0 they are hard, like glass.
- **Turn to the camera** keeps the flat side towards you. Switch it off for a shape that lies on its side while the camera goes round it.
- **Draw over everything** shows the goo even when something is in front of it.

![A bottle squeezed with keys: the goo is pushed up, and part of it stays on the wall when the bottle is let go](media/fillsqueeze.gif)

### A balloon

The section **BALLOON SKIN** on the **Shooting** page puts a see-through skin around the shape. The skin grows with the goo in it, hangs from its neck and moves with every push of the pump.

![A balloon that hangs, and one that comes to lie on a box](media/balloon.gif)

1. Click **Balloon** in **BALLOON SKIN**. It sets the sliders of **FILL**, **FILL SHAPE** and **BALLOON SKIN**. **No skin** takes the skin off again.
2. Press **FILL**. **Pulses** and **Duration** in **FILL** say how often it is pumped and how long it takes.
3. Change the sliders. All of them can have Timeline keys.

![The section BALLOON SKIN](media/w_balloon.png)

**How it looks**

- **Skin colour**, **See-through**, **Edge** (how dense it is at the outline) and **Shine**. **Thins out** is how much paler it gets when it is stretched.
- **Swells** is how many times bigger it is when it is full.

**How it moves**

- **Goo weight** is how heavy the goo is. The heavier it is, the further the balloon hangs down, the longer its neck gets, the slower it swings, and the flatter and wider it lies on things. 0 = as if filled with air, 1 = very heavy.
- **Sag** is how far it tips over at its neck. **Neck** is how much of its length bends, and **Neck stretch** how much the weight draws the neck out.
- **Pump push** is how hard each push throws it forward. **Bounce** is how long it goes on swinging, and **Swing speed** how quickly.
- **Firm when full** makes it straighter and stiffer as it fills.
- **Follows the item** throws it about when its item moves. **Bobs by itself** keeps it swinging a little all the time.

![Heavy goo on the left, light goo on the right](media/balloonweight.gif)

**What it touches**

- Switch on **Collision**. Then the meshes ticked on the **Surfaces** page, the floor and Plane Collider planes dent it, and it lies down on them. **Softness** is how deep the dents get.
- The balloon is flat and faces the camera, so things dent it where they cross that flat piece. Pressing on it straight from the front shows nothing, and looking straight along its opening shows it narrow.
- It doesn't push things away, and two balloons don't dent each other.
- Something that goes through it very fast can slip inside for a moment.

### Loop a fill

A shape that gets fuller in every loop can't loop by itself. Switch on **Clear at loop start** on the **Timeline** page, or start with a full shape and an open **Opening**.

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

### Reflections in the water

![Two balls and a stream of goo; their reflection fades in](media/mirror.gif)

1. On the **Puddle** page switch on **Mirror the scene**.
2. Set how strong it is with **Mirror strength**: 0 is none, 1 makes the water a full mirror.

Characters, items, goo and the map are reflected, and waves bend the picture. Both settings can be keyed in Timeline.

Studio draws the scene once more for each puddle that does this, so use it on one or two puddles, not on ten. **Sky reflection** is something else: a light tint that costs nothing.

### An ocean

![High waves with foam on the open sea](media/sea.gif)

A puddle can become a sea, a beach or a clear lagoon.

1. Make a puddle and choose **Rectangle** on the **Puddle** page.
2. In the **OCEAN** section press **Calm**, **Rough**, **Storm**, **Beach** or **Lagoon**.
3. Make **Size X** and **Size Z** big. With **Sea waves** above 0 their sliders go up to 100 m.
4. Press the button once more. It fits the waves to the new size.
5. On the **Surfaces** page add the characters and items that stand in the water. They get foam around them, and waves splash against them.

![The OCEAN section](media/w_ocean.png)

- **Sea waves** is how high the waves are. 0 turns the ocean off.
- **Wave length** is how far apart they are, and **Direction** where they roll to.
- **Mixed directions** goes from neat rows (0) to a confused sea (1).
- **Whitecaps** is how many waves turn white, **Foam trails** how long the foam stays, and **Foam size** how big its holes are.

**Clear water**

![A lagoon with light playing on the bottom](media/lagoon.gif)

**Water clarity** is how many metres you see into the water. It takes the place of **See-through** on the **Look** page. What you see down there depends on **See the real bottom**:

- **Off:** the water lies on a flat floor. The floor shows as if it was as deep as **Depth** says.
- **On:** the water is above a real seabed or pool. Things fade the deeper they are.

**A beach**

![Waves run up a beach and leave wet sand](media/beach.gif)

**Beach** puts a shore at the front side of the puddle's folder. Turn the folder to turn the beach.

- **Shore** is how wide the shallow water is. 0 = open sea.
- **Breakers** is how much the waves rise and break there.
- **Wash** is how far the water runs up the sand, and **Wet sand** how many seconds the sand takes to dry.
- **Beach slope** tilts the sand side, for a beach that isn't flat.

**Good to know**

- The waves fit into Timeline's length, so a loop has no seam.
- You can key most of these sliders. Don't key **Wave length**, **Direction** and **Sea speed**: the waves race while they change.
- The water is made to be seen from above. There is no view from under it, and waves don't curl over.
- Water hides see-through things such as stockings? Try a higher **Draw order**.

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

### Goo in mirrors and on monitors

Goo shows in Studio's mirror items by itself, and in the picture of camera items (a camera with its monitor, a smartphone). FILL turns its flat side to each of them, so it isn't seen from its edge. Every mirror and camera that has goo in view takes a little longer to draw. To switch it off, set **GooInMirrors** or **GooInScreens** to off in the plugin settings.

It doesn't show in reflections that work another way: shiny floors made by a screen effect, and reflection probes. Goo with an item's material can look wrong in a mirror or on a monitor, because it is shaped for the main camera.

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

### Loop a growing pile

A pile gets bigger as long as you pour on it, so it can't loop by itself. **The pile keeps its size** solves that: what lands on the pile is taken away from inside it.

1. Pour until the pile is as big as you want it.
2. On the **Timeline** page open the **RECORD** section and switch on **The pile keeps its size**.
3. Keep pouring through the whole loop, and press **Record a pass**. The pile that is lying there stays.

![A pile that loops while goo is poured on it](media/pileloop.gif)

**Pile blend** is the time in which the end of the pile melts into its start. If you still see the pile change at the loop point, make it longer and record again.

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
| FILL adds nothing more | The shape is full and closed. Open **Opening**, make the shape bigger, or press **Clear this** |
| Goo comes out the wrong way | Click the **-Y** button on the **Source** page |
| Goo lands in the air, or under the floor | Set **Floor height** on the **Surfaces** page |
| A puddle on an item can't be seen | Raise **Draw order** on the **Puddle** page |
| Goo doesn't show in a reflection | It shows in mirror items and in puddles with **Mirror the scene**, not in shiny floors made by a screen effect. Check that **GooInMirrors** is on in the plugin settings |
| A shortcut does nothing | You are still typing in a box: press **Enter**. Or it has no key yet |
| Goo shows in front of glass | Set **DRAW ORDER** to 3000 on the **Look** page |
| Old goo disappears | The source reached **Max blobs** (Speed page), or goo reached its **Lifetime** (Shooting page) |
| The camera doesn't turn | The brush is on. Hold **Ctrl** and drag, or switch it off |
| Timeline doesn't list a slider | Press **O** in the slider's row |
| Goo piles up from loop to loop | Switch on **Clear at loop start**, or **The pile keeps its size** in the **RECORD** section |
| Goo doesn't come out of an item it starts in | Press **Outside only** in the item's row on the **Surfaces** page |
| Goo falls through an item from one side | **Outside only** is on for that item |
| The video looks different from the screen | Record a pass first |
| Two-point strings fly about | Switch on **No physics (keeps its shape)** |

## 15. Koikatsu and Koikatsu Sunshine

The two versions do the same, with three small differences:

- Goo that follows Squish, Jiggle or BubbleBody works in Koikatsu Sunshine only, because those plugins exist only there.
- In Koikatsu, goo drawn with an item's material can have at most 65,000 corners. The window tells you when some is left out. Lower **Mesh detail** then.
- In Koikatsu, a square puddle stops at **Detail** 253 instead of 256.
