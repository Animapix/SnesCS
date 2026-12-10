# SnesCS SDK technical reference

Public types belong to the `SuperNes` namespace. Coordinates and sizes are in pixels unless stated otherwise. VRAM addresses are expressed in 16-bit words.

## Index

| Area | Types and topics |
|---|---|
| Initialization and input | [SnesConsole](#snesconsole), [Controller](#controller), [InputActions](#inputactions), [Button](#button), [Input](#input), [SnesMouse](#snesmouse), [Multitap](#multitap) |
| Video | [Graphics](#graphics), [Video](#video), [Transfer queue](#transfer-queue), [Palette](#palette), [Ppu](#ppu), [Color math and windows](#color-math-and-windows), [Raster effects](#raster-effects), [Text](#text), [Tilemap](#tilemap), [EditableTilemap](#editabletilemap) |
| LDtk and Tiled import | [Format](#ldtk-import), [LdtkBackground](#ldtkbackground), [LdtkIntGrid](#ldtkintgrid), [LdtkLayer](#ldtklayer), [TiledLayer](#tiled-maps), [LdtkEntities](#ldtkentities), [LdtkEntity](#ldtkentity) |
| Geometry and spatial selection | [Camera2D](#camera2d), [Subpixel](#subpixel), [GameMath](#gamemath), [Collision](#collision), [CollisionGrid](#collisiongrid), [CollisionGroup](#collisiongroup), [ActiveArea](#activearea) |
| Collections and slot management | [FixedList](#fixedlist), [IndexPool](#indexpool) |
| Pseudo-random numbers | [GameRandom](#gamerandom) |
| Timing | [GameClock](#gameclock), [FrameCadence](#framecadence) |
| Audio | [Audio](#audio), [Music](#music) |
| Hardware | [Hardware ownership](#hardware-ownership), [Bus](#bus), [MemoryView](#memoryview), [Dma](#dma), [Sdd1](#sdd1), [Spc7110](#spc7110), [Msu1](#msu1), [Registers](#registers) |
| Compilation and execution | [Resources](#resources), [Packed files](#packed-files), [Attributes](#attributes), [Compilation](#compilation), [Structs](#structs), [Writing fast code](#writing-fast-code), [Memory](#memory), [Debugging in Mesen](#debugging-in-mesen) |

## SnesConsole

- `void Initialize()` — Call once at startup. Initializes video, sprite memory and automatic controller reading, then turns the display on.
- `void InitializeBlank()` prepares video, sprites and controllers while keeping the screen off.
- `void WaitForFrame()` — Waits for the next vertical blanking interval (VBlank) and the end of the controller reading, then transfers the sprite copy to OAM by DMA. Call this method once per loop iteration.
- `int ReadController(int port)` — Returns the mask of the buttons currently held. Port 0 for the first controller, 1 for the second. Any other number stops the ROM.
- `void SetSpritePosition(int slot, int x, int y)` — Places a sprite of the game sheet in a slot from 0 to 127. This legacy routine forces tile 4 and flips odd slots horizontally. For a PNG loaded with LoadSprite, use Graphics.DrawSprite.

### Budget of a PAL frame

At 50 frames per second, the loop has about 20 ms between two vertical blanks. Calling `WaitForFrame()` once per iteration keeps the game in sync with the video. If the loop arrives after the next vertical blank, the console may show the same image twice. To keep the same durations in PAL and NTSC, or to catch up a missed frame, see [GameClock](#gameclock).

Load graphics while the screen is still black at startup. To animate a sprite already loaded with `Graphics.LoadSheet`, change its frame number with `SpriteImage.Draw`. The sheet stays in VRAM. During play, keep the start of VBlank for the operations that access VRAM, such as `Tilemap.SetTile`, or prepare tile and palette copies at any time with the [transfer queue](#transfer-queue). Movement logic and terrain reads from ROM can continue while the picture is drawn.

`ActiveArea` limits updates to the objects that intersect a window. Register the fixed objects once and call `Set` when a moving rectangle changes. To estimate the remaining margin, measure the duration of the busiest iteration, including music events and scenery changes that can fall on the same frame.

## Controller

Each instance matches a port and remembers two successive readings to tell a held button from a new press.

- `Controller(int port = 0)` selects the first controller by default. Port 1 is the second controller. With a [multitap](#multitap), ports 2 to 4 are players 3 to 5.
- `void Read()` takes a new sample. Call this method once per frame, after `SnesConsole.WaitForFrame()`.
- `bool IsButtonDown(int button)` is true as long as the button is held.
- `bool IsButtonPressed(int button)` is true on the first reading where the button is held after being released. Buttons start released. Several calls between two readings give the same result.
- `bool IsButtonRepeated(int button, int delay = 15, int interval = 4)` is true on the first press, then after `delay` more readings, and then every `interval` readings as long as the button stays held. With the default values, counting the first press as frame 0, the positive answers come at frames 0, 15, 19, 23… Releasing then pressing starts a new sequence at once.
- Pass a single `Button` constant and two strictly positive durations. An empty, combined or invalid mask, or a duration below 1, returns `false`. Each button of each controller has its own press time. Queries are independent and can use different delays. A skipped query does not shift the sequence.
- `Read()` samples the port once. The three query methods use this sample. If the ROM uses repetition, each controller allocates its tracking array (56 bytes) on its first sampled press and reuses it afterwards. Each `Controller` instance has one extra 4-byte reference field. In a ROM that only uses the plain readings, the compiler keeps the sampling routine alone.

## InputActions

A table maps actions defined by the game to a `Controller` instance. Give each action an integer identifier between 0 and `count - 1`. A C# constant can name this identifier. Call `controller.Read()` once per frame before the queries, even if several tables share the controller.

| Method | Behavior |
|---|---|
| `InputActions(Controller controller, int count)` | Creates a fixed-size table. All actions start unbound. A zero or negative size creates an empty table. |
| `bool Bind(int action, int button)` | Binds a button to the action. The value 0 removes the binding. Returns `false` for an out-of-range identifier or an invalid button mask, and then keeps the previous binding. |
| `bool IsDown(int action)` | Tells whether the bound button is held. |
| `bool IsPressed(int action)` | Tells whether the bound button has just been pressed. Several queries give the same result until the next `Read()`. |
| `bool IsRepeated(int action, int delay = 15, int interval = 4)` | Applies the delays of [Controller](#controller) to the bound button. |

The three queries return `false` for an unbound or out-of-range action. A binding takes effect at once and uses the history of the physical button. Binding an action to a button already held for several frames therefore gives `IsDown == true` and `IsPressed == false`. Repetition also keeps the time of the physical press.

Several actions can share the same button. To require two buttons at the same time, query both actions with `&&`. Two controllers can use different bindings.

The table allocates **12 fixed bytes and 2 bytes per action** on the WRAM heap when it is constructed, in addition to the controller. Rebindings and queries reuse this memory. Each query reads the action's entry directly and reuses the controller sample.

In a Standard PAL ROM, in Mesen, a conditional test on a constant action cost 272 master clock cycles more than the same test on the physical button (about 0.013 ms for `IsPressed` and `IsDown`). The compiler reads the binding in WRAM at each call, even if the code uses a constant for the identifier. For `IsRepeated`, the measured overhead on the first press is 694 cycles (about 0.033 ms). These measurements concern a bound action, a held button and a branch taken in the C# code.

## SnesMouse

`new SnesMouse(int port = 0)` selects physical port 0 or 1. Call `Read()` once per frame, right after `SnesConsole.WaitForFrame()`, before any serial read or `Input.Latch()` pulse. The SDK uses the header read automatically and continues reading the 16 movement bits on the same port.

- `IsConnected` tells whether the last sample carries the mouse signature. An invalid port or a sample without the signature gives zero movement and released buttons.
- `DeltaX` and `DeltaY` are relative movements from −127 to 127. Positive values go right and down.
- `LeftDown` and `RightDown` follow the held buttons. `LeftPressed` and `RightPressed` report a new press in the last sample.

In Mesen, select **SNES Mouse** on port 1 to test SDK port 0, or on port 2 to test SDK port 1. The PC mouse provides the movement and the clicks. The properties can be read several times between two calls to `Read()` and return the same sample.

## Multitap

A multitap in port 2 brings the game to five players. `Controller` ports 1 to 4 then read players 2 to 5; port 0 stays player 1.

```csharp
var players = new Controller[5];
for (int p = 0; p < 5; p++) players[p] = new Controller(p);
SnesConsole.WaitForFrame();
int count = Multitap.Detect() ? 5 : 2;
while (true)
{
    SnesConsole.WaitForFrame();
    Multitap.Read();                    // players 4 and 5
    for (int p = 0; p < count; p++) players[p].Read();
}
```

| Call | Role |
|---|---|
| `bool Detect()` | Looks for a multitap in port 2 and remembers the answer. Call it after `WaitForFrame`, at load time and on a "press Start" screen where a player may plug the device. |
| `bool IsConnected` | Answer of the last `Detect`. |
| `void Read()` | Reads players 4 and 5 through the serial port, once per frame after `WaitForFrame` and before the `Controller.Read` calls. Does nothing without a multitap. |

Players 2 and 3 come from the automatic reading of the console: with bit 7 of WRIO ($4201) high, the two data lines of port 2 carry sockets A and B (JOY2 and JOY4). `Read` lowers that bit, reads sockets C and D on the two data lines of $4017, then raises it again for the next automatic reading. `Detect` holds the latch and reads data line 2: it stays high on a multitap and low on a controller. Without a multitap, ports 2 to 4 read no button, and port 1 is a controller plugged directly into port 2.

The compiler keeps the usual two-port reading in games that never call `Multitap.Detect`: their code and their time do not change. In a game that uses the multitap, measured in Mesen PAL: `Detect` 0.69 ms, `Read` 0.27 ms per frame (the serial reading is a 65816 routine of 40 bytes), `Controller.Read` 0.12 ms for player 1 and 0.14 ms for player 4.

The [test](../Tests/Gameplay/Multitap.cs.txt) runs Mesen with its multitap in port 2, then with a plain controller. Mesen's Lua scripts cannot press the buttons of its multitap sockets, so the test script answers the reads of port 2 itself, following the documented wiring, and checks that each player lands on the right `Controller`. `Detect` is checked on Mesen's own devices. A test on a real multitap remains to be done (see [hardware coverage](HARDWARE-COVERAGE.md)).

## Button

The following constants can be combined with `|`. To test a held button, use `(pad & Button.A) != 0`. To detect the first press, also test `(previousPad & Button.A) == 0`, then keep `previousPad = pad` for the next frame.

| Button | Hexadecimal mask |
|---|---|
| `Button.R` | `0x0010` |
| `Button.L` | `0x0020` |
| `Button.X` | `0x0040` |
| `Button.A` | `0x0080` |
| `Button.Start` | `0x1000` |
| `Button.Select` | `0x2000` |
| `Button.Y` | `0x4000` |
| `Button.Right` | `0x0100` |
| `Button.Left` | `0x0200` |
| `Button.Down` | `0x0400` |
| `Button.Up` | `0x0800` |
| `Button.B` | `0x8000` |

## Input

- `int ReadAutoJoypad(int index)` — Reads one of the four 16-bit results of the automatic reading (index 0 to 3). Call this method after WaitForFrame. The number of usable players depends on the connected devices.
- `void Latch()` — Sends a pulse on the command register to latch the state of the devices before serial reads.
- `int ReadLines(int port)` — Reads the two data bits of port 0 or 1. Each read advances the device. Keep both bits if your protocol uses them.
- `int ReadSerial(int port, int bitCount)` — Performs bitCount reads on the first line of the port, shifting the result to the left. For a manual read, start with Latch. The result fits in a 32-bit int.
- `int DecodeMouseMotion(int dataByte)` — Decodes a mouse movement byte in sign-and-magnitude format. Bit 7 gives the direction and the seven other bits the distance. Returns a movement from −127 to 127.

## Graphics

- `bool CullSprite(int slot, int x, int y, int width, int height)` — Tests the rectangle in screen coordinates, for a 256 × 224 pixel window. If the rectangle is entirely off screen or has a zero or negative size, hides the slot and returns `true`. Otherwise returns `false` and leaves the drawing to the caller. Pass the coordinates after subtracting the camera, and the size in pixels of the displayed sprite. A partly visible sprite can still be drawn, including with a negative coordinate. To show it again, draw the same slot when the method returns `false`.
- `void HideSprite(int slot)` — Hides slot 0 to 127 in the OAM copy in RAM, sent at the next `WaitForFrame()`. A later drawing can reuse this slot. Repeated calls on a slot already hidden avoid redundant writes. Slot numbers out of range are ignored.

### Backgrounds and parallax

- `bool LoadBackground(string fileName, int vramWordAddress, int colorIndex)` — Transfers the 4 bpp tiles of the PNG to the VRAM address given in words, and its 16 colors starting at colorIndex in CGRAM. Returns true after the transfer, false for an incompatible or empty descriptor. Then set the map and the tile base of the background.
- `BackgroundLayer Graphics.LoadBackdrop(string fileName, int layer, int top = 0)` loads, during forced blanking, a PNG strip repeated horizontally. Use mode 1 with 8 × 8 tiles on the chosen layer. Load the BG1 terrain before the backdrops and enable the layers you need with `Ppu.SetMainScreenLayers`. A new load on the same layer replaces its content.
- `layer` accepts `Layer.BG2` (15 opaque colors and transparency, 4 bits per pixel) or `Layer.BG3` (3 opaque colors and transparency, 2 bits per pixel). Accepted widths in pixels: 8, 16, 32, 64, 128 or 256. The height is a multiple of 8, 256 at most. The top edge `top` is set to the pixel between 0 and `256 - height`. The rest of the layer is transparent.
- The compiler prepares the tiles and the map for a DMA transfer at load time. Each layer can hold 255 distinct 8 × 8 patterns in addition to the transparent pattern. The method returns `null` for an incompatible layer or image, an invalid position or a conflict with the terrain or the SDK font.
- For manual transfers, VRAM addresses are in words. BG2 reserves its patterns from `$6000`, its map at `$7C00` and CGRAM colors 33 to 47. BG3 uses `$7000`, `$7800` and colors 9 to 11. The SDK's BG1 layer uses the pattern base `$2000`. Load the backdrops again after a new terrain.
- `void BackgroundLayer.SetScrollX(int pixels)` updates the horizontal scroll during vertical blanking. A positive value moves the backdrop to the left. The call writes the layer's scroll register and keeps its vertical position.

To set up parallax, keep the reference returned by `LoadBackdrop`. After `SnesConsole.WaitForFrame()`, pass to `SetScrollX` the absolute position of the layer in pixels. If `cameraX` is the horizontal position of the camera in the level, `layer.SetScrollX(cameraX / 2)` moves the backdrop one pixel for every two camera pixels. With `cameraX / 4`, the backdrop moves one pixel for every four. Updating the scroll does not transfer the tiles or their palette again.

### Loading and drawing sprites

For a 4 bpp PNG loaded directly, the palette diagnostic gives the file, the source pixel and the 8 × 8 tile that introduces the sixteenth opaque color after conversion to SNES colors. The limit of 15 opaque colors applies to the whole image. For an LDtk composition on BG1, the check applies to the visible pixels of each 8 × 8 cell after layering. The diagnostic gives the level, the cell, its position in pixels and the layers visible in this cell with their tileset. Coordinates start at zero.

- `SpriteImage? Graphics.LoadImage(string fileName)` loads a square PNG during forced blanking. The image uses a single hardware sprite.
- `SpriteImage? Graphics.LoadSheet(string fileName, int frameSize)` loads a sheet of square frames of 8, 16, 32 or 64 pixels. Both dimensions of the PNG must be multiples of the frame size. Select the pair of sizes with `Ppu.SetSpriteSizes` before loading and keep it while drawing.
- Both methods look for free rows among the 32 rows of 16 OBJ tiles. Each successful load also reserves one of the eight OBJ palettes. They return `null` if the size is incompatible or if the available resources are not enough. Load each image once, then share its reference.
- `int Graphics.ReserveSpriteTiles(int count, int alignment = 1, int firstTile = -1)` reserves a range of 8 × 8 pixel OBJ tiles. The return value is the number of the first tile, from 0 to 511. With the SDK's VRAM layout, multiply this number by 16 to get the word address to pass to `Video.LoadVram`.
- `count` accepts 1 to 512 tiles. `alignment` is a power of two between 1 and 512, in tiles. By default, the SDK picks the first free range that respects this alignment. Pass `firstTile` to force a location. A conflict, an invalid value or a lack of room returns `-1` and keeps the existing reservations.
- Make the reservations at load time, then reuse the number you got for each drawing. The reservation lasts until the next video scene load, the release of the active scene or the ROM restart. It only covers OBJ pattern memory. Pixel transfers, palette choice and OAM slots stay independent. Direct VRAM writes use the addresses given by the program.
- `SpriteImage.FrameCount` gives the number of frames, in the reading order of the PNG.
- `image.Draw(slot, x, y)` places the first frame. `image.Draw(slot, x, y, frame, flipX, flipY)` selects the frame and allows a horizontal or vertical flip. Both booleans are optional. Coordinates are in screen pixels, the OBJ priority is 3 and an out-of-range frame index is ignored. Drawing updates the buffered sprite table without transferring the PNG again.

- `bool LoadSprite(string fileName)` — Loads the PNG at VRAM address 0 and its palette at CGRAM index 128. Returns true on success, false if the resource does not provide an OBJ sheet (for example beyond 128 × 128). The first load reserves this range and OBJ palette 0. If the range or the palette is already taken, the method returns `false` before any transfer. Later calls reuse these destinations and can extend the range if the adjacent tiles are free.
- `bool LoadSprite(string fileName, int frameSize)` loads a sheet during blanking. Pass its path and the side of one frame in pixels. The PNG can be horizontal or spread over several rows. Its dimensions must be multiples of the frame size. A page holds up to 16 frames of 32 × 32 or 4 frames of 64 × 64, with a shared palette. The method returns `false` if the requested size or layout is incompatible.
- `int FrameCount` gives the number of frames of the last sheet loaded successfully, or zero for an ordinary sprite.
- `void DrawSpriteFrame(int slot, int x, int y, int frame, bool flipX = false, bool flipY = false)` shows a frame, numbered from left to right then top to bottom starting at zero. An out-of-range index is ignored. The SDK picks the sprite size from the frame size.
- `void DrawSprite(int slot, int x, int y, bool flipX = false, bool flipY = false)` — Places tile 0 of the sheet in slot number (0 to 127), at coordinates x and y in pixels. Uses OBJ palette 0, priority 3, the configured small size and the requested flips. For both methods, `flipX` swaps left and right, and `flipY` swaps top and bottom.

### Video memory plan and scene loads

A `VideoScene` describes the VRAM and CGRAM ranges and the transfers to replay. Only one plan occupies video memory at a time, so two plans can reserve the same address. Build and configure the plans once, then keep them for the next loads.

| Declaration | Unit and return value |
| --- | --- |
| `new VideoScene(capacity = 16)` | Capacity of 1 to 256 ranges. Each reservation takes one entry. An invalid capacity creates an empty plan. |
| `ReserveTiles(words, firstWord = -1)` | Number of 16-bit VRAM words. Returns a BG pattern base aligned on 4096 words. |
| `ReserveMap(pages, firstWord = -1)` | Number of 32 × 32 entry pages. Returns a VRAM base aligned on 1024 words. |
| `ReserveSpriteTiles(count, alignment = 1, firstTile = -1)` | Count and alignment in 8 × 8 pixel OBJ tiles. Returns an index from 0 to 511. Multiply by 16 to get a word address. |
| `ReservePalette(count, alignment = 1, firstColor = -1)` | Count and alignment in colors. Returns a CGRAM index from 0 to 255. Choose the area and the alignment that suit the PPU mode. |
| `ReserveSpritePalette(palette = -1)` | One 16-color palette in the upper half of CGRAM. Returns an OBJ number from 0 to 7, directly usable by `Ppu.SetSprite`. |

A base of `-1` asks for automatic placement. The SDK looks for the first free aligned range and prefers VRAM words from `$2000` for BGs, so that both OBJ pages stay available. An explicit base must respect the alignment. Configurable alignments are powers of two. An invalid request, a conflict or a request beyond the capacity returns `-1` and keeps the existing plan.

**Transfers and PPU addressing**

- `SetImage(fileName, firstWord, firstColor)` binds the 4 bpp BG patterns of the PNG and its 16 colors to two reservations. `SetSpriteImage(fileName, firstTile, palette)` binds the patterns in the OBJ format prepared by the compiler and the OBJ palette. Reserve enough tiles for the OBJ rows of 16 patterns, including the padding. Choose a base that suits the sprite size and the layout of the patterns in its page.
- `SetVramData(firstWord, source, byteCount)` and `SetPaletteData(firstColor, source, byteCount)` record a DMA transfer from a 24-bit bus address. The destination must be the start of the range. The length in bytes must be positive, even, fit in the reservation and in a single source bank. A new valid call replaces the previous transfer for this range. A range without a transfer keeps its physical content.
- `SetBackground(layer, tiles, map, size = 0)` records the pattern and map bases of the BGs in tiled modes 0 to 6. `layer` goes from 0 (BG1) to 3 (BG4). Both bases are in words. Size code 0, 1, 2 or 3 needs 1, 2, 2 or 4 contiguous pages respectively, as with `Ppu.SetTilemap`. Choose the PPU mode and the visible layers at load time.
- These methods return `false` on error. The active plan is frozen. Low-level writes with `Video`, `Ppu` or `Bus` stay under the caller's control.

**SDK loaders**

- `UseSdkBackgroundLayout()` reserves VRAM words `$2000–$7FFF` and colors 0 to 127 for the terrain, LDtk, font and parallax loaders. After `Load()`, call the load and draw operations again in their usual order, BG1 first. Keep the LDtk objects between visits.
- `UseSdkSpriteLayout()` reserves both OBJ pages and colors 128 to 255 for `Graphics.LoadImage`, `LoadSheet`, `LoadSprite` and `Graphics.ReserveSpriteTiles`. Load the resources again in the same order with the same layout at each visit. The plan then reuses the `SpriteImage` objects and their frame arrays. Changing the sizes or the placement may need a new object on the WRAM heap.
- Each option takes two entries and returns `false` if one of the two areas is unavailable. You can use the SDK placement for BGs and explicit ranges for OBJs, or the other way round. Outside any scene, the ordinary loaders use the legacy layout.

**Life cycle**

1. `Load()` forces black, hides the layers and the old sprites, frees the previous active reservations and replays the transfers with DMA channel 1. It sets the bases of the declared BGs and resets their scroll to zero. A new call on the same plan reloads it. Plans already prepared stay available in WRAM.
2. Finish the loads, choose the mode and the layers, then prepare the sprites. Call `SnesConsole.WaitForFrame()` to transfer the OAM before making the picture visible with `Video.SetBrightness`. During play, only use the references that match the resident resources of the active scene.
3. `Release()` frees the active scene with the screen black and keeps its plan. On an inactive scene, this call does nothing. `Clear()` also frees the scene if needed and erases its declarations so its capacity can be reused. These operations release the ownership of the video ranges. The C# objects keep their memory on the SDK heap.

### Sprite load monitor

In Mesen 2, open the ROM then load [SpriteLoad.lua](../Tools/Mesen/SpriteLoad.lua) in the script window of the debugger. The monitor works on an already built ROM. The whole measurement happens in the emulator. The SDK reserves neither CPU time nor WRAM on the console for this diagnostic.

| Indicator | Meaning |
| --- | --- |
| `OAM` | Estimated number of prepared slots out of 128, derived from the displayed hardware OAM. The SDK's parking positions are excluded if they stay off screen. `in range` counts the slots that take part in at least one line. |
| `OBJ …/32 @Y` | Maximum number of candidate objects on one line and first Y coordinate where this maximum is reached. A transparent object counts too. |
| `8px …/34 @Y` | Maximum demand in eight-pixel slivers, before the selection of the 32 objects. A 32-pixel wide sprite entirely on screen needs four slivers per covered line. |
| `Range` and `Time` | Overflow flags observed in the emulated PPU. A value of 1 reports an overflow of the number of objects or of the number of slivers respectively. If the PPU already drops objects, the theoretical demand can exceed 34 while `Time` stays at 0. |
| `No SDK update` | Total number of frames shown without the usual OAM transfer of `WaitForFrame`, after the first observed transfer. A still picture refreshed normally counts as an update. A CPU budget overrun and a deliberate pause can both produce a frame without a transfer. |

The estimates use the OAM coordinates, the sizes actually configured and the display height of 224 or 239 lines. They take into account vertical wrapping, horizontal edges and the hardware case of X = −256. The analysis assumes a stable OAM and size during the visible part of the frame. It is suspended in OBJ interlace. The timing counter follows specifically the SDK's 544-byte transfer on DMA channel 0 and suspends tracking during loading screens in forced black. Restarting the script resets the counter.

### OAM sprite range

`new AnimationClip(firstFrame, frameCount, unitsPerFrame)` defines a loop over consecutive frames of a sheet. Each instance keeps its own progress. Create the clip at load time and use its `Frame` property as the frame index for drawing.

- `Advance()` consumes one unit. One call per frame gives a duration in frames per pose.
- `Advance(units)` consumes several units and returns the frame reached. For an animation tied to movement, pass the distance actually covered in pixels. A zero or negative value keeps the frame and the progress.
- `Reset()` goes back to the first frame with its full duration. After the last frame, playback starts again from the first.

`AnimationClip.Once(firstFrame, frameCount, unitsPerFrame)` creates a one-shot playback. The last frame stays on screen for its full duration before `IsFinished` becomes `true`. Later calls keep the last frame. `Reset()` rearms the playback. A looping clip always keeps `IsFinished` at `false`.

The last optional parameter of `Once` accepts an instance of a class derived from `AnimationFinishedHandler`. Its `OnFinished()` method is called once per playback, synchronously in `Advance`, after `IsFinished` is updated. Create the receiver at load time and keep its work short. A single receiver is attached to the clip. The SNES compilation profile uses a virtual call here and does not support C# delegates.

The clip loads no image and reserves no OAM slot. The chosen indices must match frames present in the sheet.

### Metasprites

`new Metasprite(width, height, large, layout)` copies the layout of 1 to 128 pieces and computes its bounds at load time. All pieces use the same hardware size. Give the dimensions in pixels of the size selected by `large` in the active OBJ pair.

`new SpritePart(x, y, tile, flipX, flipY)` describes one piece. The offsets `x` and `y`, from −32768 to 32767 pixels, place its top-left corner relative to the anchor. `tile` is the first OBJ tile already loaded in VRAM (0 to 511). Both local flips are `false` by default. The order of the array sets the order of the pieces in the OAM.

`metasprite.TryDraw(range, x, y, palette, priority, flipX, flipY)` places the anchor at the screen coordinates. The OBJ palette (0 to 7) and the priority (0 to 3) apply to all pieces. The optional flips act around the anchor and reverse the local orientation on the chosen axis.

- Surround the drawings of one range with `range.BeginFrame()` and `range.EndFrame()`. As soon as one piece is visible, a successful drawing reserves as many consecutive OAM slots as there are pieces and returns `true`. Pieces entirely off screen are hidden.
- If all pieces are off screen, if the whole block does not fit, or if the drawing parameters or the layout are invalid, `TryDraw` returns `false` without using any slot. Still call `EndFrame()` to hide the slots used in the previous frame.
- The compiler uses the precomputed bounds of compact layouts to skip a drawing entirely off screen before walking through its pieces. Drawing updates the OAM copy in WRAM, with no allocation per frame. The hardware limits per scanline still apply.

### Sprite ranges

`new SpriteRange(first, capacity)` allocates an object at load time. The slots go from `first` to `first + capacity - 1` inclusive, within the 128 OAM entries. A zero, negative or out-of-range capacity gives an empty range. The game chooses disjoint ranges and keeps them between rounds. A range that overlaps another one still draws, but the overlap is reported. `Release()` hides its slots and gives them back. [Hardware ownership](#hardware-ownership)

Every frame, call `BeginFrame()`, then `TryDraw(image, x, y, frame, flipX, flipY)` in the desired priority order, then `EndFrame()`. The last three parameters are optional. Coordinates are in screen pixels for a 256 × 224 view. Keep the OBJ size pair used at load time. An accepted drawing takes one slot and returns `true`. A sprite entirely off screen, an invalid frame or a full range returns `false` and leaves the next slot available. A partly visible sprite uses the hardware behavior of `SpriteImage.Draw`.

`EndFrame()` hides the old slots that are no longer needed. An empty frame is enough to clear the range, including at a scene change. These operations work on the OAM copy in WRAM, with no allocation per frame and no implicit DMA. `SnesConsole.WaitForFrame()` publishes it through DMA channel 0. The game keeps `Ppu.SetSprite` and `SpriteImage.Draw` for the slots outside the range. The hardware limit of sprites per line still applies. The compiler specializes `TryDraw` for the 65816 and passes the arguments already on the stack to the sprite drawing routine.

### Dynamic sprites

`Graphics.LoadSheet` keeps every frame of a sheet in VRAM. A character with many poses fills the 512 OBJ tiles quickly. `Graphics.LoadDynamicSprite(fileName, frameSize)` keeps a single frame in VRAM: it reserves one square block of tiles, loads frame 0 and the palette, and returns a `DynamicSprite`, or `null` for incompatible dimensions, when the eight sprite palettes are used or when OBJ memory is full. Call it during forced blank. The frames follow the same rules as `LoadSheet`: square, 8, 16, 32 or 64 pixels to match the active sprite size pair, numbered left to right then top to bottom.

`sprite.Draw(slot, x, y, frame, flipX, flipY)` draws like `SpriteImage.Draw`. When the frame differs from the one in the block, it queues the new frame through the [transfer queue](#transfer-queue), and the tiles change at the next `WaitForFrame()`, together with the sprite position. Drawing the same frame again queues nothing. If the queue is full, the previous frame stays on screen and the next call tries again. An invalid frame is ignored. `FrameCount` gives the number of frames and `Tile` the first OBJ tile of the block.

`sprite.Copy()` creates a second character with the same sheet and palette and its own block, for example two enemies that do not play the same pose. Call it during forced blank. Each copy takes one queue entry per frame change.

| Frame size | Tiles in VRAM | Bytes sent per frame change |
|---|---:|---:|
| 16 × 16 | 4 | 128 |
| 32 × 32 | 16 | 512 |
| 64 × 64 | 64 | 2,048 |

In Mushroom Quest, the player loaded with `LoadDynamicSprite` instead of `LoadSheet` takes 16 OBJ tiles instead of 192: its twelve 32 × 32 poses no longer use 5,632 bytes of VRAM. Measured with `Bench\Bench.ps1` in Mesen PAL, the average time per frame goes from 4.82 to 4.85 ms and the worst frame from 8.72 to 8.28 ms. The code grows by 3.2 KB, mostly loading code, and low WRAM by the 136 bytes of the queue. The compiler specializes `Draw` at the call site: one native routine checks the frame, queues the block and writes the OAM entry. A frame change costs a 512-byte DMA in vertical blank for a 32 × 32 sprite, about 0.2 ms during which the CPU waits. [Test](../Tests/Graphics/DynamicSprite.cs.txt)

## Video

- `void SetBrightness(int level)` — Turns the display on at the given level, from 0 (black) to 15 (maximum). Ends forced blanking.
- `void ForceBlank()` — Forces blanking. Use it before large video transfers, then call SetBrightness to bring the picture back.
- `void SetBg1Scroll(int x, int y)` — Sets the horizontal and vertical offset of the first background layer, in pixels.
- `void LoadVram(int address, int vramWordAddress, int byteCount)` — Copies the requested number of bytes from a bus address to vramWordAddress, through DMA channel 1. A VRAM address counts two-byte words. Use a positive even length to transfer whole words. The source must fit in its bank.
- `void LoadPalette(int address, int index, int byteCount)` — Copies the requested number of bytes from a bus address to CGRAM, starting at the given color index (0 to 255). Count two bytes per color. Uses DMA channel 1.
- `void LoadPackedVram(string fileName, int vramWordAddress, int firstBlock = 0, int blockCount = 256)` — Copies a file to VRAM from a compressed copy in the ROM. Call it during forced blank. Write the file name directly in the call: the compiler reports an error for a name kept in a variable.

### Transfer queue

VRAM and palette memory only accept writes while the picture is not drawn. `LoadVram` and `LoadPalette` copy at once, so they suit loads during forced blank. During play, the queue lets the game prepare copies at any point of its update; `SnesConsole.WaitForFrame()` sends them by DMA at the start of the next vertical blank, right after the sprite table. Use it for animated tiles (water, lava), a sprite frame streamed to reserved tiles (see [dynamic sprites](#dynamic-sprites)), a HUD row prepared in WRAM or a palette change.

- `bool QueueVram(int address, int vramWordAddress, int byteCount)` queues a copy from a 24-bit bus address, in ROM or WRAM, to a VRAM word address from 0 to 0x7FFF.
- `bool QueuePalette(int address, int index, int byteCount)` queues colors, two bytes each, from entry 0 to 255, without going past entry 255.
- `bool QueueTiles(string fileName, int vramWordAddress, int firstTile, int tileCount)` queues 4bpp tiles of a PNG converted as for `Graphics.LoadBackground`, 32 bytes per tile. Tiles are numbered left to right, then top to bottom: on a strip of 16 × 16 frames, frame `f` starts at tile `2 × f` of the first row. For example `Video.QueueTiles("Graphics/water.png", 0x2400, frame * 4, 4)` sends the four tiles of frame `frame` from a PNG one tile high.
- `int PendingTransfers()` gives the copies not yet sent. `void ClearTransfers()` drops them, for example before loading another scene during forced blank.
- `void SetTransferBudget(int bytesPerFrame)` sets the bytes sent per vertical blank. Zero or less restores the default, 2,048 bytes in NTSC and 4,096 in PAL. The maximum is 16,384.

The queue holds 16 copies. A call returns `false` and queues nothing when the queue is full, the length is zero or above the budget, the source crosses a bank boundary, or the destination is out of range. Copies are sent in the order they were queued, so a later copy to the same words wins. At each vertical blank, the queue sends copies while they fit in the budget; the first one that does not fit waits for the next frame, with all the copies after it. A copy larger than the budget, possible only if the budget was lowered after it was queued, is sent alone at the start of a frame. The data of a queued copy must stay unchanged until `PendingTransfers()` shows that it has been sent.

The queue uses DMA channel 1, like the other `Video` loads, and $10 to $13 of the SDK direct page during the transfers. It takes 136 bytes of low WRAM, only in games that use it. The game's own work during vertical blank, such as `Tilemap.SetTile` or the scrolling of a streamed LDtk layer, runs after the queue: the default budgets leave it time. In Mesen NTSC, a full budget of 2,048 bytes ends at line 243, with the sprite table, out of a vertical blank that lasts until line 261. In PAL, 4,096 bytes end at line 255 out of 311.

Measurements in Mesen NTSC, call only: `QueueVram` 2,884 master cycles (0.13 ms), `QueuePalette` 3,006 (0.14 ms), `QueueTiles` 10,700 (0.50 ms, PNG lookup included), `PendingTransfers` 320 (0.015 ms). For comparison, an immediate `LoadVram` of 128 bytes takes 11,348 master cycles. In a game that does not use the queue, `WaitForFrame` costs the same, and the code grows by 4 bytes. [Test](../Tests/Graphics/TransferQueue.cs.txt)

### Compressed VRAM data

`LoadPackedVram` saves ROM space for large tilesets and other VRAM data that repeat the same words, such as empty tiles or plain areas. The file is a PNG, converted to 4bpp tiles as `Graphics.LoadBackground` does, or a `.bin` file of little-endian VRAM words, with an even size from 2 to 65,536 bytes.

The compiler cuts the file into 256-byte blocks and compresses each one on its own. A block that saves less than a fifth of its size stays as it is. Words repeated fewer than eight times are stored as they are. Both rules give up some ROM space for faster loads. The build prints the size of the file and the size it takes in the ROM, directory included. Because each block is independent, `firstBlock` and `blockCount` load only part of the file. For example, `Video.LoadPackedVram("Graphics/tiles.png", 0x1000, 4, 2)` copies bytes 1,024 to 1,535 of the tiles to word $1000. A count past the end stops at the last block.

The compiler also chooses how the console writes each packet. On the console, blocks kept as they are and runs of six different words or more go to VRAM by DMA. Runs of at least 24 copies of a word whose two bytes are equal, such as empty tiles, use a DMA with a fixed source. The CPU writes the other packets: the packet header selects an entry in a jump table, which lands in an unrolled loop, so the routine does not compare counts. Loading stays slower than `Graphics.LoadBackground`, which sends the whole file by DMA: keep the loads for scene changes, during forced blank. The routine uses DMA channel 1 and direct page $10 to $1D as scratch space. It adds about 1.3 KB of code to the ROM, only in games that call `LoadPackedVram`.

Measurements in Mesen, NTSC, on the Mushroom Quest tile sheets loaded in a test ROM:

| PNG | ROM, uncompressed → compressed | `LoadBackground` | `LoadPackedVram` |
|---|---|---|---|
| terrain_tileSheet | 10,752 → 7,619 bytes (−29%) | 5.9 ms | 8.3 ms |
| forest_far | 12,288 → 4,454 bytes (−64%) | 6.5 ms | 16.8 ms |
| clouds_far | 6,144 → 1,099 bytes (−82%) | 4.2 ms | 8.1 ms |
| letters | 3,072 → 454 bytes (−85%) | 3.0 ms | 3.8 ms |
| mushroom_spriteSheet | 6,144 → 6,014 bytes (−2%) | 4.2 ms | 4.3 ms |
| portal_spriteSheet | 26,624 → 24,329 bytes (−9%) | 12.0 ms | 16.1 ms |
| acorn_spriteSheet | 4,096 → 3,441 bytes (−16%) | 3.4 ms | 4.0 ms |
| Total | 69,120 → 47,410 bytes (−31%) | 39.3 ms | 61.5 ms |

The `LoadBackground` times include its palette upload. One frame lasts 16.7 ms at 60 Hz. The more a sheet compresses, the more its load costs compared with DMA. A sheet that barely compresses loads almost as fast, but saves little ROM. Use `LoadPackedVram` when ROM space matters more than about one frame of black screen per sheet. Put a packed `.bin` file outside `Resources`: every `.bin` file of that folder is also stored uncompressed in the ROM. [Test](../Tests/Graphics/PackedVram.cs.txt)

### ScreenFade

`ScreenFade.Start(int from, int to)` prepares a fade in either direction. Levels are clamped from 0 to 15. Use `Start(0, 15)` for a fade-in and `Start(15, 0)` for a fade to black. `Start` keeps the settings in RAM without writing to the PPU.

After each `WaitForFrame()`, call `bool Advance()` during VBlank. The first call shows the starting level. Each following call moves one level. The one that shows the target returns `true`. A full fade therefore shows 16 levels over 16 frames. The game can keep updating the music and the animations between calls.

Each instance uses 8 bytes on the WRAM heap. The compiler emits a direct write of the brightness to INIDISP and compares the levels in 16 bits. In Mushroom Quest, the exit fade cost 1.43 ms per frame on average in Mesen PAL, portal and music updates included, compared with 1.46 ms for the manual loop on the same sequence. To load resources after the fade to black, then call `Video.ForceBlank()`.

## Palette

- `void SetColor(int index, int red, int green, int blue)` — Changes a CGRAM color at index 0 to 255. Each red, green and blue component goes from 0 to 31. Write during VBlank or with the screen off.
- `void SetColorRgb8(int index, int red, int green, int blue)` accepts the colors of an RGB picker, with components from 0 to 255. The SDK rounds each component to the nearest SNES level.

- `bool SetColorHex(int index, string color)` applies a color in the `#RRGGBB` format to the given CGRAM index. Uppercase and lowercase letters are accepted. The method returns `true` if the color was applied and `false` if the format is invalid.

## Ppu


`void SetSpriteSizes(int sizes)` sets the two sizes available for all sprites. Call during VBlank or forced blanking. The method writes OBSEL with the SDK's VRAM layout (OBJ base at word `$0000`, second page at word `$1000`). A custom setting of the OBJ addresses is replaced.

| `SpriteSizePair` value | `SetSprite(..., large: false)` | `SetSprite(..., large: true)` |
|---|---|---|
| `Size8x8And16x16` | 8 × 8 | 16 × 16 |
| `Size8x8And32x32` | 8 × 8 | 32 × 32 |
| `Size8x8And64x64` | 8 × 8 | 64 × 64 |
| `Size16x16And32x32` | 16 × 16 | 32 × 32 |
| `Size16x16And64x64` | 16 × 16 | 64 × 64 |
| `Size32x32And64x64` | 32 × 32 | 64 × 64 |
| `Size16x32And32x64` | 16 × 32 | 32 × 64 |
| `Size16x32And32x32` | 16 × 32 | 32 × 32 |

- `void SetMode(int mode, int largeTileMask)` — Selects background mode 0 to 7. largeTileMask is a mask of layers BG1 to BG4 (bits 0 to 3) that selects their large tiles in the modes concerned.
- `void SetMainScreenLayers(int layers)` selects the layers visible on the main screen. Combine the constants `Layer.BG1` to `Layer.BG4` and `Layer.Sprites` with `|`. Each call replaces the previous selection. Use `Layer.None` to hide all these layers. The sub screen keeps its setting.
- `void SetScreens(int mainScreen, int subScreen)` — Assigns the layers to the main and sub screens. In each mask, bits 0 to 3 enable BG1 to BG4, bit 4 enables the sprites. The mask 0x11 enables BG1 and the sprites.
- `void SetTilemap(int layer, int wordAddress, int size)` — Sets the map of layer 0 to 3 (BG1 to BG4). wordAddress is a VRAM base aligned on 0x400 words. size is 0 for 32 × 32 tiles, 1 for 64 × 32, 2 for 32 × 64 and 3 for 64 × 64.
- `void SetScroll(int layer, int x, int y)` — Sets the scroll in pixels of layer 0 to 3. The routine performs the double writes of the horizontal and vertical registers.
- `void SetMode7Matrix(int a, int b, int c, int d, int centerX, int centerY)` — Writes the four coefficients of the Mode 7 transformation and the two coordinates of the center. The coefficients are fixed point with 8 fractional bits. For the identity matrix, use 256, 0, 0, 256.
- `void SetMode7Camera(int centerX, int centerY, int angle, int zoom)` — Centers the map point on the 256 × 224 view and sets the rotation and the magnification. One clockwise turn is 256 steps. A zoom of 256 gives the real size, 512 twice the size. The range is clamped to 64–1,024. Call during blanking in mode 7 without flipping. The method writes the BG1 scroll, the pivot and the matrix. On the checkerboard path (256 updates), Mesen measures 5,239 master clock cycles on average and 7,016 at most: 0.246 ms and 0.330 ms in PAL, 0.244 ms and 0.327 ms in NTSC. The measurement covers the calculation and the PPU writes. A ROM that uses this function includes a 512-byte trigonometric table.
- `void BuildMode7Perspective(int address, int horizon, int depth)` prepares in WRAM a direct HDMA table for a 224-line view. Reserve 454 contiguous bytes in a single bank. Both parameters are clamped to 1–127. The first sets the number of lines above the ground. The second sets the scale of the checkerboard. Each ground line uses the integer coefficient `(depth × 256) / (16 + distance to the horizon)`. The routine uses the CPU's hardware divider. Build the table at load time, before enabling the channels that read it.
- Set B and C to zero and configure two HDMA channels in mode 2 on the same table, to ports `0x1B` (A) and `0x1E` (D). The test ROM uses a third channel to hide BG1 above the horizon. The hardware rereads the tables automatically every frame. With a constant horizon and depth, moving the camera can reuse the coefficients.
- Mesen measurements on the test ROM, horizon 64 and depth 64. Initial generation of the 326 bytes of coefficients and commands in 62,866 master clock cycles with the 65816 routine, that is 2.95 ms PAL and 2.93 ms NTSC (compared with 32.07 ms and 31.78 ms with the compiled C# loop). Equivalent CPU cost of the three active channels, estimated by comparing the work done over 60 frames with and without HDMA, about 0.63 ms per frame in both regions.
- `void SetMosaic(int size, int layerMask)` — Applies a mosaic effect of size 1 to 16 on the layers chosen by the mask (bit 0 for BG1). Size 1 keeps pixel-by-pixel detail.
- `void SetWindows(int left1, int right1, int left2, int right2)` — Sets the left and right edges of the two windows, in pixels from 0 to 255. Also configures the selection registers and the window masks to get a visible effect.
- `void SetSprite(int slot, int x, int y, int tile, int palette, int priority, bool flipX, bool flipY, bool large)` — Writes the attributes of slot 0 to 127 in the OAM copy. x uses 9 bits and y 8 bits. tile selects index 0 to 511, palette the OBJ palette 0 to 7 and priority a level from 0 to 3. `flipX` and `flipY` flip the drawing. `large` selects the size in the pair set by OBSEL. After `InitializeBlank()`, `false` selects 32 × 32 pixels and `true` selects 64 × 64 pixels. A slot out of range is ignored.

## Color math and windows

Color math mixes two colors per pixel. The main screen is the normal picture. The subscreen is a second picture, drawn with its own layers, that the console keeps behind it. `ColorMath` adds the subscreen, or a fixed color, to the layers you choose. `Windows` limits a layer or the color math to a vertical band of the screen. Call these methods during forced blank or right after `SnesConsole.WaitForFrame()`: the picture then changes as a whole.

| Effect | Call |
|---|---|
| Water or glass at 50 % | `ColorMath.Blend(Layer.BG1, Layer.BG2, BlendMode.Average)` with the water on BG1 and the scene on BG2 |
| Light beam, glow | `ColorMath.Blend(Layer.BG3, Layer.BG1 \| Layer.BG2, BlendMode.Add)` |
| Shadow under a sprite | `ColorMath.Blend(Layer.Sprites, Layer.BG1, BlendMode.Subtract)` with the shadow in sprite palettes 4 to 7 |
| Red flash when hit | `ColorMath.Tint(Layer.BG1 \| Layer.Sprites \| Layer.Backdrop, BlendMode.Add, 31, 0, 0)` then `ColorMath.SetColor` each frame down to 0 |
| Night | `ColorMath.Tint(Layer.BG1 \| Layer.BG2 \| Layer.Backdrop, BlendMode.Subtract, 12, 12, 4)` |
| Side bars | `Windows.Set(1, 16, 239)` then `Windows.Darken(1, outside: true)`: black left of x = 16 and right of x = 239 |

### ColorMath

- `void Blend(int layers, int subScreenLayers, int mode)` blends the main screen layers chosen by `layers` with the subscreen. `subScreenLayers` replaces the subscreen layers set by `Ppu.SetScreens`. Where no subscreen layer covers a pixel, the fixed color stands in; the call sets it to black.
- `void Tint(int layers, int mode, int red, int green, int blue)` adds or subtracts a fixed color, components from 0 to 31, on the chosen layers. The subscreen is ignored.
- `void SetColor(int red, int green, int blue)` changes the fixed color only. Values are clamped to 0 to 31.
- `void Off()` stops color math. The subscreen layers and the windows keep their settings.

Combine `Layer.BG1` to `Layer.BG4`, `Layer.Sprites` and `Layer.Backdrop` with `|`. `Layer.Backdrop` is the color behind every layer, palette color 0. The `BlendMode` constants are `Add`, `Average` (add then halve), `Subtract` and `SubtractHalf`. Each component is capped at 31 and floored at 0.

Rules of the hardware to know:

- Only the frontmost pixel of the main screen is mixed. If BG1 is in front of BG2 and only BG2 is in `layers`, the pixels where BG1 covers BG2 stay unchanged.
- Sprites take part only with palettes 4 to 7. Sprites in palettes 0 to 3 are never mixed: keep them for the player and the enemies, and use 4 to 7 for shadows and ghosts.
- A transparency needs the subscreen: `Blend` with the layer seen through the effect in `subScreenLayers`. A layer can be on both screens. A flash, night or fog uses `Tint` and needs no subscreen.
- `BlendMode.Average` halves only where a subscreen layer covers the pixel. Over the fixed color, the sum is not halved.

### Windows

- `void Set(int window, int left, int right)` sets the edges of window 1 or 2, in pixels from 0 to 255, both included. A left edge greater than the right edge gives an empty window.
- `void Mask(int layers, int window, bool outside = false)` hides the chosen layers inside the window, or outside it with `outside: true`, on both screens. A layer masked by both windows is hidden where either window covers it.
- `void Unmask(int layers)` shows the chosen layers everywhere again.
- `void LimitColorMath(int window, bool outside = false)` applies color math only inside the window, or only outside it.
- `void Darken(int window, bool outside = false)` turns the main screen black inside the window, or outside it. Color math still applies on top: with `Tint` in `Add`, the darkened band takes the fixed color.
- `void Off()` removes the masks, the color math limit and the darkening. The edges stay.

`LimitColorMath` and `Darken` share one window choice: the last call sets it for both. The registers of the windows are write-only, so the SDK keeps their values. `Ppu.SetWindows` writes the same registers without updating this copy: do not mix it with `Windows`. A window keeps its edges on every line. To change them line by line, for a circle or a spotlight, use HDMA on `$2126` to `$2129`.

Measured in Mesen on the [test](../Tests/Graphics/ColorMath.cs.txt), each call takes 0.02 to 0.36 ms in PAL: `Off` 0.02 ms, `Blend` 0.14 ms, `Windows.Set` 0.15 ms, `Windows.Off` 0.16 ms, `LimitColorMath` 0.18 ms, `SetColor` 0.21 ms, `Tint` 0.32 ms, `Mask` 0.36 ms. Once set, color math and the windows cost nothing per frame: the PPU applies them while drawing. A flash that calls `SetColor` each frame costs 0.21 ms per frame. A game that uses every method takes 1,922 bytes of code and 20 bytes of WRAM; only the methods called are compiled in.

## Raster effects

The console draws the picture one line at a time, from top to bottom. Between two lines, HDMA can change a video setting: a color, the scroll of a layer, the edges of a window. `RasterEffect` builds the HDMA table of the most common effects, reserves a channel for it and starts it. Once started, the effect runs on its own every frame, without the game's code.

| Effect | Code |
|---|---|
| Sky from dark blue to light blue | `var sky = RasterEffect.Gradient(0, 0, 160, 4, 10, 24, 15, 25, 30); sky.Start();` |
| Parallax on a single layer | `var bands = RasterEffect.ScrollBands(1, new int[] { 64, 48, 112 });` then each frame `bands.SetScroll(0, cameraX / 4, 0);`, `bands.SetScroll(1, cameraX / 2, 0);`… |
| Rippling water | `var water = RasterEffect.Wave(0);` then each frame `water.SetWave(cameraX, cameraY, 160, 64, 2, 32, phase += 4);` |
| Spotlight around the player | `var light = RasterEffect.WindowShape(1); light.Start(); Windows.Darken(1, outside: true);` then each frame `light.SetCircle(playerX, playerY, 64);` |
| Black bands at the top and bottom | `light.SetRectangle(0, 16, 255, 207);` with `Windows.Darken(1, outside: true)` |

Create the effects at load time: each one allocates its table on the WRAM heap once, and the heap is never freed. Call `Start`, `SetScroll`, `SetWave`, `SetRectangle` and `SetCircle` right after `SnesConsole.WaitForFrame()`. `SetWave`, `SetRectangle` and `SetCircle` write a second copy of the table while the console reads the first, then switch at the next frame: the picture never shows half a change.

### Creating an effect

- `RasterEffect Gradient(int colorIndex, int firstLine, int height, int topRed, int topGreen, int topBlue, int bottomRed, int bottomGreen, int bottomBlue)` changes one palette color line by line, from the top color to the bottom color, components from 0 to 31. Above the gradient the color is the top color, below it the bottom color. Color 0 is the backdrop, seen wherever no layer covers the screen. The table holds one entry per change of color, 5 bytes each: about 320 bytes for a gradient over 64 lines.
- `RasterEffect ScrollBands(int layer, int[] heights)` splits layer 0 to 3 (BG1 to BG4) into horizontal bands, from the top of the screen. The last band reaches the bottom.
- `RasterEffect Wave(int layer)` prepares a wave on layer 0 to 3. It takes 2,348 bytes of heap.
- `RasterEffect WindowShape(int window)` gives window 1 or 2 its own edges on every line. It takes 1,184 bytes of heap. The window starts empty.
- `RasterEffect Custom(int mode, int port, byte[] table)` plays your own table, in the hardware format and ending with a 0 byte. `mode` is the DMAP byte, `port` the low byte of the PPU register, for example `0x0D` for BG1HOFS. An indirect table reads its data in bank `$7E`.

### Using an effect

- `bool Start()` starts the effect from the next frame. Called during the picture, it first waits for the vertical blank: a channel started in the middle of a frame would write garbage.
- `void Stop()` stops the effect. The settings it wrote last stay until the game changes them.
- `void Release()` stops the effect and gives its channel back. The effect cannot start again.
- `int Channel` is the HDMA channel of the effect, or -1 when the six channels were already taken. `Start` then returns `false`.
- `void SetScroll(int band, int x, int y)` sets the scroll of one band of `ScrollBands`, in pixels.
- `void SetWave(int x, int y, int firstLine, int lines, int amplitude, int period, int phase)` scrolls the layer by `x`, `y`, and moves the lines `firstLine` to `firstLine + lines - 1` from side to side around `x`. `amplitude` is the largest shift in pixels, from 0 to 127. `period` is the number of lines of one whole wave, from 2 to 256. `phase` is the position in the wave, 256 steps per wave: add a few steps every frame to make it move.
- `void SetRectangle(int left, int top, int right, int bottom)` makes the window of `WindowShape` a rectangle, edges included. An empty rectangle, for example `SetRectangle(1, 0, 0, -1)`, hides nothing.
- `void SetCircle(int centerX, int centerY, int radius)` makes the window a disc. The center may be off screen. The radius goes from 0 to 255.

A window shape only sets the edges. What the window does comes from `Windows`: `Windows.Mask` hides layers inside it, `Windows.Darken` turns it black, `Windows.LimitColorMath` limits color math to it. [Color math and windows](#color-math-and-windows)

### Channels and limits

The effects take HDMA channels 7 down to 2, in the order of creation. Channels 0 and 1 serve the sprite table and the video loads. S-DD1 cartridges use channel 3 for their decompression: in such a game, keep to four effects at a time. The game's own HDMA channels, reserved with `Dma.Reserve` or `Dma.ConfigureHdma`, are skipped, and `Dma.EnableHdma` leaves the effects running. [Hardware ownership](#hardware-ownership)

An effect owns its register while it runs. A wave or bands on a layer replace the scroll that `BackgroundLayer.SetScrollX` or `Ppu.SetScroll` write. A gradient changes its color on every line: `Palette.SetColor` on the same color is overwritten. A window shape replaces the edges set by `Windows.Set`.

### Cost

Measured in Mesen PAL on the [test](../Tests/Graphics/RasterEffect.cs.txt) and on a measurement program.

| Call | Time | When |
|---|---|---|
| `Gradient`, 64 lines | 45.7 ms | once, at load time |
| `Gradient`, 224 lines | 115 ms | once, at load time |
| `ScrollBands`, 3 bands | 3.4 ms | once |
| `Wave` | 21.7 ms | once |
| `WindowShape` | 5.9 ms | once |
| `SetScroll` | 0.33 ms | per band |
| `SetWave`, 50 lines | 2.3 ms | per call |
| `SetWave`, 224 lines | 7.7 ms | per call |
| `SetWave`, new amplitude | +11 ms | when the amplitude changes |
| `SetRectangle` | 0.68 ms | per call |
| `SetCircle`, radius 40 | 4.3 ms | per call, 5.8 ms when the radius changes |
| `Start` / `Stop` | 0.70 / 0.15 ms | per call |

The loops that run every frame are 65816 routines. A wave keeps the 256 shifts of its amplitude: keep the amplitude fixed and animate the phase. A disc keeps the widths of its radius: a spotlight that follows the player at a constant radius avoids 1.5 ms per frame. The table only describes the lines of the effect: one entry for the lines above, one per line inside, one for the lines below. The cost therefore depends on the height of the wave or the disc, not on the screen.

HDMA itself takes a few cycles on the lines where it writes. In Mushroom Quest (PAL, 20 ms per frame, 4.82 ms per frame on average without effects), a sky gradient adds 0.05 ms per frame; a wave on 40 lines animated every frame, 2.1 ms more; a spotlight of radius 72 that follows the player every frame, 7.3 ms more. The three together use 14.2 ms on average and 18.6 ms at worst: no frame was over.

## Text

- `void Write(int tilemap, int column, int row, string text)` — Writes text with the project's character set in a 32 × 32 tile video map. tilemap is its VRAM address in words. column and row go from 0 to 31. Tile 0 of the font must be the space. Writing stops at the right edge. A position outside the map is ignored. Load the font and write during blanking.

### Text windows

`Tilemap.WriteWindow(column, row, width, height, text)` replaces the content of a rectangle using the font loaded by `Tilemap.LoadFont`. Coordinates and dimensions are expressed in 8 × 8 pixel characters. The rectangle must have a positive width and height and fit on a single page of 32 × 32 characters.

Words wrap at spaces. A word wider than the window is split over several lines. LF (`\n`) and CRLF (`\r\n`) force a line break. Text beyond the last line is truncated. Unused cells are filled with spaces at each call, and an empty string clears the whole window.

The method returns `true` after writing, even if the text was truncated. If the font is not loaded or the rectangle is invalid, it returns `false` before any VRAM write.

Call the method during forced blanking, when the message changes. The text stays on screen between calls. On a 20 × 3 character window in Standard PAL, Mesen measured **1.44 ms** to write the test message over three lines and **0.70 ms** to replace it with seven characters, clearing included.

#### Pagination

`Tilemap.WriteWindowPage(column, row, width, height, text, offset = 0)` shows a page during forced blanking, with the same rules for dimensions, line breaks and clearing as `WriteWindow`. Leave out `offset` to start at the beginning of the message. The game chooses when to show the next page.

| Return value | Meaning |
|---|---|
| Positive | Byte position of the next character to show. Pass this value and the same text to the next call. |
| `0` | The last page is shown. A new call with zero starts the message again. |
| `-1` | Missing font, invalid rectangle or position outside the text. VRAM is left untouched. |

#### Fonts, accents and special characters

The default character set covers printable ASCII. To customize it, put a UTF-8 file named `font.charset` next to the `.csproj`. List 96 distinct characters in the order of the 8 × 8 tiles of the PNG passed to `LoadFont`, from left to right and top to bottom. Line breaks separate the rows of the file. Spaces are significant. Keep the space, `#`, `-`, the digits and `?` at their ASCII positions (tile index = ASCII code minus 32) for clearing, number display and the replacement of missing characters.

In the C# code, write the messages directly, accents included. The compiler normalizes accents (NFC) and encodes each character in one cell. Any missing character is shown with the `?` tile. LF and CRLF stay layout commands. The positions returned by pagination are positions in this encoded text. Pass them unchanged to the method.

`Text.GetGlyphId(text)` gives the index of the first tile in the sheet (from 0 to 95). An empty string, a line break or a missing character gives the index of `?` (31). The same character set applies to `WriteText`, `WriteWindow`, `WriteWindowPage` and `Text.Write`. All the fonts loaded by one game must follow this order.

The [accented test character set](../Tests/Graphics/latin.charset) and its [glyph sheet](../Tests/Graphics/latin-font.png) are a pair to copy or adapt. Each accent and symbol takes one of the 96 available places.

#### Message catalog in ROM

A catalog is a UTF-8 file whose name ends with `.messages.json`. The top level of the JSON maps each language to an object of translations. Each translation maps an identifier to a string. The languages must define the same identifiers, in the order of their choice. Names are case-sensitive. Use simple identifiers for languages and messages, for example `en` and `DoorLocked`. Resource suffixes are reserved for the compiler.

| Call | Behavior |
|---|---|
| `new MessageCatalog(file, language)` | Opens a catalog compiled into ROM, by its path relative to the project. An unknown initial language leaves the catalog without a selection. |
| `catalog.SetLanguage(language)` | Selects a language for this instance. A missing language returns `false` and keeps the previous selection. |
| `catalog.Get(identifier)` | Returns the string in ROM. A missing identifier or an empty selection returns an empty string. |

The compiler prepares the translations with the character set of the project's font. The console performs a binary search in the selected table. The call to `Get` does not copy the text and does not allocate memory on the heap. Keep the string while its pages are being read. After a language change, get the new translation and start again at position zero. The [story.messages.json](../Tests/Graphics/story.messages.json) file shows the format.

In the Standard PAL test in Mesen (two languages, two identifiers), getting a message takes 0.174 to 0.208 ms, marker cost subtracted and display excluded. This measurement concerns this small catalog. The number of comparisons grows logarithmically with the number of identifiers. Moving to the next page reuses the string already obtained.

#### Progressive reveal

`Text.LayoutPage(glyphs, width, height, text, offset)` prepares a page in a reusable `byte` array, one glyph identifier per cell, line by line. Dimensions go from 1 to 32. The line break rules and the return value are those of `WriteWindowPage`. A buffer that is too small or invalid parameters give `-1` before any write. Preparation happens once per page. A 20 × 3 cell window uses 60 bytes of data in the buffer. Keep the start position of the page so it can be revealed entirely, then use the returned position to move on.

`map.WriteGlyph(column, row, glyph)` writes one cell with the loaded font, during VBlank or forced blanking. The glyph goes from 0 to 95. An invalid position or index is ignored. A window cleared beforehand lets you skip the spaces. The game chooses the pace in frames and can reveal the full page at once with `WriteWindowPage` using its start position.

In the 20 × 3 cell Standard PAL test, Mesen measures about 0.158 ms to read an index from the buffer, compute the column and write the glyph. This measurement excludes page preparation, controller reading and delay handling.

#### Interactive choice, font change and budget

The [DialogueChoice](../Tests/Graphics/DialogueChoice.cs.txt) example uses the controller's press edge to separate reveal, page change and confirmation. The choice stays a game state. Reloading a sheet of 96 glyphs with `LoadFont` during forced blanking replaces their patterns in VRAM. If both sheets follow the same `font.charset`, the indices already shown, the text prepared in RAM and the pagination position stay valid.

Measurements on an earlier version of the Standard PAL test ROM, with a catalog of the same size, in Mesen:

| Resource or operation | Scope | Result |
|---|---|---:|
| Catalog in ROM | 2 languages × 5 identifiers. Tables and header: 136 bytes; 16 descriptors of distinct strings: 448; terminated UTF-8 strings: 256; extra glyph encodings: 83. Count of the compiled format, shared strings counted once. | 923 bytes |
| Catalog object in WRAM | Change of the heap pointer during construction | 8 bytes |
| Page buffer in WRAM | 20 × 3 cell array, 60 useful bytes and a 4-byte header | 64 bytes |
| Active font in VRAM | 96 tiles of 8 × 8 pixels at 4 bits per pixel, palette excluded | 3,072 bytes |
| Prepare one line in WRAM | `Text.LayoutPage`, 20 × 1, one full line with an accented character | 9,408 master cycles, about 0.44 ms (compared with 112,456 cycles with the generic C# loop) |
| Write the same line directly in VRAM | `WriteWindowPage`, forced blanking | 14,826 master cycles, about 0.70 ms |

On the first full page of the same window (20 × 3), preparation alone goes from 287,632 to 20,728 master cycles, that is about 13.52 ms then 0.97 ms. Both line times are measured separately, marker cost subtracted. The buffer is prepared when the page changes. The heap stays stable during the walk-through after the catalog and the buffer are created. The 72 bytes measured for these two allocations exclude the stack, the compiler frames and the other objects of the game. The ROM total of 923 bytes excludes the code, the fonts and the cartridge padding.

### Number display

- `Tilemap.WriteNumber(int column, int row, int value, int width, bool zeroPad = false)` writes a signed integer in a fixed field with the font loaded by `LoadFont`. For this display, the font must contain the space, the digits 0 to 9, the minus sign and the # character at their ASCII positions. The field must fit on a single 32-column page. Call the method during forced blanking or VBlank. In Standard PAL in Mesen, writing `99` in a four-character field took about 0.37 ms with the native routine, compared with 1.03 ms with its first version. Check the VBlank budget if several fields change in the same frame.
- `Text.FormatNumber(byte[] destination, int offset, int value, int width, bool zeroPad = false)` writes the same field in ASCII into a buffer provided by the game, without a terminator. This method lets you choose where to display it.

The field is right-aligned. By default, spaces replace the unused characters. With `zeroPad`, zeros follow the sign, if any. If the number is wider than the field, the field is filled with `#` and the method returns `false`. A destination out of bounds returns `false` without changing the field. Both methods cover `int.MinValue` and `int.MaxValue` and allocate no memory on the heap.

## Saving to SRAM

The `LoROM-SRAM` and `HiROM-SRAM` profiles provide 8,192 bytes. Choose the profile with `<SnesCartridge>LoROM-SRAM</SnesCartridge>` in the project or `dotnet build -p:SnesCartridge=HiROM-SRAM`. `Sram.Capacity` gives the capacity of the compiled profile. On the other profiles, the capacity is zero and the operations return `false`. On real hardware, the cartridge must provide the SRAM and keep it powered when the console is off.

| Call | Contract |
|---|---|
| `Sram.Read(offset, data)` / `Sram.Write(offset, data)` | Copies exactly the length of the array starting at the byte offset. Checks the whole range before copying. |
| `Sram.Save(offset, version, data)` | Writes a record made of an eight-byte header and the content of the array. The version is an integer from 0 to 65,535 chosen by the game. |
| `Sram.Load(offset, version, data)` | Checks the signature, the exact version, the expected length and the CRC before filling the array. On failure, the array keeps its previous value. |

The header contains the bytes `53 56` in hexadecimal, followed by three 16-bit little-endian integers: version, length and CRC-16/CCITT-FALSE of the content (polynomial `0x1021`, initial value `0xFFFF`). The game chooses the layout of its data and the offsets of its slots. The first write invalidates the signature; the last one restores it. An interruption can make the single copy unusable. To keep the previous generation, use the two-copy methods below. In emulation, keep the battery file associated with the ROM between runs.

### Two-copy saves

`Sram.SaveWithBackup(offset, version, data)` writes to the inactive copy and validates its marker last. `Sram.LoadWithBackup(offset, version, data)` loads the most recent valid generation for this version and this length. If both copies fail the checks, it returns `false` and keeps the array. The first full save sets the recovery point. Losing the whole SRAM affects both copies.

Reserve **2 × (8 + array length)** contiguous bytes per slot. The maximum length at offset zero is 4,088 bytes. Keep a fixed length and version for each slot. To migrate a format, read the old one, then save the new one in a separate area. The single and double formats use different markers. The CRC covers the generation, the version, the length and the content.

## Collision

- `bool RectanglesOverlap(int ax, int ay, int widthA, int heightA, int bx, int by, int widthB, int heightB)` — Returns true if the two axis-aligned rectangles overlap. Give the top-left corner and the dimensions of each rectangle in the same unit. Two edges that only touch, or a zero or negative dimension, give false.

## Camera2D

These static functions work on one axis at a time, in whole pixels. They accept the dimensions computed by the game, whatever the source of the data. They allocate no memory per camera and write to no video register.

| Call | Result |
|---|---|
| `Clamp(origin, worldSize, viewportSize)` | Clamps the coordinate of the left or top edge between 0 and `worldSize - viewportSize`. Returns 0 if the world fits in the window or if a dimension is zero or negative. |
| `CenterOn(target, worldSize, viewportSize)` | Places the target at index `viewportSize / 2` of the window, then applies the same clamping. A small room stays aligned on the origin. |
| `ToScreen(worldPosition, cameraOrigin)` | Returns the signed difference in pixels. An off-screen position is kept. The difference must fit in an `int`. |

For a C# map `byte[,] cells` of square tiles, the width in pixels is `cells.GetLength(1) * tileSize` and the height is `cells.GetLength(0) * tileSize`. Compute the origin once per frame and share it between the scenery and the sprites. The HUD uses its screen coordinates directly.

```csharp
int cameraX = Camera2D.CenterOn(targetX, worldWidth, 256);
int cameraY = Camera2D.CenterOn(targetY, worldHeight, 224);
map.SetCamera(cameraX, cameraY);
sprite.Draw(slot, Camera2D.ToScreen(worldX, cameraX), Camera2D.ToScreen(worldY, cameraY));
```

The game can apply its own follow logic before calling `Clamp`. For a subpixel position, first convert to pixels with `Subpixel.ToPixels`.

When the window size is a constant, for example `256` or `224`, the compiler inlines the clamping in the calling code. For `CenterOn`, it also computes half the window size at compile time. A size determined during play keeps the same centering and clamping rules.

The compiler translates `ToScreen` into a 32-bit subtraction. For an assignment such as `screenX = Camera2D.ToScreen(worldX, cameraX)`, it can read the coordinates and write the result directly in memory when the operands and the destination allow it. This avoids going through the processor stack, including when the screen position is negative.

## Subpixel

A subpixel position or speed fits in a 4-byte signed `int`. `Subpixel.One` is 256 units per pixel. The precision is 1/256 of a pixel, for positions from −8,388,608 to 8,388,607 + 255/256 pixels. Operations on coordinates need no allocation.

| Call | Result |
| --- | --- |
| `FromPixels(pixels)` | Converts a whole number of pixels into subpixel units. An input out of range gives the nearest representable bound. |
| `Add(position, delta)` | Adds two values in subpixel units. An overflow gives `int.MinValue` or `int.MaxValue`. |
| `ToPixels(position)` | Returns the integer coordinate rounded down. So −½ pixel belongs to pixel −1. |
| `Cos(angle)`, `Sin(angle)` | X and Y components of a unit direction, in the range −256 to 256. One turn is 256 clockwise steps. Angle 0 points right and 64 points down. The values use a precomputed table of 65 words, loaded once on the first use of angles. For the angle toward a target and a speed along it, see [GameMath](#gamemath). |

Keep the subpixel position between frames. To move it by half a pixel, write `x = Subpixel.Add(x, Subpixel.One / 2)`. Convert with `Subpixel.ToPixels(x)` when drawing. To query `CollisionGrid`, ask for the movement between the start and end pixels. If a wall shortens the movement, snap the subpixel position to the contact pixel with `FromPixels`. The usual integer coordinates can still be used directly for drawing and collisions.

### Cost of subpixel movement

Use subpixels when a speed or an acceleration needs a fraction of a pixel. For steps that are always whole, pixel coordinates are enough. The cost depends on the operations performed and on how positions are stored.

Average time per frame measured in Mesen 2.2.1, in PAL, over 60 frames per scenario with a Standard ROM built in Release. The loop updates two `int[]` coordinate arrays (X and Y) and calls `SpriteImage.Draw` once per projectile. The measurement starts after waiting for the refresh and covers movement and drawing. Collisions, sound and angle calculations are not measured.

| Calculation per axis every frame | 1 projectile | 12 projectiles |
|---|---:|---:|
| Whole pixels, 1-pixel steps | 0.42 ms | 4.18 ms |
| Manual subpixels, adding 128 units and converting with `>> 8` | 0.46 ms | 4.61 ms |
| `Subpixel.Add` and `ToPixels`, same half pixel, before optimization | 0.45 ms | 4.44 ms |
| `Subpixel.Add` and `ToPixels`, same half pixel, optimized compiler | **0.39 ms** | **3.79 ms** |

With 12 projectiles, this loop uses about **19% of the 20 ms budget** of a frame at 50 fps. The optimization saves **0.65 ms per frame** on the same trajectory by avoiding trips through the processor stack. The measured gap with whole pixels is specific to this loop.


## GameMath

An enemy that shoots at the player needs the direction from the enemy to the player, then a speed along that direction. `GameMath` gives these calculations with integers only, using ROM tables and the console's hardware multiplier and divider. Angles follow `Subpixel.Sin` and `Subpixel.Cos`: 256 steps per turn, 0 points right, 64 down, 128 left and 192 up.

```csharp
// When the enemy fires: aim at the player, then move the bullet by a constant speed.
int angle = GameMath.Angle(Player.X - enemyX, Player.Y - enemyY);
bulletSpeedX = GameMath.VelocityX(angle, 384);   // 1.5 pixels per frame, in subpixels
bulletSpeedY = GameMath.VelocityY(angle, 384);
// Each frame:
bulletX = Subpixel.Add(bulletX, bulletSpeedX);
bulletY = Subpixel.Add(bulletY, bulletSpeedY);
```

| Call | Result |
|---|---|
| `int Angle(int dx, int dy)` | Direction from a point to a target `dx`, `dy` away, from 0 to 255. Within one step of the exact angle: 0.11 step at worst over the 1,024 test vectors. A zero vector gives 0. |
| `int Distance(int dx, int dy)` | Length of the vector, within 1 % and one unit: 0.38 % at worst above 1,000 in the test. Exact on the axes. Each component up to ±1,073,741,823. |
| `int Sqrt(int value)` | Square root rounded down, exact for every value from 0 to `int.MaxValue`. A negative value gives 0. |
| `int VelocityX(int angle, int speed)`, `int VelocityY(int angle, int speed)` | `speed × Cos(angle) / 256` and `speed × Sin(angle) / 256`, rounded toward zero, so that opposite directions give opposite speeds. `speed` up to ±8,388,607. |

### Cost

Measured in Mesen PAL, call included: `Angle` 0.16 ms for a short vector, 0.47 ms for a vector of several million; `Distance` 0.21 and 0.57 ms; `VelocityX` or `VelocityY` 0.15 ms; `Sqrt` 0.29 ms for 200 and 0.78 ms for `int.MaxValue`. In a copy of Mushroom Quest where eight enemies call `Angle`, `Distance`, `VelocityX` and `VelocityY` every frame, the average frame goes from 4.82 to 11.79 ms and the worst from 8.72 to 15.77 ms, with the loop: about 0.9 ms per enemy. Aim when an enemy fires or every few frames rather than every frame.

The routines are 65816 code, 744 bytes for the four of them, emitted only in games that call `GameMath`. `Angle` adds a 129-byte arc tangent table, `Distance` a 129-byte table, and the speeds use the 512-byte sine table shared with Mode 7 and raster waves. [Test](../Tests/Gameplay/GameMath.cs.txt)

## GameClock

A PAL console shows 50 frames per second, an NTSC console 60. A game that moves its hero by one pixel per frame therefore runs 17 % slower in PAL, and a 3-second timer counted in frames lasts 3.6 seconds. This was the case of most games of the time. `GameClock` lets a game keep that behavior or give the same durations on both consoles.

```csharp
GameClock.SetMode(ClockMode.RealTime);   // 60 logic steps per second, PAL or NTSC
while (true)
{
    int steps = GameClock.Wait();          // replaces SnesConsole.WaitForFrame()
    for (int i = 0; i < steps; i++) Logic();   // movement, timers, animations: tuned for 60 Hz
    Draw();
}
```

| Call | Result |
|---|---|
| `int Wait()` | Waits for the next frame like `SnesConsole.WaitForFrame` and returns the logic steps to run. `ClockMode.Regional` (default): 1 per frame. `ClockMode.RealTime`: 1 per frame in NTSC; in PAL, 1 per frame and 2 one frame in five, that is 60 per second. |
| `void SetMode(int clockMode)` | `ClockMode.Regional` or `ClockMode.RealTime`. |
| `bool IsPal`, `int FramesPerSecond` | Region of the console, read from the PPU at the first use, whatever the region of the ROM. |
| `int FramesFor(int milliseconds)` | Video frames that last this time on this console, rounded: 150 for 3,000 ms in PAL, 180 in NTSC. |
| `int PerFrame(int perFrameAt60Hz)` | A speed set for 60 Hz converted to this console: unchanged in NTSC, × 6 / 5 rounded in PAL. For a game that keeps one update per frame and wants smooth motion: the steps of `RealTime` give the exact logic but move twice one frame in five in PAL. |
| `int Frames`, `int LateFrames` | Frames since the first `Wait`, missed frames included, and the number of missed frames. |

**Missed frame.** When the game's work lasts longer than one frame, `Wait` sees that a vertical blank began while the game was still working and returns one more step: the game keeps its pace. Only one frame is caught up: after a longer pause, such as a loading, the game resumes where it stopped instead of jumping forward. For this, `Wait` sets the vertical timer to line 225 and reads its TIMEUP flag ($4211), which stays set until read. The RDNMI flag would not do: the console also clears it at the end of the vertical blank, and a frame that ends during the display would go unnoticed. The CPU keeps interrupts masked, so the timer only raises the flag. `Wait` writes $4200 (NMITIMEN) with automatic controller reading on; a game that uses the IRQ timer or reads $4211 itself must not use `GameClock.Wait`.

**Measured in Mesen** on the [test](../Tests/Gameplay/GameClock.cs.txt), in RealTime mode over 3 seconds: 180 logic steps in both regions, 150 video frames in PAL and 180 in NTSC as counted by the emulator, 1 or 2 steps per frame in PAL and never 0. A speed of `PerFrame(256)` moves 180.00 pixels in NTSC and 179.88 in PAL: no visible drift. After a frame whose work ends during the display of the next frame, `Wait` returns 2 steps and `LateFrames` counts 1.

**Cost** in PAL: `Wait` takes 0.25 ms more than `WaitForFrame`, in vertical blank; `PerFrame` 0.44 ms and `FramesFor` 1.07 ms, to compute once at load time rather than each frame. In a copy of Mushroom Quest whose main loop calls `GameClock.Wait`, the average frame goes from 4.82 to 4.97 ms, for 546 bytes of code and 24 bytes of variables. A game that does not use `GameClock` is unchanged.

## CollisionGrid

`CollisionGrid` computes the allowed movement of a rectangular hitbox on a grid of square cells. Cell zero is empty. Any cell value other than zero is solid on its four faces. Outside the map is empty.

| Call | Role |
| --- | --- |
| `new CollisionGrid(byte[,] cells, int cellSize)` | Uses the C# array indexed by row then column. The cell size is in pixels. Any change to the array takes effect at the next query. |
| `new CollisionGrid(LdtkIntGrid grid)` | Uses the cell size saved in LDtk and reads the values directly from ROM. No copy of the level in WRAM. |
| `MoveX(x, y, width, height, dx)` | Returns the allowed signed horizontal distance in pixels. A positive value moves right. |
| `MoveY(x, y, width, height, dy)` | Returns the allowed signed vertical distance in pixels. A positive value moves down. |

Coordinates are local to the grid. The hitbox starts at `(x, y)`, with the right and bottom edges excluded. An exact contact allows sliding along a face. Start from a position free of any overlap. The methods examine the rows or columns crossed by the leading edge, even if the movement spans several cells.

Apply the returned distance before resolving the second axis. The chosen order decides how the hitbox goes around a corner.

For cells of 8, 16 or 32 pixels, for example, a movement of at most one cell can reach only one new row or column. The compiler optimizes this case for the usual level coordinates. As long as the edge of the hitbox stays in the same cell, no collision cell is read. Longer movements keep the full sweep. The SDK runs no automatic check per frame.

```csharp
x += grid.MoveX(x, y, width, height, dx);
y += grid.MoveY(x, y, width, height, dy);
```

An empty grid allows the full movement. A zero or negative hitbox dimension returns zero. A missing or non-positive cell size, or a grid extent in pixels larger than `int.MaxValue`, also returns zero. Queries reuse the grid and make no allocation.

### Platforms and projectiles

These optional queries work with a C# grid or an LDtk IntGrid. Each query interprets the values of its own grid. To combine solid walls with one-way platforms, use one grid per behavior. Apply the horizontal movement on the solid grid, then limit the descent with both grids.

| Call | Convention |
|---|---|
| `MoveYOneWay(x, y, width, height, dy, ignoreTop = -1)` | Returns a signed vertical movement. Only the top face of non-empty cells stops a descent that crosses it. A rise goes through these surfaces freely. To drop through on purpose, pass in `ignoreTop` the Y coordinate of the surface in world pixels. The default value (−1) tests all surfaces. A lower platform stays active in the same movement. |
| `HitsAlongPath(x0, y0, x1, y1)` | CCD of a point against a fixed grid of solid cells. Returns `true` as soon as the straight segment between the old and the new position meets an occupied cell. Both positions are included. A still point tests its own cell. |

For short movements on an 8 or 16 pixel grid, the compiler can directly test the only row the feet can reach. If this row matches `ignoreTop`, no cell read is needed. Longer movements keep the full sweep to detect the next platforms.

When the path goes exactly through an inner corner, the segment enters the diagonal cell directly. The two side cells that are only grazed are ignored. On a vertical or horizontal boundary, the point belongs to the column on the right or the row below respectively. The CCD describes a point-like projectile. A projectile with a radius or a larger hitbox would need a sweep of its shape.

The compiler generates a 65816 walk for shots between cells. Within one bank, the routine moves directly through the collision data. If an LDtk IntGrid spans several banks, the routine finds the row in the ROM directory at each change of line. No copy of the map in RAM is needed. The search stops at the first occupied cell.

Measurements per call in Mesen, in a Standard PAL ROM, on a grid of 34 × 34 cells of 8 pixels. Each value is the median of eight instrumented calls from point (1, 4).

| Movement (X, Y) | C# grid in RAM | LDtk IntGrid in ROM |
|---|---:|---:|
| (4, 0), same cell | 0.25 ms | 0.26 ms |
| (16, 0), no hit | 0.27 ms | 0.28 ms |
| (16, 16), no hit | 0.45 ms | 0.47 ms |
| (64, 64), no hit | 0.58 ms | 0.60 ms |
| (256, 256), no hit | 1.12 ms | 1.14 ms |
| (256, 256), hit in cell (1, 1) | 0.43 ms | 0.45 ms |

The duration also depends on the angle, the cell size and the position of the end points. On the same LDtk grid, a shot of (256, 137) without an obstacle takes 1.72 ms. It takes 3.43 ms when starting one pixel left of the map. For extreme coordinates, the compiler keeps the calculations on the full width of an integer.

On this LDtk grid, a loop of twelve horizontal 16-pixel shots without a hit took 5.61 ms, that is 28% of the 20 ms budget at 50 frames per second. This measurement includes the coordinate calculations and the collision queries. Rendering and audio are excluded.

### Slopes

`MoveYSlopes` puts the feet of a hitbox on floors described by height profiles: 45° or gentler slopes, hills, ramps over several cells. Use a dedicated grid for the floors, slopes and flat ground together, and keep walls and ceilings in a solid grid.

```csharp
// Profiles of 8 columns per cell value from 1: height of the floor above the bottom of the cell.
static readonly byte[] heights = {
    8, 8, 8, 8, 8, 8, 8, 8,   // 1: flat
    1, 2, 3, 4, 5, 6, 7, 8,   // 2: rising to the right
    8, 7, 6, 5, 4, 3, 2, 1,   // 3: falling to the right
};
x += walls.MoveX(x, y, width, height, dx);
y += floors.MoveYSlopes(x, y, width, height, fallSpeed, heights, onGround ? 4 : 0);
onGround = floors.Landed;
```

| Call | Convention |
|---|---|
| `MoveYSlopes(x, y, width, height, dy, heights, snap = 0)` | Returns the vertical movement of the feet. `heights[(value - 1) × cellSize + column]` is the height of the floor in the pixel column of the cell, from 0 (no floor) to the cell size. A value beyond the table is a full cell. An upward movement is never limited: slopes are crossed from below, like one-way platforms. |
| `bool Landed` | `true` when the last call left the feet on a floor. |

Rules at the edges and corners:

- The point at the bottom center of the hitbox decides: at the top of a slope or at the edge of a platform, the hitbox may overhang by half its width before falling.
- A floor up to one cell above the feet lifts them: walking into a rising slope climbs it, whatever the speed, up to one cell per frame. A higher floor does not lift them; put the walls that must stop the hitbox in the solid grid.
- Going down a slope faster than the fall speed leaves the ground for a few frames. `snap` searches a few more pixels below the movement and keeps the feet on the slope. Pass 0 during a jump, otherwise the hitbox is pulled back onto the ground.

The [test](../Tests/Gameplay/Slopes.cs.txt) walks a hitbox over a hill of 45° slopes and a 2:1 ramp, pixel by pixel to the right, then at 3 pixels per frame to the left, and compares each position with the expected ground. It also checks a fast fall, rises, the lift limit, the edges of the map and an LDtk IntGrid in ROM, which agrees with `MoveYOneWay` on full cells.

The compiler runs the call as 65816 code with the hardware divider and multiplier when the coordinates, sizes and travels are non-negative and below 65,536 and the cells measure 1 to 255 pixels; other calls run the C# body, with the same results. Measured in Mesen PAL on a grid of 8-pixel cells, call included, the time grows with the rows crossed by the search: 0.43 ms for a hitbox walking on the ground (fall of 2, snap of 4), 0.37 ms in the air with a fall of 2, 0.43 ms for 16 pixels, 0.63 ms for 64 pixels and 1.35 ms for 256 pixels, against 1.03, 0.80, 1.06, 1.86 and 4.86 ms for the C# body alone. 2,384 bytes of code and 84 bytes of variables, only in games that call it. The test compares both paths on a RAM grid and an LDtk grid in ROM.

## FixedList

`FixedList<T>` is a list whose capacity is set when it is created: the enemies of a level, the shots on screen, the particles of an explosion. The elements follow each other in one array, allocated once on the heap, so adding or removing an element never allocates memory.

```csharp
struct Shot { public int X, Y; }

var shots = new FixedList<Shot>(16);     // room for 16 shots, empty at first
if (!shots.Add(new Shot { X = 120, Y = 200 })) { /* full: drop the shot */ }

for (int i = 0; i < shots.Count; i++)
{
    shots[i].Y -= 4;                     // changes the shot in the list
    if (shots[i].Y < 0) { shots.RemoveAtSwapBack(i); i--; }
}
```

| Call | Behavior |
|---|---|
| `new FixedList<T>(capacity)` | Creates an empty list for up to `capacity` elements. `T` can be a struct, a class, `int`, `bool`, `byte` or `ushort`. |
| `Count`, `Capacity`, `IsFull` | The number of elements, the capacity, and `Count == Capacity`. |
| `list[i]` | The element at index `i`, from `0` to `Count - 1`. It is a reference: for a struct, `list[i].X += 1` and `ref var shot = ref list[i]` change the element in the list. Any other index stops the game, like an index outside an array. |
| `Add(item)` | Adds the element at the end. Returns `false` without adding anything when the list is full. |
| `RemoveAt(i)` | Removes the element; the following ones move back by one place, so the order is kept. |
| `RemoveAtSwapBack(i)` | Removes the element and puts the last one in its place: faster, for lists whose order does not matter. |
| `Clear()` | Empties the list. The capacity does not change. |

A list takes 8 bytes for the object plus its array: 92 bytes of heap for 10 two-field structs. The compiler reads `list[i]` without a call: it checks the list and the index against `Count`, then goes straight to the element, and keeps its address for the fields that follow, until the index changes or a method is called. Measured in Mesen PAL, 100 `list[i].X += dx; list[i].Y += dy;` take 6.27 ms, against 5.84 ms for an array of structs; with `ref var e = ref list[i]`, 7.20 ms. `RemoveAt` copies the elements that follow, `RemoveAtSwapBack` copies one element.

## IndexPool

`IndexPool` hands out integer indices to access reusable slots. The game chooses what each slot contains and allocates its arrays or objects separately. The same index can thus refer to a position, a speed and a state in three separate arrays.

| Call | Behavior |
|---|---|
| `new IndexPool(capacity)` | Allocates the table at creation. A positive capacity gives indices from `0` to `capacity - 1`. A zero or negative capacity creates an empty pool. The capacity is fixed. |
| `Acquire()` | Returns an available index. New indices are handed out in increasing order. Released indices come first, starting with the last one released. When the pool is full or has no capacity, returns `-1` and keeps its state. Index `0` is valid. |
| `Release(id)` | Makes the index available at once for a new acquisition in this pool. An index out of range, never handed out or already free is ignored. |

### Life cycle

Create the pool and the associated data at load time. At each acquisition, check `id >= 0` before indexing the arrays. Initialize the slot's data, because it may come from its previous occupant. If `Acquire()` returns `-1`, the game chooses to postpone or drop the request.

On removal, finish using the slot, then call `Release(id)`. The data stays in memory. The game manages the list of elements to update or draw itself. Each pool is independent. An index is a plain integer, valid only for the pool that handed it out and until it is released. After it is handed out again, a former holder that calls `Release(id)` again would free the new occupant.

### Memory and time cost

On the current SNES target, a pool of positive capacity N takes **16 fixed bytes, plus the slot table** on the WRAM heap. The object takes 12 bytes and the header of its single allocated array 4 bytes. Up to 255 slots included, each slot takes one byte and the table size is rounded up to the next even number. From 256 slots, the table takes 2 × N bytes. An empty pool takes 16 bytes. Add the cost of the game's data separately. The capacity must fit in the heap available at creation. As with the other SDK arrays, a heap overflow triggers the safety stop.

Creation initializes the array in O(N). Then `Acquire()` and `Release(id)` perform a bounded number of operations in O(1), whatever the number of occupied slots. They make no allocation. The compiler reads the links on 8 or 16 bits depending on the capacity and passes references and indices to the 65816 routines in registers. The API keeps C# indices of type `int`.

Mesen measurements in a Standard PAL ROM. A single slot is free, at the last index. Each series performs 16 successive acquisitions and releases of the same slot. The figures below give the average time per pair in the median series of eight series, loop and instrumentation included.

| Capacity | Pool WRAM heap | Pool, acquire and release | Search from index 0 in a `byte[]`, then release |
|---:|---:|---:|---:|
| 12 | 28 bytes | 0.11 ms | 1.08 ms |
| 64 | 80 bytes | 0.11 ms | 5.08 ms |
| 300 | 616 bytes | 0.12 ms | 23.25 ms |

The linear search is measured here in an unfavorable case. It can find a slot at the first index in a sparsely filled table and needs less memory for its markers. The pool mainly brings a predictable cost at high occupancy. When objects are created repeatedly, it also lets the game reuse their data **if the game preallocates them**. The SDK's SNES heap does not reclaim abandoned objects. The pool does not speed up the movement, collisions or drawing of the active elements.

## GameRandom

`new GameRandom(int seed = 1234)` creates an independent generator with eight bytes of state. All `int` seed values are accepted. Two instances that get the same seed and then the same calls produce the same sequence. To vary the games, the game can pass the number of frames elapsed before the first press on Start.

| Call | Result |
| --- | --- |
| `rnd.Next(maxExclusive)` | Integer from 0 inclusive to `maxExclusive` exclusive. Returns 0 if the bound is zero or negative. |
| `rnd.Next(minInclusive, maxExclusive)` | Integer from `minInclusive` inclusive to `maxExclusive` exclusive. Returns `minInclusive` if the range is empty. |

An empty range keeps the state. Each draw on a valid range advances the sequence, with no allocation. For a width that is a power of two, a single sample is enough. For other widths, the generator rejects the values outside the range to avoid bias.

## CollisionGroup

A group maps each identifier to an axis-aligned rectangle. All coordinates must use the same frame of reference. Changes take effect at once.

- `new CollisionGroup(capacity)` allocates 16 bytes of RAM per slot, plus the headers of the group and of the array. Identifiers go from zero to `capacity - 1`. All slots start empty.
- `Set(id, x, y, width, height)` adds a rectangle or replaces the one of this identifier. `x` and `y` are the top-left corner. A width or height less than or equal to zero frees the slot.
- `Remove(id)` frees the slot for immediate reuse. `Set` and `Remove` ignore identifiers outside the group.
- `int Find(x, y, width, height, start = 0)` searches from `start` inclusive and returns the first identifier that covers part of the requested area. Two edges that only touch make no contact. The result is `-1` when there is no contact, for an empty area or for a start outside the group.

To go through several contacts, run the same search again with `start = id + 1` after each result. The search walks through the slots in increasing order and stops at the first contact. The cost depends on the number of slots walked through. Queries and movements make no allocation.

## FrameCadence

A cadence spreads work over several game updates. It starts at phase zero and only advances when `Advance()` is called.

- `new FrameCadence(interval)` sets the length of the cycle in updates. With `1`, the work is due at every update. A zero or negative value disables the cadence.
- `bool IsDue(int phase = 0)` tells whether the requested phase is active. A positive or zero identifier is brought back to its position in the cycle. With an interval of two, even identifiers are due at the first update, odd ones at the next. A negative phase returns `false`. Several reads during the same update give the same result.
- `Advance()` moves to the next phase and goes back to zero at the end of the cycle. Call this method only once at the end of the update, after processing all the objects that share the cadence.

## Audio

- `void Initialize()` — Installs the SPC700 driver and initializes the mixing registers. Call this method once before the first audio access.
- `void WriteRegister(int register, int value)` — Sends the driver the number of an S-DSP register and a one-byte value. Waits for the SPC700 acknowledgment.
- `void Play(int voice, int instrument, int pitch, int volume)` — Starts a sound on voice 0 to 7. instrument is 0 for the built-in wave or the number of an imported WAV. pitch is the DSP playback step (4096 for the original frequency, range 0 to 16383). A volume from 0 to 127 is applied to both channels. With music, keep voice 7 for sound effects.
- `bool Play(string path, int voice = 7, int pitch = 4096, int volume = 80)` — Plays a WAV by relative path. By default, voice 7 is free during the music, the pitch is the file's own and the volume is 80 out of 127. Returns `false` for a descriptor of another type.
- `bool Play(int voice, string fileName, int pitch, int volume)` — Plays the WAV given by its path relative to the project. The playback parameters are the same as those of the numeric overload. Returns `false` for a descriptor of another type.
- `void StopVoices(int voiceMask)` — Sends a stop to the voices given by the mask. Bit n selects voice n.

### Audio RAM budget at compile time

When the ROM installs the audio driver, the `Audio RAM:` line of `dotnet build` gives the bytes allocated out of 65,536 and the bytes still available for samples. The count includes the region reserved for the driver (alignment and optional mixer included), the 1,024 bytes of the DSP directory, the BRR-compressed samples (built-in instrument included), and the 576 bytes reserved at the bottom of memory and in the IPL window. With [the echo](#echo), the count also includes its buffer at the top of memory. MIDI sequences are read from ROM. Reservations made by custom audio code are not analyzed.

If a sample no longer fits in the bank, the diagnostic names the file. At placement time, it gives the required BRR size, the room still available and the overflow in bytes.

### Echo

The S-DSP has a hardware echo: each voice can be heard again a little later, softer, as in a cave or a hall.

```csharp
Audio.Initialize();
Audio.EnableEcho(64);          // 64 ms between the sound and its echo
Audio.SetEcho(60, 80);         // volume 60, feedback 80, all voices
Audio.SetEcho(60, 80, 0x80);   // only voice 7, the sound effect voice
Audio.DisableEcho();
```

| Call | Behavior |
|---|---|
| `EnableEcho(milliseconds)` | Turns the echo on for all voices, with volume 40 and feedback 64. The delay is a constant from 1 to 240 ms, rounded up to a multiple of 16 ms. The call waits about 0.35 s at 64 ms, 0.55 s at 240 ms, while the echo memory is cleared: call it while the game loads, after `Initialize`, and again after each `LoadBank`. |
| `SetEcho(volume, feedback = 64, voiceMask = 255)` | Changes the echo during the game. `volume` and `feedback` go from 0 to 127; a high feedback makes repeats that fade slowly. Bit n of `voiceMask` sends voice n into the echo. |
| `DisableEcho()` | Turns the echo off. The memory stays reserved. |

The echo needs 2 KB of audio RAM per 16 ms of delay: 8 KB at 64 ms, 30 KB at 240 ms. The build reads the delay of every `EnableEcho` call, reserves the longest one at the top of the audio RAM and places the samples below. A delay that is not a constant stops the build with `SNES002`. The `Audio RAM:` line shows the reservation, for example `SDK echo buffer 8192 for 64 ms, alignment 192`; if the samples no longer fit, the diagnostic gives the overflow and the size of the echo. Measured in Mesen PAL, `SetEcho` takes 0.53 ms and `DisableEcho` 0.50 ms. A game that does not call `EnableEcho` keeps the whole audio RAM for its samples.

### Audio banks per scene

After `Audio.Initialize()`, `Audio.LoadBank("Sounds/Forest.audio.json")` stops the MIDI sequence, clears the sound effect requests and mutes the DSP before replacing the bank. The path must point to a manifest of the project. The method returns `false` for a descriptor of another type. A missing resource or a bank that is too large produces an error at compile time.

The manifest is a JSON array of WAV paths relative to the manifest's folder, for example `["Flute.wav", "Effects/Jump.wav"]`. Also include the WAVs tied to the MIDI by its `.bank.json` file. MIDI sequences stay in ROM. Referenced samples that appear in no manifest are shared by all banks and are available from initialization. The same WAV can belong to several banks. The number of each sample stays stable in the ROM (255 distinct WAVs at most). An entry missing from the active bank produces silence.

The call is synchronous. The standard driver stays in audio RAM. The SDK transfers the needed directory entries and the BRR samples in three-byte packets. Plan the transfer during a transition. Group volumes go back to their initial value. After the method returns, apply the desired settings again and call `Music.Play` to start the scene's music. With the PAL test ROM, Mesen measures about 30 ms for the bank containing a WAV of 1,152 BRR bytes and 112 ms for the one containing a WAV of 4,608 BRR bytes, between the call and its return. The compile-time report shows the initial bank and each scene bank separately.

### Music and sound effect volume

After `Audio.Initialize()`, `Music.SetVolume(level)` sets the music voices. `SoundEffects.SetVolume(level)` sets the voice or voices reserved for sound effects. Both groups start at 128. Values are clamped between 0 (mute) and 128 (initial volume). At 64, each channel gets half of its initial amplitude, rounded down. The setting keeps the panning and acts on current and following notes. Playback continues even at zero.

Call these methods when the volume changes. The standard SPC700 driver applies the gain without a per-frame update. The compiler includes the mixer when the ROM uses this API. Direct DSP writes with `Audio.WriteRegister` bypass the mixer.

In the PAL test ROM, Mesen measures about 0.72 ms to lower three music voices, 0.38 ms to mute a sound effect voice and 0.59 ms to restore the three music voices. In a separate trigger test, the same sound effect at full volume costs 0.542 ms with the standard driver. With the mixer, it costs 0.583 ms with the music at 100% and 0.579 ms with the music at 50%, that is about 0.04 ms of overhead per trigger. These measurements include waiting for the SPC700 reply.

### Hardware envelope per note

`Audio.PlayWithEnvelope(path, voice, attack, decay = 0, sustainLevel = 7, sustainRate = 0, pitch = 4096, volume = 80)` starts a WAV. The DSP applies the envelope from the start of the note. The values are hardware indices. An envelope value out of range or a recognized resource of another type returns `false` before anything is triggered.

| Parameter | Range | Effect |
|---|---:|---|
| `attack` | 0–15 | Rise speed. 15 gives the fastest attack. |
| `decay` | 0–7 | Decrease speed after the peak, down to the sustain level. |
| `sustainLevel` | 0–7 | Sustain level, from lowest to highest. |
| `sustainRate` | 0–31 | At zero, the level is held. Above zero it decreases, faster for large indices. |

`Audio.StopVoice(voice)` triggers the hardware release at a fixed speed. The audible duration also depends on the length and the loop of the WAV. The DSP changes the volume on its own. The game can set an attack at each trigger without calling an update method every frame.

Mesen PAL measurement with the standard driver, same voice, same looped WAV, same pitch and same volume: 0.48 ms at trigger for each of the two attacks (`attack = 15`: 10,198 master cycles, `attack = 4`: 10,250), compared with 0.53 ms with `Audio.Play` at fixed gain (11,370 cycles). With the default decay and sustain values, the standard driver sends the attack and the sample in the same command. Triggering needs two exchanges with the SPC700. The other ADSR settings use a third exchange.

### Panning per voice

`Audio.PlayPanned(path, voice, pan, pitch = 4096, volume = 80)` starts the WAV on an explicit voice (0 to 7). Both volumes are applied before the sound starts. `pan` goes from −128 (left) to +128 (right). At the center (0), each channel gets the requested volume. Between the center and an edge, the opposite channel is lowered linearly, rounded to the nearest integer. Values beyond the edges are clamped. The method returns `false` for a recognized resource of another type.

`Audio.SetPan(voice, pan, volume = 80)` adjusts the volumes of a playing voice without restarting the note. `Audio.StopVoice(voice)` sends a key-off to that voice only. Use a voice reserved for sound effects to keep the mix during a song. The next MIDI attack or arbitrated request on the same voice rewrites its volumes. These manual calls do not change the priorities or the requests of `SoundEffects`.

In the PAL test with music playing and two reserved voices, the two calls to `PlayPanned` take 0.78 ms together at the center and 0.87 ms at the left and right edges with the standard driver (16,674 and 18,414 master cycles in Mesen). The measurement includes starting the sounds. A fixed pan needs no extra call while they play.

### Sound effect arbitration

After `Audio.Initialize()`, call `SoundEffects.Request(path, priority = 0, protectFrames = 0, pitch = 4096, volume = 80)` for each requested sound effect, then `SoundEffects.Update()` once at the end of the game logic, including frames without a request. By default, voice 7 plays at most one attack per call to Update. The highest priority wins, and the first request breaks ties. Rejected requests are dropped.

`protectFrames` reserves the voice for that number of following calls to Update. Only a strictly higher priority can interrupt this protection. Zero allows a new sound from the next frame. The protection measures a duration chosen by the game, independently of the length of the WAV. When it expires, the sound continues until it ends or is replaced. `SoundEffects.Stop()` stops all the voices reserved for sound effects and cancels the pending request and the protection. `Music.Stop()` frees the music voices. Direct calls to `Audio.Play` and `Audio.StopVoices` keep immediate hardware control and bypass this arbitration.

To reserve two voices, set `<SnesSoundEffectVoices>2</SnesSoundEffectVoices>` in the project's `PropertyGroup`, or build with `-p:SnesSoundEffectVoices=2`. The game keeps the same calls. DSP voices 7 and 6 can each start one sound per frame. The MIDI sequencer then only uses voices 0 to 5. A chord of seven simultaneous notes triggers a compile error with the path of the MIDI and the frame concerned. The default value is 1. `SoundEffects.VoiceCount` gives the number chosen at compile time.

In two-voice mode, a request takes a free voice first. When both are protected or already assigned in the frame, only a request with a higher priority than the lowest one can replace it. To keep a sound playing for several frames, set `protectFrames`.

Reference measurements in Mesen on the PAL test ROM with the standard audio driver. The durations include the calls to `Request`, the call to `Update` and, when a sound is kept, its trigger on the DSP.

| Work done in one frame | Measured time |
|---|---:|
| One call to `Update` when idle | 0.014 ms |
| One request and one trigger | 0.40 ms |
| Three requests with priorities 1, 3 and 2, one trigger | 0.60 ms |

With music playing, on the PAL sequence "jump + coin, then hit", the measured cost of the sound effect calls alone is 0.028 ms when idle after initialization, 0.82 ms to start both sounds and 0.47 ms to replace the lowest priority one. On the same path in one-voice mode, the measurements are 0.014 ms, 0.53 ms (only the coin starts) and 0.41 ms respectively.

## Music

- `bool Play(string fileName, bool loop)` — Selects the MIDI by its path relative to the project, stops the previous sequence and prepares playback. loop enables looping. Returns true for a recognized sequence and false if the descriptor is of another type.
- `void Stop()` — Stops the active voices of the sequence and puts playback in the stopped state.
- `void Update()` — Sends to the music voices (0 to 6 by default, 0 to 5 with two sound effect voices) the events that are due according to the SPC700 clock. Call after each `WaitForFrame()`. A late call catches up with the elapsed time, but the attacks are sent at the time of this call. The standard driver's hardware counter wraps after 2.56 seconds. For a long pause, stop then restart the music. With a custom `AudioDriver.spc` driver, the sequencer advances by one frame per call.

### MIDI instrument bank

Next to `theme.mid`, the optional file `theme.bank.json` maps MIDI channels to samples. The array contains 1 to 16 objects in channel order, starting at channel 1. Each channel that plays a note must have an entry. `Wave` is the path of the WAV relative to the MIDI's folder, in the project. `Root` is the MIDI note number (0 to 127) that plays the WAV at its original frequency. Without a bank, the sequencer uses the built-in wave. The MIDI channel sets the timbre. The sequencer assigns a hardware voice to each note separately, within a limit of seven simultaneous notes (six with two sound effect voices) for the whole song. MIDI program changes must keep the value 0.

```json
[{"Wave":"instruments/flute.wav","Root":72}]
```

The compiler accepts a WAV loop point in the RIFF `smpl` format (one forward, whole and infinite loop). It adapts the bounds to the DSP frequency and to BRR blocks of 16 samples. The MIDI note-off frees the voice. Synthesis and release settings specific to a music editor stay separate from the PCM data of the WAV.

If the loop keeps no complete BRR block after alignment, the diagnostic gives the WAV file, the two source indices (end included), the source frequency and the length at 32 kHz before alignment. Adjust the bounds to keep at least one block of 16 samples.

## Hardware ownership

Several parts of a game write to the same hardware: the SDK sends the sprite table by DMA, a raster effect runs on an HDMA channel, the game may have its own HDMA table. When two of them take the same channel, the same sprite slots or the same VRAM words, the picture breaks in ways that are hard to trace. The SDK keeps track of who holds what and reports an overlap as soon as it is declared.

### What each SDK operation uses

| Operation | DMA channel | Memory | When it writes |
|---|---|---|---|
| `SnesConsole.WaitForFrame` | 0 | OAM, from the copy at `$0200`–`$041F` of low WRAM | start of each vertical blank |
| `Video.Load…`, `Tilemap`, `VideoScene.Load` | 1 | VRAM, CGRAM | at once: during forced blank |
| [Transfer queue](#transfer-queue), dynamic sprites | 1 | VRAM, CGRAM | vertical blank, right after the sprite table |
| [RasterEffect](#raster-effects) | 7 down to 2, one per effect | its table on the WRAM heap | every line of the picture, once started |
| `Sdd1.Decompress` | 3, from its first call | WRAM | at once |
| `Graphics.ReserveSpriteTiles`, sprite loaders | — | OBJ tiles | at load time |
| `VideoScene` reservations | — | VRAM words, colors | at `Load` |
| `SpriteRange` | — | OAM slots of the copy | when drawing |

### DMA channels

- `int Dma.Reserve(int channel = -1)` reserves a channel for the game's own DMA or HDMA and returns it. With `-1`, it takes the first free channel from 7 down to 2. It returns `-1` when the channel is already held, or when the six channels are taken.
- `void Dma.Release(int channel)` stops a channel of the game and makes it free again.
- `int Dma.OwnerOf(int channel)` returns the holder of a channel: a `HardwareOwner` constant, `None`, `Sdk`, `Sdd1`, `RasterEffect` or `Game`. Channels 0 and 1 always belong to the SDK.
- `Dma.ConfigureHdma` on a free channel makes it the game's, as if the game had reserved it. On a channel held by the SDK, the S-DD1 or an effect, it reports an overlap and writes nothing.
- `Dma.EnableHdma(mask)` only switches the game's channels: a raster effect keeps running when the game calls `EnableHdma(0)`. A bit set for a channel of another holder reports an overlap.

A game that keeps its HDMA tables next to raster effects can therefore call `Dma.ConfigureHdma` and `Dma.EnableHdma` as before: the effects take the channels left free. `Dma.Configure`, `Dma.Transfer` and `Bus` writes to `$4300`–`$437F`, `$420B` or `$420C` are not checked: they stay under the caller's responsibility.

### Sprite slots and video memory

A `SpriteRange` claims its slots when it is created. A range that overlaps another one still draws, but the overlap is reported with its first slot. `range.Release()` hides the slots used by the range and gives them back, for example before a new level creates its own ranges. Declare a range for the slots the game fills by hand with `Ppu.SetSprite` or `SpriteImage.Draw`: the automatic ranges and the manual slots then cannot meet without a report.

`Graphics.ReserveSpriteTiles` and the reservations of a [VideoScene](#video-memory-plan-and-scene-loads) already refuse an overlap and return `-1`. With an explicit base, the overlap is now also reported, with its first OBJ tile, VRAM word or color. An automatic placement that finds no room returns `-1` without a report: it is a lack of room, not an overlap.

### Reading the overlaps

| Member of `Ownership` | Value |
|---|---|
| `int ConflictCount` | Number of overlaps reported since the start or since `ClearConflicts()` |
| `int ConflictResource` | Kind of the last one: a `HardwareResource` constant, `DmaChannel`, `SpriteSlot`, `VramWord`, `SpriteTile` or `Color` |
| `int ConflictIndex` | Its channel, slot, VRAM word, OBJ tile or color |
| `int ConflictHolder` | For a channel, its holder: a `HardwareOwner` constant. `None` for the other resources |
| `void ClearConflicts()` | Forgets the overlaps reported so far |

In Mesen, these values are in the static variables of `SuperNes.Ownership`, named by the [debugging labels](#debugging-in-mesen).

### Diagnostic builds

Set `<SnesDiagnostics>true</SnesDiagnostics>` in the project's `PropertyGroup`, or build with `-p:SnesDiagnostics=true`. The first overlap then stops the ROM on the safety stop: HDMA off, no layer, red screen. In Mesen, the call stack names the game method that declared the overlap, and `Ownership` gives what overlapped. The checks cost the same in both builds; only the stop changes. [Test](../Tests/Graphics/Ownership.cs.txt)

### Cost

Measured in Mesen PAL: `Dma.Reserve` 0.32 ms, `Dma.ConfigureHdma` 0.60 ms, `Dma.EnableHdma` 0.29 ms, `Dma.OwnerOf` 0.20 ms, `Dma.Release` 0.31 ms. Creating a `SpriteRange` costs 1.6 to 1.9 ms whatever its size, and `Release` 1.4 ms: create the ranges at load time. Measured with Bench/Bench.ps1, Mushroom Quest keeps the same time per frame, 4.82 ms on average and 8.72 ms at worst; its code grows by about 900 bytes and its variables by 32 bytes. A game that only loads sprites, such as TheCrossing, takes 89 bytes of code and 16 bytes of variables more.

## Bus

- `int Read8(int address)` — Reads one byte at the given 24-bit address on the console bus. Returns an integer from 0 to 255. Reading a register can acknowledge an event or advance a device.
- `void Write8(int address, int value)` — Writes the low byte of value at the 24-bit address. Use the Registers constants to identify the hardware ports.
- `void WriteTwice(int port, int value)` — Low byte, then high byte, to the same port: the background scroll registers ($210D-$2114) and the Mode 7 matrix ($211B-$2120) latch two writes.
- `void Write16(int address, int value)` — Low byte at address, then high byte at address + 1: VMADDL/VMADDH, VMDATAL/VMDATAH with VMAIN bit 7 set, DMA registers.
- `int Read16(int address)` — Byte at address, then byte at address + 1, each read once, as a value from 0 to 65,535.
- `void SetVramAddress(int wordAddress)` — VMADDL then VMADDH. VRAM is addressed in words of two bytes: byte 0x4000 is word 0x2000. Bit 15 is dropped.

Each call is one 8-bit access per byte, in the order written: the compiler never merges, reorders or repeats them, which matters for registers that react to a read or count writes. When the address is a constant, `Read8` and `Write8` compile to one long access without the bank check that a variable address needs. Measured in Mesen, without the call around it: `Write8` of a constant to a constant address 58 master cycles instead of 368, a variable value 194, `Read8` 276 instead of 450. Mushroom Quest has 480 bytes less code.

Reading VRAM goes through a prefetch latch: writing VMADD loads the word at the new address, each read of RDVRAMH (with VMAIN bit 7 set) returns the latch, reloads it from the current address, then increments the address. After `SetVramAddress(a)`, the first two `Read16(Registers.RDVRAML)` both return word a, the third returns word a + 1. The [test](../Tests/Hardware/BusAccess.cs.txt) traces every access in Mesen and checks addresses, values, order and this latch.

## MemoryView

A window on the bus with a start address, a length and a write permission. Reads outside the window return -1 and writes are refused, instead of reaching the next resource or a register.

```csharp
[RomResource("level.bin")] static int Level() => 0;

var level = new MemoryView(Level(), 300);         // read-only: ROM
var rooms = new byte[64];
level.CopyTo(10, MemoryView.Of(rooms), 0, 64);     // bytes 10 to 73 of the file
int first = level.Read8(0);                        // -1 past the end
```

| Member | Role |
|---|---|
| `MemoryView(int address, int length, bool writable = false)` | Opens a window. Work RAM ($7E0000-$7FFFFF) may be writable and may cross from $7E to $7F. Any other window is read-only, stays in one bank and, in banks $00-$3F and $80-$BF, in the ROM half $8000-$FFFF. An invalid window, such as a register range or a negative length, has a length of 0. |
| `MemoryView.Of(byte[] array)` | A writable window on the elements of an array. |
| `Address`, `Length`, `IsWritable` | Description of the window. |
| `int Read8(int index)`, `int Read16(int index)` | Byte, or little-endian word, at index; -1 outside the window. |
| `bool Write8(int index, int value)` | Writes a byte; false outside the window or on a read-only window. |
| `bool CopyTo(int index, MemoryView target, int targetIndex, int count)` | Copies count bytes, also inside one window: overlapping ranges are copied as through a buffer. False, with nothing copied, when a range leaves its window or the target is read-only. A count of 0 succeeds. |

The window uses the integers of the current profile; it is a class, not a `Span<T>`. Passing views by reference and `Span<T>` would be separate work.

Measured in Mesen PAL on 256 sequential bytes of work RAM: a loop of `Bus.Read8` 14.5 ms, a loop of `MemoryView.Read8` 27.4 ms (the bounds checks double the cost), `CopyTo` 2.3 ms (a 65816 byte loop). `new MemoryView` costs 0.34 ms. For sequential work, copy the bytes into an array once, then read the array. The [test](../Tests/Storage/MemoryView.cs.txt) checks zero bytes, bank ends, overlapping copies both ways, read-only ROM and invalid addresses.

## Dma

- `void Configure(int channel, int mode, int portB, int address, int length)` — Prepares channel 0 to 7. mode contains the bits of the DMAP register (direction, step and transfer pattern). portB is the low byte of the destination or source register on bus B. address is the 24-bit address on bus A. length counts bytes on 16 bits. The hardware value 0 means 65536 bytes.
- `void Transfer(int mask)` — Starts the channels of the mask at once, one bit per channel. `Dma.Transfer(2)` starts channel 1.
- `void ConfigureHdma(int channel, int mode, int portB, int table, int indirectBank)` — Prepares a channel for a per-line transfer. table is the 24-bit address of the HDMA table. indirectBank is the bank number of the data in indirect mode. The table address, its content and the mode must match. A free channel becomes the game's; a channel of the SDK, the S-DD1 or a raster effect is left alone and the overlap is reported.
- `void EnableHdma(int mask)` — Enables the game's HDMA channels of the mask and disables its other ones. A zero mask disables them all. The channels of raster effects and of the S-DD1 keep their state.
- `int Reserve(int channel = -1)`, `void Release(int channel)` and `int OwnerOf(int channel)` reserve, free and identify the channels: see [Hardware ownership](#hardware-ownership).

## Sdd1

- `void Decompress(int source, int wramOffset, int length)` — With the SDD1 profile, decompresses a stream from a LoROM resource address to a WRAM offset (0 to 0x1FFFF). length is the number of output bytes. Uses DMA channel 3 and the chip's C0–CF window. The first call takes channel 3; if a raster effect or the game holds it, the call reports the overlap and decompresses nothing.

## Spc7110

- `void StartBlock(int directory, int index, int offset)` — Selects the chip's data directory (24-bit address), the entry index and the 16-bit start position. Waits until the decompressor is ready. Use an SPC7110 or SPC7110-RTC cartridge and data in the chip's format.
- `int ReadByte()` — Returns the next byte of the decompression stream started by StartBlock.

## Msu1

The MSU-1 adds recorded audio tracks and a large data file to any profile. It exists on modern flash cartridges (FXPak) and in emulators such as Mesen. Its files sit next to the ROM and share its name: `game.msu` for data, `game-1.pcm`, `game-2.pcm`… for tracks (44.1 kHz stereo 16-bit PCM after an 8-byte header "MSU1" + loop sample).

```csharp
if (!Msu1.Detect() || !Msu1.PlayTrack(1, loop: true))
    Music.Play("theme.mid", true);     // no MSU-1 or no track: standard driver
```

| Member | Role |
|---|---|
| `bool Detect()` | Looks for the identifier "S-MSU1" and remembers the answer. Reads nothing else, so the data stream stays untouched. |
| `bool IsPresent` | Answer of the last `Detect`. |
| `bool PlayTrack(int track, bool loop = true, int volume = 255)` | Loads and starts a track. False, without playing, without an MSU-1 or when the track file is missing. |
| `void Stop()`, `void SetVolume(int volume)` | Stops the track; changes its volume from 0 to 255. |
| `bool IsPlaying` | True while a track started by `PlayTrack` plays. A track without loop stops at its end. |
| `void Seek(int offset)` | Moves the data stream to a byte offset of `game.msu`. |
| `int ReadByte()` | Next byte of the stream, or -1 without an MSU-1. |
| `bool Read(byte[] destination, int offset, int count)` | Reads bytes into an array by DMA (channel 1). False when the range leaves the array. |
| `bool ReadToVram(int vramWordAddress, int count)` | Copies an even number of bytes of the stream to VRAM by DMA (channel 1), during forced blank or VBlank. |

Without an MSU-1, every call does nothing and returns false or -1. Call `Seek` before the first read: in Mesen, a read of the data port before any seek leaves the stream unreadable. The [test](../Tests/Hardware/Msu1.cs.txt) runs in Mesen with a looped track, a short track, a missing track and a data file, then without any MSU-1 file. A run on an FXPak remains to be done (see [hardware coverage](HARDWARE-COVERAGE.md)).

## Registers

Each constant is an integer address in bank 00. The names are listed in address order. For a DMA register of channel n, add `n << 4` to the address of channel 0. See the hardware manual for the meaning of each bit and the read and write restrictions. [Hardware coverage and references](HARDWARE-COVERAGE.md)

| Addresses | Successive Registers constants |
|---|---|
| `0x2100` to `0x2104` | `INIDISP`, `OBSEL`, `OAMADDL`, `OAMADDH`, `OAMDATA` |
| `0x2105` to `0x210a` | `BGMODE`, `MOSAIC`, `BG1SC`, `BG2SC`, `BG3SC`, `BG4SC` |
| `0x210b` to `0x2110` | `BG12NBA`, `BG34NBA`, `BG1HOFS`, `BG1VOFS`, `BG2HOFS`, `BG2VOFS` |
| `0x2111` to `0x2114` | `BG3HOFS`, `BG3VOFS`, `BG4HOFS`, `BG4VOFS` |
| `0x2115` to `0x2119` | `VMAIN`, `VMADDL`, `VMADDH`, `VMDATAL`, `VMDATAH` |
| `0x211a` to `0x2120` | `M7SEL`, `M7A`, `M7B`, `M7C`, `M7D`, `M7X`, `M7Y` |
| `0x2121` to `0x2125` | `CGADD`, `CGDATA`, `W12SEL`, `W34SEL`, `WOBJSEL` |
| `0x2126` to `0x212b` | `WH0`, `WH1`, `WH2`, `WH3`, `WBGLOG`, `WOBJLOG` |
| `0x212c` to `0x2133` | `TM`, `TS`, `TMW`, `TSW`, `CGWSEL`, `CGADSUB`, `COLDATA`, `SETINI` |
| `0x2134` to `0x213a` | `MPYL`, `MPYM`, `MPYH`, `SLHV`, `RDOAM`, `RDVRAML`, `RDVRAMH` |
| `0x213b` to `0x213f` | `RDCGRAM`, `OPHCT`, `OPVCT`, `STAT77`, `STAT78` |
| `0x2140` to `0x2143` | `APUIO0`, `APUIO1`, `APUIO2`, `APUIO3` |
| `0x2180` to `0x2183` | `WMDATA`, `WMADDL`, `WMADDM`, `WMADDH` |
| `0x4016` to `0x4017` | `JOYSER0`, `JOYSER1` |
| `0x4200` to `0x4201` | `NMITIMEN`, `WRIO` |
| `0x4202` to `0x4206` | `WRMPYA`, `WRMPYB`, `WRDIVL`, `WRDIVH`, `WRDIVB` |
| `0x4207` to `0x420d` | `HTIMEL`, `HTIMEH`, `VTIMEL`, `VTIMEH`, `MDMAEN`, `HDMAEN`, `MEMSEL` |
| `0x4210` to `0x4215` | `RDNMI`, `TIMEUP`, `HVBJOY`, `RDIO`, `RDDIVL`, `RDDIVH` |
| `0x4216` to `0x421b` | `RDMPYL`, `RDMPYH`, `JOY1L`, `JOY1H`, `JOY2L`, `JOY2H` |
| `0x421c` to `0x421f` | `JOY3L`, `JOY3H`, `JOY4L`, `JOY4H` |
| `0x4300` to `0x4304` | `DMAP0`, `BBAD0`, `A1T0L`, `A1T0H`, `A1B0` |
| `0x4305` to `0x430a` | `DAS0L`, `DAS0H`, `DASB0`, `A2A0L`, `A2A0H`, `NTRL0` |

## Tilemap

BG1 map in mode 1. Instances share BG1 and the same VRAM area. Identifiers follow the order of the drawings in the PNG, from left to right then top to bottom. The first drawing has identifier 1. The value 0 is an empty cell.

| Size | Cells in a 256-pixel wide screen | Size of a 32 × 32 entry hardware page | Sheet capacity in the SDK |
|---|---:|---|---:|
| 8 × 8 pixels | 32 | 256 × 256 pixels | 416 drawings |
| 16 × 16 pixels | 16 | 512 × 512 pixels | 96 drawings |

| Member | Purpose |
|---|---|
| `Tilemap(int tileSize)` | Size of a square tile in pixels, 8 or 16. |
| `bool Load(string png, int screenCount)` | Loads the atlas during blanking and reserves 1 to 16 screens 256 pixels wide. The PNG dimensions must be multiples of the tile size. Returns `false` for an incompatible configuration. |
| `void Draw(byte[,] map)` | Clears the reserved pages and writes the identifiers of the array to VRAM. The index order is `[row, column]`. Each VRAM entry takes two bytes. |
| `void SetTile(int col, int row, int id)` | Writes one cell to VRAM during blanking. Accepts the atlas identifiers, including those above 255 in 8 × 8 mode. |
| `void SetCamera(int pixels)` | Sets the horizontal scroll in pixels during vertical blanking. |
| `void SetCamera(int x, int y)` | Moves BG1 in pixels on both axes. The 224-pixel vertical view stays within the height of the layer. The one-argument overload goes back to the top. |
| `void ShowPage(int page)` | Selects a 256-pixel wide screen, numbered from zero. |
| `bool LoadFont(string png)` | Loads during blanking a font of 96 glyphs of 8 × 8 pixels starting with a transparent space. Returns `false` if the configuration is incompatible. In 16 × 16 mode, the font uses BG2 and limits the map to ten screens. |
| `void WriteText(int column, int row, string text)` | Writes on an 8-pixel character grid up to the right edge of the page. In 16 × 16 mode, BG2 follows the scroll of BG1. |

## EditableTilemap

An editable map keeps its tiles in RAM or attaches a table of changes to a layer in ROM. You can read and change it before it is first shown, while it is shown or while another map occupies BG1.

Calls use tile coordinates in the order `(column, row)`. The first tile of the atlas has identifier 1. With a `byte[,]` array, identifiers are limited to 255. With LDtk, replacements can use the atlas identifiers that the importer kept for the layer.

| Member | Purpose |
|---|---|
| `new EditableTilemap(png, tileSize, cells)` | Uses the given C# array `byte[row, column]` directly. Cells are 8 or 16 pixels wide. The resident map accepts 1 to 32 rows and up to 4096 pixels in width. |
| `new EditableTilemap(layer, capacity)` | Uses an `LdtkLayer` as the source and reserves `capacity` entries in RAM (positive or zero integer). Each entry stands for one distinct cell. |
| `bool SetTile(col, row, id)` | Records the tile identifier, or zero to clear. If the map is shown, also updates the resident cell in VRAM. In that case, call during vertical blanking or forced blanking. Returns `false` for an invalid cell or identifier, or if a new cell exceeds the capacity. |
| `int GetTile(col, row)` | Reads the current identifier, changes included. Returns zero for an empty cell or one out of bounds. |
| `bool Draw()` | During forced blanking, loads the map on BG1 at the origin and shows its current state. Returns `false` if loading fails. |
| `SetCamera(x, y = 0)` | Scrolls the shown map and restores the changes of the incoming strips. Call at the start of vertical blanking or during forced blanking. |

For a C# map, each change writes to the given array. For LDtk, each reserved entry uses 16 bytes, header excluded. Changing a cell again reuses its entry. The search walks through the used entries. Scrolling walks through them when the tile window changes and rewrites those of the newly shown strips. The changes stay available for the lifetime of the map in RAM.

For a collision that depends on an editable cell, read `GetTile(col, row)` or update the collision grid after a successful write. The tags of `LdtkLayer.HasTag` describe the original layer.

Drawing the same instance again with `Draw()` keeps its changes. When the ROM restarts, the game gets its initial data back. Keeping changes between two play sessions needs a save managed by the game.

## ActiveArea

Index of rectangles in world coordinates. An object becomes active as soon as it covers at least one pixel of the window. The right and bottom edges are excluded. A window with a width or height less than or equal to zero is empty.

- `new ActiveArea(capacity)` allocates the arrays in RAM once. The available identifiers go from 0 to `capacity - 1`.
- `Set(id, x, y, width, height)` records or moves a rectangle with positive dimensions. `Remove(id)` removes it. The current selection stays readable until the next call to `SetActiveArea`.
- `SetActiveArea(x, y, width, height)` applies the pending changes and computes the selection for this window, in pixels. A margin around the screen lets objects become active before they appear.
- `ActiveCount` and `GetActiveId(i)` give the active identifiers. Indices go from zero to `ActiveCount - 1`. Their order can change between two queries. Use the identifier to find the object's state.
- `ExitedCount` and `GetExitedId(i)` give the identifiers that were active and have left the selection, including after a removal. Indices go from zero to `ExitedCount - 1`. Each query replaces the list of exits. The game decides when to draw or hide the matching sprites.

Queries reuse the arrays allocated at construction. The SDK keeps four sorted lists, one per rectangle edge. Vertical tracking adds two lists and their two index arrays, that is 16 bytes per identifier of capacity, headers excluded. When an edge changes position, only the neighbors it passes change rank.

Between two overlapping windows of the same size, the SDK follows the edges crossed on both axes. Diagonally, it tests the entries against the final window. After a change of an object's vertical bounds, the next scroll on that axis finds its search positions in the sorted lists again. A new registration, a change of window size or a move to a disjoint window triggers a recalculation of the selection.

Coordinates cover the full range of 32-bit signed integers. If a rectangle or the window goes beyond `int.MaxValue` on one axis, the query walks through the registered identifiers to compare their bounds.

## LDtk import

The compiler reads the `.ldtk` file and the PNG referenced by the tileset during `dotnet build`. The level must be stored inside the LDtk project file. Paths are relative to the C# project and identifiers are case-sensitive.

### LdtkBackground

Composes one or more layers at compile time on a mode 1 BG. The literal key has the form `path.ldtk#level/BG1:LayerA,LayerB`. Choose BG1, BG2 or BG3. The names select the layers. Their order in LDtk sets the stacking. Each layer can use its own tileset. The compiler applies the flips and layer offsets to the painted tiles or those generated by the rules, then assembles their visible pixels within the bounds of the level. PNG transparency is binary. The drawn tiles and layers use 100% opacity.

| Member | Purpose |
|---|---|
| `LdtkBackground(string resource)` | Opens the visual group described by the key. |
| `Width`, `Height` | Size of the level in pixels. |
| `bool Draw()` | Loads graphics, palette and the initial window during forced blanking. Load BG1 first, then the other layers. Enable the layers you want with `Ppu.SetMainScreenLayers`. Returns `false` on a conflict with the terrain or font allocation. |
| `SetCamera(int x, int y = 0)` | Positions this group independently, in pixels. Coordinates are clamped to the level. Edge transfers use DMA channel 1. Call during VBlank, or during forced blanking for a jump of several screens. |

Each BG has a window of 64 × 32 hardware characters of 8 × 8 pixels. Identical patterns in the final result share one graphics entry. The map in ROM uses two reading orders for scrolling, that is four bytes per 8 × 8 cell plus the indices, within the limits of the cartridge. The maximum level size is 8,192 pixels per axis.

| Layer | Distinct characters besides the empty cell | Opaque colors per group | Graphics / map (VRAM addresses in words) |
|---|---:|---:|---|
| BG1 | 511 | 6 palettes of 15 | `$2000` / `$4000` |
| BG2 | 127 | 15 | `$6000` / `$6800` |
| BG3 | 127 | 3 | `$7800` / `$7000` |

On BG1, the compiler assigns a palette to each final 8 × 8 pixel cell. Two tilesets can each use 15 different colors. Where layers overlap, the compiler counts the SNES-format colors still visible in the cell, after applying all the layers. Hidden pixels and transparency use none of the 15 opaque colors. The SDK reserves palettes 1 and 3 to 7 for BG1.

An overflow stops the build with `SNES001`. The diagnostic gives the LDtk file, the level, the background, the names of the group's layers, the 8 × 8 hardware cell and its top-left corner in pixels from the origin of the level. For example, cell `(5,3)` starts at pixel `(40,24)`, even for a 16 × 16 LDtk layer. The message gives the number of visible colors and the limit. To fix the cell, reduce the number of colors visible there or change the overlap.

The compiler also checks the limits of the whole group. On BG1, it reports the cell it cannot fit into the six available palettes. On BG2 and BG3, the group shares one palette of 15 or 3 opaque colors respectively. The diagnostic locates the cell that pushes the total over the limit, walking from left to right and top to bottom.

A hardware layer shows one group at a time. Colors and characters are budgets shared by all the layers of the group. Tags and tile identifiers stay available on the source layer with `LdtkLayer`, within the limits of that import.

### LdtkIntGrid

For `TagGrid`, `Tiles` layers provide the painted tiles and `IntGrid` or `AutoLayer` layers provide the tiles generated by the LDtk rules. The limit is 1,024 cells per axis. The compiler reports any requested tag that is missing from the selected tilesets. A tag such as `PassThrough` acts as a filter during import. The game chooses on which axes and in which direction it queries the grid.

`new LdtkIntGrid("path.ldtk#level/TagGrid:Terrain,Deco:Solid,PassThrough")` opens a binary grid prepared at compile time. A cell is 1 if the top tile of at least one of the selected layers has one of the requested tags. The other cells are 0. The layers must share the same dimensions and the same cell size, with a zero offset. This grid can be passed directly to `CollisionGrid`.

`new LdtkIntGrid("path.ldtk#level/IntGrid:Layer")` opens the integer values of an IntGrid layer, even without a tileset. `Rows` and `Columns` give the grid dimensions. `CellSize` gives the side of a cell in pixels (zero if the metadata is missing). `GetValue(row, column)` reads the LDtk value of the cell in ROM and returns zero for an empty cell or one out of bounds. Values from 0 to 255 use one byte per cell. Beyond that, the grid uses two bytes per cell, up to 65,535. Coordinates are local to the layer.

### LdtkLayer

Imports a hand-painted **Tiles** layer (`gridTiles`) or the result of the rules of an **IntGrid** or **AutoLayer** layer tied to a tileset (`autoLayerTiles`). LDtk applies the rules when the project is saved. The compiler uses the resulting tiles, including their horizontal and vertical flips. An IntGrid cell whose rules produce no tile stays empty for `GetTile` and `HasTag`.

The grid accepts 8 or 16 pixel tiles and an atlas without margin or spacing. The scenery can reach 8,192 pixels on each axis, within the capacity of the cartridge. Tiles must be aligned on the grid with their opacity set to 100%. Where tiles overlap, the top tile must cover all the visible pixels of the lower tiles after flipping. The SDK reads its identifier and its tags. Diagnostics locate cells in pixels from the origin of the layer.

The compiler extracts from the PNG the tiles placed in the layer after the rules are applied and overlaps are resolved. BG1 can load 96 distinct tiles in 16 × 16 or 416 in 8 × 8, with a shared palette of 15 opaque colors and one transparent color. Repeats and flips reuse the same VRAM slot. The other cells of the PNG use neither a slot nor a color for this layer. The source PNG can contain up to 16,777,216 pixels.

| Member | Purpose |
|---|---|
| `LdtkLayer(string resource)` | Opens a layer with the key `path.ldtk#level/layer`. |
| `Rows`, `Columns`, `TileSize` | Number of rows and columns in tiles, then the side of a tile in pixels. |
| `Map` | `Tilemap` instance tied to the layer. |
| `bool Draw()` | Loads the graphics used by this layer and initializes BG1 during forced blanking. Returns `true` if loading succeeds. |
| `Map.SetCamera(x, y)` | Positions the 256 × 224 pixel view in the world. Coordinates are in pixels. Call at the start of VBlank for scrolling, or during forced blanking for a teleport. The `SetCamera(x)` overload uses `y = 0`. |
| `int GetTile(int row, int column)` | Returns the tile number in the LDtk tileset, plus 1. An empty cell or one out of bounds returns 0. The grid in ROM uses one byte per cell up to 255 distinct tiles, then two bytes. |
| `Map.SetTile(col, row, id)` | Reuses a tile loaded by the layer with the same identifier as `GetTile`. The value 0 clears the cell. An identifier missing from the layer is ignored. Collisions keep reading the level data in ROM. |
| `bool HasTag(int row, int column, string tag)` | Tells whether the tile has the enum value `tag`. Returns `false` for an unknown tag or an empty or out-of-bounds cell. |

Row and column indices start at zero. Tags come from the local enum tied to the tileset in **Enum for tile marking**. The associations are stored in ROM per tileset tile. A tile can have several tags.

A layer of 32 rows or fewer and at most 4,096 pixels wide stays resident in VRAM. Beyond this width, the SDK loads the incoming columns. Beyond 32 rows, it keeps a circular window in VRAM on both axes. When the camera crosses a tile boundary, only the cells that enter the view are transferred. A diagonal move transfers the corners only once. A move of several screens reloads the destination view. For a big jump, enable forced blanking before the call, then show the scenery again at the next VBlank.

For a tall map, the compiler prepares the BG1 entries in ROM by rows and by columns (four bytes per cell in total for these two copies, in addition to the logical grid and the indices). The SDK uses DMA channel 1. `Map.SetTile` keeps the visual changes when the camera goes back and forth. The changed rows and columns are copied to RAM on the first write, with two bytes per entry and a four-byte index per row or column. A layer that only scrolls by columns reserves only the index and the column copies. Calling `Draw()` again during forced blanking restores the original terrain and reuses this memory. `GetTile` and `HasTag` always read the LDtk level in ROM. `Map.LoadFont` returns `false` in this loading mode.

### Tiled maps

`TiledLayer` opens one tile layer of a [Tiled](https://www.mapeditor.org/) map saved as JSON: `new TiledLayer("Levels/room.tmj#Ground")`. The compiler converts it at build time into the same ROM data as an LDtk layer, so `Rows`, `Columns`, `TileSize`, `GetTile`, `HasTag`, `Draw` and `Map` behave like those of `LdtkLayer`, with the same limits on tiles and colors.

The imported subset:

- a finite orthogonal map (`.tmj`), with square tiles of 8 or 16 pixels;
- a top-level tile layer named after `#`, the size of the map, without offset and fully opaque;
- layer data as CSV or uncompressed Base64;
- one tileset per layer, embedded in the map and built on one PNG, without margin or spacing;
- horizontal and vertical flips.

`GetTile` returns the tile number in that tileset plus 1, as for LDtk. A tile's tags are its class (`type` before Tiled 1.9) and each bool property set to true: a tile of class `PassThrough` with a property `Solid = true` answers `HasTag(row, column, "PassThrough")` and `HasTag(row, column, "Solid")`.

Everything else stops the build with its reason: `.tmx` files, infinite, isometric or hexagonal maps, rotated tiles (diagonal flip; the Super NES flips tiles but does not rotate them), external tilesets (`.tsj`, `.tsx`), image collection tilesets, compressed data, several tilesets in one layer, and object or group layers. The [test](../Tests/LDtk/Tiled.cs.txt) builds the same room in LDtk, in Tiled (CSV and Base64) and as a C# table, and checks the tiles, tags, dimensions and the drawn VRAM.

### LdtkEntities

The collection groups the instances of all the **Entities** layers of a level, in import order. Coordinates are the pivot in pixels from the origin of the level, layer offset included. Indices start at zero.

| Member | Result |
|---|---|
| `LdtkEntities(string level)` | Opens the collection of the level with the key `path.ldtk#level`. |
| `int Count` | Total number of instances. |
| `Get(string identifier)` | First instance of the named definition, or `null`. |
| `GetAll(string identifier)` | New `LdtkEntity[]` array of the instances of the named definition, empty if none match. |
| `GetAll()` | New `LdtkEntity[]` array of all the instances, empty if the level contains none. |
| `GetAt(int index)` | Instance at the given index, or `null` out of bounds. |
| `Find(string identifier, int startIndex = 0)` | Index of the first match from `startIndex` inclusive, or −1. |
| `GetX(int index)`, `GetY(int index)` | Pivot coordinate read from ROM, or 0 out of bounds. |
| `GetPosition(string identifier, int fallbackX = 0, int fallbackY = 0)` | `LdtkPosition` object holding `X` and `Y` of the first match, or the fallback coordinates. |
| `Resolve(LdtkEntityRef reference)` | Instance referenced in this collection, or `null` if the reference is null or the target is missing. |

Each call to `GetAll` allocates the returned array and objects in WRAM. Reads by index with `Find`, `GetX` and `GetY` access the placements in ROM directly.

### LdtkEntity

The public fields `X` and `Y` hold the pivot coordinates in pixels. The accessors identify custom fields by their exact name (`name`). The optional `index` parameter is −1 for a scalar field and starts at zero for an array element. For a missing field, a null value, an incompatible type or an invalid index, the methods that accept `fallback` return that value. The other object accessors return `null`.

| LDtk type | Signature | Value |
|---|---|---|
| Integer | `int GetInt(string name, int fallback = 0, int index = -1)` | 32-bit signed integer. |
| Boolean | `bool GetBool(string name, bool fallback = false, int index = -1)` | Boolean. |
| Float | `int GetFloatBits(string name, int fallback = 0, int index = -1)` | IEEE 754 single precision bits. |
| Float | `int GetFixed16(string name, int fallback = 0, int index = -1)` | Q16.16 signed fixed point. Returns the fallback on overflow. |
| String, Multilines | `string GetString(string name, string fallback = null, int index = -1)` | UTF-8 text that keeps the line breaks. |
| Color | `int GetColor(string name, int fallback = 0, int index = -1)` | RGB integer in the `0xRRGGBB` format. |
| Enum | `string GetEnum(string name, string fallback = null, int index = -1)` | Identifier of the value. |
| File path | `string GetFilePath(string name, string fallback = null, int index = -1)` | Path saved in LDtk. |
| Point | `LdtkPoint GetPoint(string name, int index = -1)` | `X`, `Y` in grid cells. |
| Tile | `LdtkTile GetTile(string name, int index = -1)` | `TilesetUid` and rectangle `X`, `Y`, `Width`, `Height` in pixels in the tileset. |
| Entity ref | `LdtkEntityRef GetEntityRef(string name, int index = -1)` | Identifiers `EntityIid`, `LayerIid`, `LevelIid`, `WorldIid`. |
| Array | `int GetArrayLength(string name)` | Number of elements, null values included. Returns 0 for a scalar or missing field. |

## Resources

PNGs are referenced by their path relative to the project. A PNG at the root or directly in `Resources` can also be reached by its file name.

The compiler reads the `Resources`, `Assembly`, `Programs` and `Cartridges` folders, and the optional `AudioDriver.spc` and `ChipData.bin` files at the root of the game.

| Project file | Preparation and use |
|---|---|
| `Resources/*.png` | Non-interlaced PNG, 8-bit RGB/RGBA or indexed. Width and height multiples of 8, at most 65,536 pixels. Uses binary transparency and up to 15 opaque colors after conversion to 15-bit color. A PNG at the root of the game is also accepted. |
| `Resources/*.txt` | Up to 32 lines of 32 printable ASCII characters. Produces a `.map` file with the same name, a 2,048-byte map. Load the font tiles separately, in ASCII order starting from the space, and configure the background layer to show the map. |
| `Resources/*.bin` | Raw data from 1 to 32,768 bytes inclusive. Beyond that, the diagnostic gives the file, its size in bytes, the limit per ROM resource and the exact overflow. Get their address with `[RomResource(fileName)]` and read them with `Bus.Read8`, or transfer them by DMA. |
| `*.wav` | 16-bit mono PCM WAV at 22,050, 32,000 or 44,100 Hz. The compiler resamples 22,050 and 44,100 Hz sources to 32,000 Hz before BRR encoding. WAVs directly under `Audio/` keep their indices from 1 in ordinal name order. WAVs in other folders are included when referenced and reached by path. Instrument 0 is reserved for the built-in wave. Everything must fit in audio RAM. |
| `*.mid`, `*.midi` | MIDI 0 or 1 in ticks per quarter note. Export the notes and the tempo with program 0, at most seven simultaneous notes (six with two sound effect voices) and explicit note ends. The compiler converts the durations for the chosen region. |

## Packed files

`Packed` keeps a file compressed in the ROM and expands it into a `byte[]` in WRAM when the game needs it: level descriptions, text, data tables, tiles to modify before sending them to VRAM. For data that goes straight to VRAM, such as tiles or a tilemap saved as a `.bin` of VRAM words, use [`Video.LoadPackedVram`](#video), which needs no array.

```csharp
var room = new byte[Packed.Size("Levels/room2.bin")];
Packed.Unpack("Levels/room2.bin", room);
```

| Call | Result |
|---|---|
| `int Size(string fileName)` | Size of the file once expanded, read from the ROM. |
| `int Unpack(string fileName, byte[] destination, int offset = 0)` | Writes the whole file into the array from `offset` and returns its size, or returns 0 without writing anything when the file does not fit. |

Write the file name directly in the call: the compiler compresses the file at build time and reports an error for a name kept in a variable. A PNG gives its 4bpp tiles, as `Graphics.LoadBackground` loads them; any other file gives its bytes, from 1 to 65,535. Keep the file outside `Resources`, where every `.bin` file is also stored uncompressed. The build prints the size of the file and the size it takes in the ROM.

The compiler uses an LZ format: each token is either a run of 1 to 128 bytes stored as they are, or a copy of 3 to 130 bytes already written to the array, up to 65,535 bytes back. The file is cut into 8,192-byte chunks, so that each compressed chunk fits in one ROM bank, but copies can reach into earlier chunks. The 65816 routine copies the stored runs by words and the repeated runs with the `MVN` instruction. It uses $0C to $1F of the SDK direct page and takes about 190 bytes, plus 180 bytes for the C# methods, only in games that call `Packed`.

Measured in Mesen PAL, during forced blank:

| File | Raw → in ROM | `Unpack` |
|---|---|---|
| Test file: a tilemap, random bytes, zeros, text, a repeated pattern and a far copy | 28,549 → 7,662 bytes (27 %) | 114 ms |
| Mushroom Quest terrain tiles (`terrain_tileSheet.png`) | 10,752 → 3,985 bytes (37 %) | 67 ms |

The time grows with the number of tokens more than with the size: files with long repeats expand faster. Unpack during a transition, not during play. The work space is the destination array; the routine needs no buffer. [Test](../Tests/Graphics/Unpack.cs.txt)

## Attributes

These two attributes describe a method to the ROM compiler. Their argument is a string literal.

| Declaration | Effect in the ROM |
|---|---|
| `[RomResource(string fileName)]` on a parameterless `static int` method | A call gives the address of the resource on the bus. The name is available in the read-only `FileName` property of `RomResourceAttribute`. |
| `[Routine65816(string symbol)]` on a parameterless `static void` method | A call runs the assembly routine with this symbol. The read-only `Symbol` property belongs to `Routine65816Attribute`. |

PNG resources generate the `.tiles` (tiles) and `.pal` (palette) suffixes.

The `Assembly/*.asm` files are linked with the 65816 code. A routine called through the attribute enters and leaves with A, X and Y in 16 bits, DBR and direct page at zero, and returns with RTS. An interrupt handler must preserve the registers and return with RTI. Programs for another processor go under `Programs/*.asm` and are assembled separately with Asar. [Interrupts and video modes](../Examples/VideoModes) · [Super FX program](../Tests/Hardware/SuperFXCartridge)

## Compilation

The compiler recognizes common sequences of operations on `int` values and directly generates the 65C816 instructions to copy, add, subtract or compare them. It can also read or write the field of a simple property directly. An accessor that runs extra code keeps that behavior. Calculations and comparisons keep their 32-bit precision.

When a condition tests whether an integer field is zero, the compiler can test its two 16-bit words directly. Likewise, a value read from a 32-bit integer array can be used directly in an assignment or a comparison. Both cases avoid a round trip through the stack. The array read keeps its reference and index checks.

For a recognized increment or decrement of a field, the compiler rewrites the high word only on carry or borrow. For example, going from 65,535 to 65,536 changes both words, while going from 10 to 11 only changes the low word.

For conversions between pixels and cells, the compiler uses shifts or masks in the common cases of multiplication, division or remainder by 8 or 16. These optimizations also apply when the cell size is only known at run time.

The compiler keeps C# values on the console's stack while it computes. A last pass removes the trips through the stack that are not needed: a value pushed then pulled a few instructions later is read directly from where it comes from, a local variable, a constant, a register or an object field. Labels are kept only where a branch arrives, so the pass also works across array and reference checks. The result, the registers and the flags that the following code reads stay the same. On the bench (`Run.cmd bench`), this pass saves 30% of the time on a loop over a `byte` array, 22% on calls to a static method, 25% on 32 sprite writes. In Mushroom Quest, the average time per frame goes from 6.51 to 5.65 ms and the code from 99,114 to 92,019 bytes.

The second translation also uses the label positions of the first one: a conditional jump to a nearby label becomes a short branch. Direct page addresses $28 to $FF hold the variables of the methods closest to `Main`, which stay active during the whole frame loop; a direct page access is one byte shorter. While it translates an expression, the compiler keeps the last constants and variables read aside instead of pushing them on the stack: an assignment or a call argument copies them directly to their destination. A local variable is cleared on entry only if a path can read it before writing it. A `bool`, `byte` or `ushort` variable always has a zero high word, so tests and comparisons on it read only the low word.

In the game's `.csproj` file, the following properties go in `<PropertyGroup>`. The NuGet package adds the target that builds the ROM after the C# compilation by itself.

| Property | Default value | Use |
|---|---|---|
| `SnesTitle` | `SNESCS` | ASCII title in the header, up to 21 characters. The output file name follows the project's assembly name. |
| `SnesRegion` | `NTSC` | Choose `PAL` or `NTSC`. A movement expressed in pixels per frame depends on the console's frame rate. |
| `SnesCartridge` | `Standard` | Chooses the cartridge profile. The list gives the memory maps, the coprocessors and the operations actually tested for each one. [Profiles and hardware coverage](HARDWARE-COVERAGE.md) |
| `SnesCode` | Automatic selection | `MultiBank` forces the code to be placed over several banks. A single method must fit in 32 KB. |

### Structs

A `struct` declared in the game is a value: assigning it, passing it to a method or returning it copies its fields, and no memory is allocated on the heap.

```csharp
struct Position
{
    public int X, Y;
    public Position(int x, int y) { X = x; Y = y; }
    public void Move(int dx, int dy) { X += dx; Y += dy; }
}

var start = new Position(16, 32);
var current = start;      // a copy: start keeps 16, 32
current.Move(4, 0);
```

A struct can hold `int`, `bool`, `byte`, `ushort`, references (arrays, objects, strings) and other structs, up to 16 values in all. It can be a local variable, a parameter, a return value, a static field, a field of a class or an element of an array. Constructors, methods, properties and operators such as `+` or `==` work as in C#. `ref` and `out` parameters, interfaces, conversions to `object` and two-dimensional arrays of structs are not available.

```csharp
var enemies = new Position[8];     // 8 positions cleared to zero, 68 bytes of heap
enemies[2].X += 3;                 // changes the element in the array
var copy = enemies[2];             // a copy of the element
```

The compiler flattens the struct: each field takes the place of a separate `int` variable, in the frame of the method, in the static fields or inside the object. A field of a local or static struct is read and written like a variable. Measured in Mesen PAL, 100 additions to the two fields of a local struct take 3.73 ms, against 3.46 ms for two static `int` variables and 9.51 ms for the two fields of an object. A copy of a two-field struct takes 0.024 ms. 100 `new Position(i, y)` take 8.26 ms, against 13.34 ms for 100 objects, which also use up 800 bytes of heap. A call to a method of the struct, such as `Move`, passes the address of the struct and costs about as much as a method of an object. In an array, the elements follow each other, so an array of 10 two-field structs takes 84 bytes, against 44 bytes for an array of references plus 80 bytes for 10 objects. 100 additions to the two fields of an element take 5.84 ms, against 7.81 ms for an array of objects and 7.30 ms for two `int` arrays: the address of the element is computed once and kept for the fields that follow, as long as the array and index variables do not change. Reading or writing a whole element takes 0.046 ms. Games without a `struct` keep exactly the same code.

### Generic classes

A class declared with type parameters, such as `FixedList<T>` or a `Pool<T>` written in the game, is compiled once for each type used with it: `Pool<Shot>` and `Pool<Enemy>` become two separate classes, with no conversion to `object`. A generic class must derive directly from `object`; generic methods, generic structs and generic interfaces are not available.

### Writing fast code

The way a line is written changes its cost on the 65C816 more than on a PC. Measured in Mesen PAL, 100 loop iterations, loop cost removed:

| Code | Cost | Faster version | Cost |
|---|---:|---|---:|
| `mover.X += mover.Speed;` with object fields | 6.1 ms | `x += speed;` with local variables, written back once after the loop | 1.0 ms |
| `bool ok = i > 10 && i < 50; if (ok) …` | 3.4 ms | `if (i > 10 && i < 50) …` | 1.5 ms |
| `total += i;` with `byte` or `ushort` | 2.6 / 2.3 ms | the same with `int` | 1.0 ms |
| `i * 8 + i / 4` | 8.2 ms | `(i << 3) + (i >> 2)` costs the same | 8.2 ms |

- **Copy object fields into local variables** before a loop or a long calculation, then write them back once. Static fields cost almost as little as locals (1.2 ms in the same test).
- **Write the condition in the `if`.** A `bool` variable makes the compiler build the value 0 or 1, then test it again.
- **Keep `int`.** Every variable takes four bytes whatever its type, and C# turns `byte` and `ushort` arithmetic into `int` and cuts the result back at each write. `short` is not available (`SNES012`). Use `byte[]` to save memory in large tables.
- **Keep multiplications, divisions and shifts out of the code that runs every frame.** They cost about eight times an addition, and a shift is not faster than a multiplication by a power of two. Compute the value once and keep it, or add a step at each frame instead of multiplying.

To find the methods worth rewriting, measure before changing anything. From a clone of the SnesCS repository, `.\Bench\Profile.ps1 -Game <game folder>` plays the game by itself in Mesen and lists the methods that take the most time.

### Choosing between Standard and FastROM

`Standard` is the default LoROM profile. Use it if the read speed supported by the cartridge is unknown. The optional `LoROM-FastROM` profile suits emulators that reproduce FastROM accesses, such as Mesen, and physical cartridges whose maker confirms FastROM support for the model used.

To try FastROM for one build, from the game's folder:

```sh
dotnet build -p:SnesCartridge=LoROM-FastROM
```

To keep this choice, add the property to the project's `<PropertyGroup>`:

```xml
<SnesCartridge>LoROM-FastROM</SnesCartridge>
```

Remove the property or set it to `Standard` to go back to the default setting. To compare the two ROMs, copy the first one under another name before building the second: the output keeps the same name.

The choice is made at compile time and applies to the whole game. The compiler fills in the fast LoROM header and generates the startup code that enables `MEMSEL` and moves execution to the fast mirror of the ROM. Processor reads in this area take less time. The gain depends on the share of these reads in the work of each frame. RAM and sprite display limits keep their usual characteristics.

### Compilation errors

When your code uses a C# construct that the Super NES cannot run, for example `System.Console.WriteLine` or a `float`, the error gives the file and the line:

```text
Enemy.cs(9,13): error SNES010: .NET function not available on the Super NES: Console.WriteLine (Enemy.Update, IL_0019, call)
```

VS Code, Rider and Visual Studio underline the line and open the file when you click. The end of the message, in parentheses, gives the method and the position of the instruction in the compiled code. Each family of errors has its own code:

| Code | Cause | Usual fix |
| --- | --- | --- |
| `SNES010` | .NET function: `Console`, `Math`, `File`… | SDK tools, or a calculation written with an `if` |
| `SNES011` | `float`, `double`, `decimal`, `long`, `ulong` | `int`, and [Subpixel](#subpixel) for fine movement |
| `SNES012` | Type not available: `List<T>`, `Random`, `char`, two-dimensional array of structs, interface… | [FixedList](#fixedlist) or fixed-size array, [GameRandom](#gamerandom), class, `virtual` method |
| `SNES013` | Lambda, `Func`, `Action`, event | Direct method call |
| `SNES014` | `try`, `catch`, `finally`, `using` | Check error cases with `if` |
| `SNES015` | Method that calls itself | `for` or `while` loop |
| `SNES016` | Text built during play: `+`, `$"…"`, `ToString()` | Fixed text, then `WriteNumber` ([Number display](#number-display)) |
| `SNES017` | Other C# operation not translated | Split the line into simpler steps |
| `SNES018` | `Main` with parameters or a return value | `static void Main()` |
| `SNES002` | Other rejected construct | Read the message |

The SnesCS extension for VS Code explains each of these codes when you hover over the underlined line, and with the "Why this error?" quick action.

To find the line, the SnesCS compiler reads the game's debug symbols. They are produced by default in the Debug configuration. If the project turns them off with `<DebugSymbols>false</DebugSymbols>`, the `SNES001` error only gives the method and the position in the compiled code. This setting can produce slightly more compact code: with symbols, the C# compiler keeps some local variables it would otherwise remove.

Other errors, such as a missing or oversized resource, are still reported as `SNES001` on the game's `.csproj` file.

## Memory

One- and two-dimensional arrays of `byte`, `ushort` and `int` use 1, 2 and 4 bytes per element respectively. A rectangular array adds eight bytes of metadata. Indices start at zero. `GetLength(dimension)` returns the length of the given dimension and `Length` the total number of elements. Numeric elements are initialized to zero when there is no initializer.

After each successful build, the compiler writes `snes-budget.json` in the project's intermediate folder, for example `obj/Debug/net10.0/`. All sizes are in bytes:

| Field | Content |
| --- | --- |
| `rom.used`, `rom.size`, `rom.limit` | Bytes used in the cartridge, size of the produced ROM, maximum size of the cartridge profile |
| `rom.parts` | Breakdown of `rom.used`: `code`, `graphics`, `levels` (LDtk), `audio`, `text`, `other` |
| `variables` | Static fields, parameters and local variables in low WRAM, and their limit |
| `stack` | Hardware stack of the deepest call chain from `Main`, and its limit |
| `audio` | Audio RAM of the fullest bank out of 65,536 bytes, and number of banks. Missing without an audio driver |

The compiler also writes `snes-code.json` in the same folder. It lists each translated method, the bytes of its code and the bytes of its static variables (parameters and locals), largest code first. Use it to find the methods to simplify when the code takes too much ROM.

Two methods that are never running at the same time share the same bytes for their parameters and locals. The compiler translates the game twice: the first pass finds which methods call which, the second places each method's variables just above those of all its callers. The `variables` figure is therefore the deepest chain of calls, plus the static fields, and not the sum of all the methods. In Mushroom Quest it falls from 3,068 to 736 bytes, direct page included.

The object heap and video memory depend on what the game loads during play: the report does not measure them. The SnesCS extension for VS Code shows this report as gauges.

Objects and arrays are allocated on the WRAM heap from `$7E2000`, without a garbage collector. A capacity overflow or an out-of-range index triggers the runtime's safety stop. The OAM copy takes addresses `$0200` to `$041F` of low WRAM. The DMA channels used by the SDK are 0 for OAM, 1 for video and the transfer queue, 3 for S-DD1, and 7 down to 2 for [raster effects](#raster-effects): see [Hardware ownership](#hardware-ownership). [Supported C# and compilation errors](#compilation-errors)

### Debugging in Mesen

Each build also writes the debugger labels next to the ROM, for example `bin/Debug/net10.0/Game.mlb` beside `Game.sfc`. Mesen 2 loads this file with the ROM. Its disassembly then shows `Player_Update` instead of an address, a breakpoint can be set on a method by its name, and the memory viewer and the watch list show the variables by name. The ROM itself does not change: it is identical byte for byte with or without the file.

| Label | Memory | Example |
| --- | --- | --- |
| Each translated method, over all its bytes | PRG ROM | `Player_Update`, `Player_Update+12` inside it |
| SDK native routines | PRG ROM | `frame`, `frame_transfers`, `set_packed_sprite` |
| Static fields | Low WRAM | `Game_score` |
| Parameters and locals of a method | Low WRAM | `Game_Add_amount`, `Game_Add_total` |
| OAM copy and transfer queue | Low WRAM | `SuperNes_OamCopy`, `SuperNes_Video_TransferQueue` |

Mesen only accepts letters, digits and `_` in a label: the dots of the C# name become `_`, and the comment of each label keeps the exact C# name. A constructor becomes `Player__ctor`. Locals take their names from the PDB of the debug build. Without symbols, they are called `local0`, `local1` and so on.

Two methods that never run at the same time share the addresses of their variables (see [Memory](#memory)). Such an address takes a neutral label, for example `frame_0030`, and its comment lists every variable that uses it, such as `Player.StartAt.start` and `Coins.Place.locations`. In Mushroom Quest, 130 of the 182 low WRAM labels name a single variable or buffer.

Mesen reloads the file at each ROM load while the automatic loading of MLB files stays enabled in the integration settings of its debugger (`AutoLoadMlbFiles` in Mesen's `settings.json`). When the reset of labels on import is enabled as well (`ResetLabelsOnImport`), labels added by hand in Mesen for this ROM are replaced at each load. Writing the file takes about 25 ms in a Mushroom Quest build (50 KB, 492 labels). [Test](../Tests/Debugger/MesenLabels.cs.txt)
