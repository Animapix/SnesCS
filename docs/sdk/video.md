# Video

[SDK reference](../SDK.md) · Sprites, backgrounds, palettes, PPU, color math, raster effects and tilemaps.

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
- `PoseSheet? Graphics.LoadPoseBlock(string fileName, int frameSize, string? sharedPalette = null)` loads a PNG of square poses into a block that holds one pose at a time, for an animated sprite: see [animated sprites with LoadPoseBlock](#animated-sprites-with-loadposeblock).
- `SpriteImage? Graphics.LoadSheet(string fileName, int frameSize, string sharedPalette)` loads a sheet whose colors belong to a palette shared with other sheets: see [shared palettes with LoadSheet](#shared-palettes-with-loadsheet).
- `PoseSheet? Graphics.LoadPoses(string fileName, int poseWidth, int poseHeight, int spriteSize, string? sharedPalette = null)` loads a PNG of poses made of several sprites and keeps every pose in VRAM: see [poses of several sprites with LoadPoses](#poses-of-several-sprites-with-loadposes).
- Both methods look for free rows among the 32 rows of 16 OBJ tiles. Each successful load also reserves one of the eight OBJ palettes. They return `null` if the size is incompatible or if the available resources are not enough. Load each image once, then share its reference.
- `int Graphics.ReserveSpriteTiles(int count, int alignment = 1, int firstTile = -1)` reserves a range of 8 × 8 pixel OBJ tiles. The return value is the number of the first tile, from 0 to 511. With the SDK's VRAM layout, multiply this number by 16 to get the word address to pass to `Video.LoadVram`.
- `count` accepts 1 to 512 tiles. `alignment` is a power of two between 1 and 512, in tiles. By default, the SDK picks the first free range that respects this alignment. Pass `firstTile` to force a location. A conflict, an invalid value or a lack of room returns `-1` and keeps the existing reservations.
- Make the reservations at load time, then reuse the number you got for each drawing. The reservation lasts until the next video scene load, the release of the active scene or the ROM restart. It only covers OBJ pattern memory. Pixel transfers, palette choice and OAM slots stay independent. Direct VRAM writes use the addresses given by the program.
- `SpriteImage.FrameCount` gives the number of frames, in the reading order of the PNG.
- `SpriteImage? image.Frame(int frame)` returns an image of one frame of the sheet, on the same OBJ tiles and palette: nothing goes to VRAM and the tile and attributes of the frame are computed once. Create it at load time, then draw it with `range.TryDraw(coin, x, y)` or `coin.Draw(slot, x, y)`, such as a coin icon in a HUD or many coins in the same pose. It returns null for an invalid frame.
- `image.Draw(slot, x, y)` places the first frame. `image.Draw(slot, x, y, frame, flipX, flipY)` selects the frame and allows a horizontal or vertical flip. Both booleans are optional. Coordinates are in screen pixels, the OBJ priority is 3 and an out-of-range frame index is ignored. Drawing updates the buffered sprite table without transferring the PNG again. `image.Draw(slot, x, y, frame, palette, flipX, flipY)` draws with another sprite palette for this draw only.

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

In Mesen 2, open the ROM then load [SpriteLoad.lua](../../Tools/Mesen/SpriteLoad.lua) in the script window of the debugger. The monitor works on an already built ROM. The whole measurement happens in the emulator. The SDK reserves neither CPU time nor WRAM on the console for this diagnostic.

| Indicator | Meaning |
| --- | --- |
| `OAM` | Estimated number of prepared slots out of 128, derived from the displayed hardware OAM. The SDK's parking positions are excluded if they stay off screen. `in range` counts the slots that take part in at least one line. |
| `OBJ …/32 @Y` | Maximum number of candidate objects on one line and first Y coordinate where this maximum is reached. A transparent object counts too. |
| `8px …/34 @Y` | Maximum demand in eight-pixel slivers, before the selection of the 32 objects. A 32-pixel wide sprite entirely on screen needs four slivers per covered line. |
| `Range` and `Time` | Overflow flags observed in the emulated PPU. A value of 1 reports an overflow of the number of objects or of the number of slivers respectively. If the PPU already drops objects, the theoretical demand can exceed 34 while `Time` stays at 0. |
| `No SDK update` | Total number of frames shown without the usual OAM transfer of `WaitForFrame`, after the first observed transfer. A still picture refreshed normally counts as an update. A CPU budget overrun and a deliberate pause can both produce a frame without a transfer. |

The estimates use the OAM coordinates, the sizes actually configured and the display height of 224 or 239 lines. They take into account vertical wrapping, horizontal edges and the hardware case of X = −256. The analysis assumes a stable OAM and size during the visible part of the frame. It is suspended in OBJ interlace. The timing counter follows specifically the SDK's 544-byte transfer on DMA channel 0 and suspends tracking during loading screens in forced black. Restarting the script resets the counter.

### Animation clips

`new AnimationClip(firstFrame, frameCount, unitsPerFrame)` defines a loop over consecutive frames of a sheet. Each instance keeps its own progress. Create the clip at load time and use its `Frame` property as the frame index for drawing.

- `Advance()` consumes one unit. One call per frame gives a duration in frames per pose.
- `Advance(units)` consumes several units and returns the frame reached. For an animation tied to movement, pass the distance actually covered in pixels. A zero or negative value keeps the frame and the progress.
- `Reset()` goes back to the first frame with its full duration. After the last frame, playback starts again from the first.

`AnimationClip.Once(firstFrame, frameCount, unitsPerFrame)` creates a one-shot playback. The last frame stays on screen for its full duration before `IsFinished` becomes `true`. Later calls keep the last frame. `Reset()` rearms the playback. A looping clip always keeps `IsFinished` at `false`.

The last optional parameter of `Once` accepts an instance of a class derived from `AnimationFinishedHandler`. Its `OnFinished()` method is called once per playback, synchronously in `Advance`, after `IsFinished` is updated. Create the receiver at load time and keep its work short. A single receiver is attached to the clip. The SNES compilation profile uses a virtual call here and does not support C# delegates.

The clip loads no image and reserves no OAM slot. The chosen indices must match frames present in the sheet.

#### Transitions that go back

`new AnimationTransition(firstFrame, frameCount, forwardUnitsPerFrame, backwardUnitsPerFrame)` plays the same frames toward the last pose or back toward the first, and stops at the end it reaches, such as a door that opens and closes or a plant that comes out of a pipe and goes back. It starts stopped on the first pose.

- `PlayForward()` plays toward the last pose at the forward speed, `PlayBackward()` toward the first at the backward speed. Calling one of them again while it already plays that way keeps its progress, so the game can call it at every frame while its condition holds.
- A change of direction starts from the pose on screen, which lasts the full duration of the new speed. A door that closes from its third pose does not jump to the first one.
- `PlayForward(unitsPerFrame)` and `PlayBackward(unitsPerFrame)` give another speed for this playback, such as a faster retreat when the player is hit. In the same direction, the new speed applies at once.
- `Advance()` and `Advance(units)` work as for `AnimationClip` and return `Frame`. The transition stops as soon as it shows the pose of the end it plays toward.
- `IsAtStart` and `IsAtEnd` tell whether it rests on one end, `IsPlaying` whether it moves. `Reset()` stops it on the first pose.

Before, with a pose, a timer and a direction written by hand:

```csharp
static int doorFrame, doorTimer, doorDirection;

int wanted = playerNear ? 1 : -1;
if (wanted != doorDirection && doorFrame != (wanted > 0 ? 4 : 0))
{
    doorDirection = wanted;
    doorTimer = wanted > 0 ? 6 : 3;
}
if (doorDirection != 0 && --doorTimer == 0)
{
    doorFrame += doorDirection;
    if (doorFrame == 0 || doorFrame == 4) doorDirection = 0;
    else doorTimer = doorDirection > 0 ? 6 : 3;
}
door.Draw(4, 120, 96, doorFrame);
```

After:

```csharp
static readonly AnimationTransition doorMotion = new AnimationTransition(0, 5, 6, 3);

if (playerNear) doorMotion.PlayForward(); else doorMotion.PlayBackward();
if (playerHit) doorMotion.PlayBackward(1);
door.Draw(4, 120, 96, doorMotion.Advance());
bool open = doorMotion.IsAtEnd;
```

The [test](../../Tests/Graphics/AnimationTransition.cs.txt) checks the poses of a door of five poses that opens, closes, turns back in the middle of a pose and retreats faster on an event, then runs 16 doors for 200 frames next to the same logic written by hand, with the same pose at every frame. Per frame in Mesen PAL, loop included, average / 95th percentile / maximum:

| 16 doors | Average | P95 | Maximum |
|---|---:|---:|---:|
| `AnimationTransition`, `PlayForward` or `PlayBackward`, then `Advance` | 3.63 ms | 3.79 ms | 4.76 ms |
| The same logic written by hand | 3.74 ms | 4.23 ms | 6.72 ms |
| `AnimationClip.Advance` only, a loop without direction | 2.11 ms | 3.89 ms | 3.95 ms |

Each transition holds eight fields of 4 bytes. `AnimationClip` does not change. [Test](../../Tests/Sections/animation-transition.ps1)

### Metasprites

`new Metasprite(width, height, large, layout)` copies the layout of 1 to 128 pieces and computes its bounds at load time. All pieces use the same hardware size. Give the dimensions in pixels of the size selected by `large` in the active OBJ pair.

`new SpritePart(x, y, tile, flipX, flipY)` describes one piece. The offsets `x` and `y`, from −32768 to 32767 pixels, place its top-left corner relative to the anchor. `tile` is the first OBJ tile already loaded in VRAM (0 to 511). Both local flips are `false` by default. The order of the array sets the order of the pieces in the OAM.

`metasprite.TryDraw(range, x, y, palette, priority, flipX, flipY)` places the anchor at the screen coordinates. The OBJ palette (0 to 7) and the priority (0 to 3) apply to all pieces. The optional flips act around the anchor and reverse the local orientation on the chosen axis.

- Surround the drawings of one range with `range.BeginFrame()` and `range.EndFrame()`. As soon as one piece is visible, a successful drawing reserves as many consecutive OAM slots as there are pieces and returns `true`. Pieces entirely off screen are hidden.
- If all pieces are off screen, if the whole block does not fit, or if the drawing parameters or the layout are invalid, `TryDraw` returns `false` without using any slot. Still call `EndFrame()` to hide the slots used in the previous frame.
- The compiler uses the precomputed bounds of compact layouts to skip a drawing entirely off screen before walking through its pieces. Drawing updates the OAM copy in WRAM, with no allocation per frame. The hardware limits per scanline still apply.

### Sprite ranges

`new SpriteRange(first, capacity)` allocates an object at load time. The slots go from `first` to `first + capacity - 1` inclusive, within the 128 OAM entries. A zero, negative or out-of-range capacity gives an empty range. The game chooses disjoint ranges and keeps them between rounds. A range that overlaps another one still draws, but the overlap is reported. `Release()` hides its slots and gives them back. [Hardware ownership](hardware.md#hardware-ownership)

Every frame, call `BeginFrame()`, then `TryDraw(image, x, y, frame, flipX, flipY)` in the desired priority order, then `EndFrame()`. The last three parameters are optional. Coordinates are in screen pixels for a 256 × 224 view. Keep the OBJ size pair used at load time. An accepted drawing takes one slot and returns `true`. A sprite entirely off screen, an invalid frame or a full range returns `false` and leaves the next slot available. A partly visible sprite uses the hardware behavior of `SpriteImage.Draw`.

- `TryDraw(image, x, y)` draws frame 0 of the image, such as an image that `SpriteImage.Frame` prepared. It skips the frame lookup: 40 coins take 6.0 ms instead of 9.1 ms with `TryDraw(coins, x, y, 3)` in Mesen PAL, loop included.
- `TryDraw(image, x, y, frame, palette, flipX, flipY)` draws with another sprite palette for this draw only, as `SpriteImage.Draw` with a palette does: one coin can flash while the others keep their palette on the same tiles. 40 coins take 8.1 ms, against 9.1 ms without a palette.
- `TryDraw(sheet, x, y, pose, flipX, flipY)` and `TryDraw(sheet, x, y, pose, palette, flipX, flipY)` draw a pose of a `PoseSheet`, of one or several sprites: see [poses of several sprites with LoadPoses](#poses-of-several-sprites-with-loadposes).

`EndFrame()` hides the old slots that are no longer needed. An empty frame is enough to clear the range, including at a scene change. These operations work on the OAM copy in WRAM, with no allocation per frame and no implicit DMA. `SnesConsole.WaitForFrame()` publishes it through DMA channel 0. The game keeps `Ppu.SetSprite` and `SpriteImage.Draw` for the slots outside the range. The hardware limit of sprites per line still applies. The compiler specializes `TryDraw` for the 65816 and passes the arguments already on the stack to the sprite drawing routine.

### Sprite batches

A `SpriteBatch` updates a group of consecutive slots in one native pass. Each slot has a command that stays in place from one frame to the next: the game changes only the commands that change, then calls `Apply` once. It suits sprites placed in the level that the camera moves together, such as a trail, particles or a row of coins.

`new SpriteBatch(firstSlot, count)` takes the slots `firstSlot` to `firstSlot + count - 1`, like a `SpriteRange`. Command `i` writes slot `firstSlot + i`. Create the batch once, outside the game loop: its buffer, eight words per command, is allocated at that point and reused.

- `Write(index, x, y, tile, palette, priority, flipX, flipY, large)` takes the parameters of `Ppu.SetSprite`, with signed 16-bit coordinates. The command keeps them: every `Apply` writes the sprite again.
- `SetPalette(index, palette, count = 1)` changes only the palette of commands already written, for example a fading effect.
- `Hide(index, count = 1)` hides the slots at the next `Apply`, like `Graphics.HideSprite`. The command is then empty, and the slot stays hidden until the next `Write`.
- `Clear(index, count = 1)` empties the commands without touching their slots, which keep their state.
- `Apply()` writes the commands in screen coordinates, like `Ppu.SetSprite`. `Apply(offsetX, offsetY)` subtracts the offset first, usually the camera position, and hides each sprite that ends up entirely outside the 256 × 224 screen, like `Graphics.CullSprite` with the size chosen by `Ppu.SetSpriteSizes`.

A negative or too large index is ignored. `Apply` writes the OAM copy in work RAM, and `WaitForFrame` uploads it as usual: no extra DMA, no VRAM write. Empty commands leave their slot alone, so the game can still use the individual calls on other slots.

```csharp
using SuperNes;

static class Game
{
    const int Count = 16;
    // Slots 100 to 115 belong to the batch.
    static readonly SpriteBatch mushrooms = new SpriteBatch(100, Count);

    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!Graphics.LoadSprite("mushroom.png")) return;
        Video.SetBrightness(15);

        // Once: one command per mushroom, in level coordinates.
        for (int i = 0; i < Count; i++)
            mushrooms.Write(i, i * 48, 40 + (i & 3) * 40, 0, 0, 3, false, false, false);

        int cameraX = 0;
        while (true)
        {
            SnesConsole.WaitForFrame();
            int pad = SnesConsole.ReadController(0);
            if ((pad & Button.Right) != 0) cameraX += 2;
            if ((pad & Button.Left) != 0) cameraX -= 2;
            // Hides mushrooms 5 to 7 until they are written again.
            if ((pad & Button.A) != 0) mushrooms.Hide(5, 3);
            // Only command 2 changes: the other mushrooms keep their place in the level.
            if ((pad & Button.B) != 0) mushrooms.Write(2, cameraX + 112, 96, 0, 0, 3, true, false, false);
            // One call places the 16 sprites on screen and hides those outside it.
            mushrooms.Apply(cameraX, 0);
        }
    }
}
```

The gain comes from the commands that stay in place. A `Write` costs about as much as a `Ppu.SetSprite` call, so a batch rewritten entirely every frame is not faster than individual calls. Measured in Mesen PAL with `Bench\SpriteBatch\SpriteBatch.ps1`:

| Case | Average | 95th percentile | Maximum |
|---|---:|---:|---:|
| Mushroom Quest jump trail, 20 slots, individual calls (`Draw`) | 5.01 ms | 8.11 ms | 8.12 ms |
| Same trail with a batch, commands and `Apply` | 1.11 ms | 1.36 ms | 1.41 ms |
| Native part of `Apply` for that trail | 0.66 ms | 0.87 ms | 0.90 ms |
| 20 slots changed every frame (10 writes, 10 hides), individual calls | 5.79 ms | 5.80 ms | 5.80 ms |
| Same 20 slots with a batch | 6.09 ms | 6.10 ms | 6.10 ms |

The trail figures cover 540 frames with the trail on screen, during long diagonal falls with a moving camera. They count the trail `Draw` call plus what preparing the commands adds to the trail sampling. The OAM uploaded was identical on all 960 frames compared. `Apply` costs about 124 CPU cycles per visible sprite. [Test](../../Tests/Graphics/SpriteBatch.cs.txt)

### Dynamic sprites

`Graphics.LoadSheet` keeps every frame of a sheet in VRAM. A character with many poses fills the 512 OBJ tiles quickly. `Graphics.LoadDynamicSprite(fileName, frameSize)` keeps a single frame in VRAM: it reserves one square block of tiles, loads frame 0 and the palette, and returns a `DynamicSprite`, or `null` for incompatible dimensions, when the eight sprite palettes are used or when OBJ memory is full. Call it during forced blank. The frames follow the same rules as `LoadSheet`: square, 8, 16, 32 or 64 pixels to match the active sprite size pair, numbered left to right then top to bottom.

`sprite.Draw(slot, x, y, frame, flipX, flipY)` draws like `SpriteImage.Draw`. When the frame differs from the one in the block, it queues the new frame through the [transfer queue](#transfer-queue), and the tiles change at the next `WaitForFrame()`, together with the sprite position. Drawing the same frame again queues nothing. If the queue is full, the previous frame stays on screen and the next call tries again. An invalid frame is ignored. `FrameCount` gives the number of frames and `Tile` the first OBJ tile of the block.

`sprite.Copy()` creates a second character with the same sheet and palette and its own block, for example two enemies that do not play the same pose. Call it during forced blank. Each copy takes one queue entry per frame change.

| Frame size | Tiles in VRAM | Bytes sent per frame change |
|---|---:|---:|
| 16 × 16 | 4 | 128 |
| 32 × 32 | 16 | 512 |
| 64 × 64 | 64 | 2,048 |

In Mushroom Quest, the player loaded with `LoadDynamicSprite` instead of `LoadSheet` takes 16 OBJ tiles instead of 192: its twelve 32 × 32 poses no longer use 5,632 bytes of VRAM. Measured with `Bench\Bench.ps1` in Mesen PAL, the average time per frame goes from 4.82 to 4.85 ms and the worst frame from 8.72 to 8.28 ms. The code grows by 3.2 KB, mostly loading code, and low WRAM by the 136 bytes of the queue. The compiler specializes `Draw` at the call site: one native routine checks the frame, queues the block and writes the OAM entry. A frame change costs a 512-byte DMA in vertical blank for a 32 × 32 sprite, about 0.2 ms during which the CPU waits. [Test](../../Tests/Graphics/DynamicSprite.cs.txt)

### Pose sheets

A pose sheet turns a PNG of poses into OBJ tiles at build time, with no intermediate file: no `.bin` in `Resources` or `obj`, no script to run. Declare it with `[PoseSheet]` on a parameterless static `int` method, as for `[RomResource]`. The compiler reads the PNG, converts it in memory with the usual PNG rules (up to 15 opaque colors, binary transparency), puts the tiles in VRAM order and writes them into the ROM. The method returns the ROM address of the sheet, which `PoseSheet.Load` or `PoseSheet.LoadBlock` takes.

Three calls need no attribute and no method: `Graphics.LoadPoseBlock` for [an animated sprite](#animated-sprites-with-loadposeblock), `Graphics.LoadPoses` for [poses of several sprites drawn from a sprite range](#poses-of-several-sprites-with-loadposes), and `Graphics.LoadSheet` with a palette name for [shared palettes](#shared-palettes-with-loadsheet). The attribute remains for the options below, such as `Columns` and `Transitions`.

```csharp
// Six 64 × 64 poses, each cut into four 32 × 32 sprites, numbered down each column of the PNG.
[PoseSheet("Resources/portal.png", 64, 64, SpriteSize = 32, Columns = true, Transitions = "0-5, 0")]
static int PortalPoses() => 0;

// Eight 16 × 16 poses, one sprite each.
[PoseSheet("Resources/sparkle.png", 16, 16)]
static int SparklePoses() => 0;
```

- `fileName`, `poseWidth`, `poseHeight`: the PNG, relative to the project, and the size of a pose in pixels. The image size must be a multiple of the pose size.
- `SpriteSize`: side of the hardware sprites that make up a pose, 8, 16, 32 or 64 pixels, matching the active sprite size pair. By default, the pose size, for a square pose. The pose size must be a multiple of it. A pose is cut into sprites left to right, then top to bottom: sprite 0 is the top left one.
- `Columns`: numbers the poses top to bottom, then left to right. By default, poses are numbered left to right, then top to bottom.
- `PoseCount`: keeps only the first poses, for a PNG whose last cells are empty.
- `KeepColorIndexes`: keeps the color indexes of an indexed PNG, so that several sheets can share a sprite palette. A pixel at PNG palette index 5 uses color 5 of the sprite palette; index 0 is transparent and opaque pixels use indexes 1 to 15. By default, the colors are numbered in the order they first appear in the image, as for every PNG. Export the image in indexed colors, for example from Aseprite with an indexed palette; an RGB or RGBA PNG stops the build. Mushroom Quest's jump trail, exported this way with its color at index 15, gives the same tiles as its hand-made `.bin`.
- `SharedPalette`: the name of a palette shared with other sheets (see below).
- `ReservedColorIndexes`: with `SharedPalette`, indexes kept for colors the game writes itself.
- `Transitions`: the order in which the animation shows the poses, for `LoadBlock` sheets (see below).

In VRAM, the sprites of a pose sit side by side in rows of 16 OBJ tiles: a 64 × 64 pose of 32 × 32 sprites takes one row of four sprites, tiles 0, 4, 8 and 12 of a 16 × 4 tile block. The poses are packed the same way, in 128-pixel-wide rows. A pose takes at most 16 rows of 16 tiles, and the whole sheet at most 32,768 bytes in that order. The build prints one line per sheet, for example `Resources/portal.png: 6 poses of 2048 bytes, 6 transitions of 1024 bytes on average.` A wrong size stops the build with the PNG name and the reason.

**Shared palettes.** Sheets that set the same `SharedPalette` name share one 16-color sprite palette, built by the compiler from the exact SNES colors of all their PNGs:

```csharp
[PoseSheet("Resources/slime.png", 16, 16, SharedPalette = "creatures")]
static int SlimePoses() => 0;

[PoseSheet("Resources/bat.png", 16, 16, SharedPalette = "creatures")]
static int BatPoses() => 0;

[PoseSheet("Resources/spark.png", 16, 16, SharedPalette = "creatures", KeepColorIndexes = true, ReservedColorIndexes = "14")]
static int SparkPoses() => 0;
```

A `KeepColorIndexes` sheet keeps its indexes, so a PNG already indexed for the palette is used as it is. The colors of the other sheets take the free indexes, in the order the sheets are declared and the colors first appear; a color already in the palette reuses its index. The compiler then rewrites the tiles with these indexes. Index 0 stays transparent. `ReservedColorIndexes`, such as `"14-15"` or `"3, 15"`, keeps indexes out of this allocation, for colors the game writes itself: a flash, a color for color math. A `KeepColorIndexes` sheet may draw with a reserved index on purpose; its PNG color is then the starting color, black otherwise. The reserved indexes of every sheet of the name add up. The build prints one line per palette, for example `shared palette "creatures": 6 colors for 3 sheets, indexes 14 reserved.` It stops when the sheets need more than 15 opaque colors, with their count, the room left by the reserved indexes and the PNGs of the group, and when two `KeepColorIndexes` sheets put different colors at the same index, with the pixel, both colors and both PNGs.

The palette and the tiles go into the ROM: no `.bin`, no script, no remapping at run time. `Load` and `LoadBlock` give sheets of one name the same sprite palette in a scene: the first one loads the colors, the next ones reuse its palette. The choice of a color index in the PNG thus stays separate from the choice of a sprite palette: `sheet.Palette` gives the sprite palette that `Write` uses, and the game can set it to draw the next poses with another one, such as a palette whose colors it made all white for a hit. Sheets without `SharedPalette` keep a sprite palette each, as before.

#### Shared palettes with LoadSheet

A sheet loaded with `Graphics.LoadSheet` joins a shared palette with a third argument, the name of the palette. Its frames stay a `SpriteImage`, drawn with `Draw`; no `[PoseSheet]` and no method are needed:

```csharp
var character = Graphics.LoadSheet("Resources/character.png", 32, sharedPalette: "actors");
var effect = Graphics.LoadSheet("Resources/effect.png", 16, sharedPalette: "actors");
```

The compiler builds the palette `"actors"` from the exact SNES colors of both PNGs, rewrites their tiles with its indexes, and at run time the second sheet reuses the sprite palette of the first one, in either loading order. The name is common to the whole project: `LoadSheet` calls in different classes and `[PoseSheet(SharedPalette = "actors")]` sheets share the same palette, under the same rules. A `LoadSheet` sheet takes free indexes, like a `[PoseSheet]` without `KeepColorIndexes`; the reserved indexes and the fixed indexes of the `[PoseSheet]` sheets of the name apply to it. The compiler takes the sheets class by class: in each class, its `[PoseSheet]` methods, then its `LoadSheet` calls. A sheet belongs to the palette as soon as the call is in the code, even if the game never runs it, so the colors never depend on the order of the loads.

The compiler reads the PNG and the name at build time, so both must be string constants written in the call: a literal, or a `const`. A path or a name taken from a variable, a field or a parameter stops the build with the line of the call: `Graphics.LoadSheet with sharedPalette: write the PNG path as a string constant in the call`. `frameSize` can be any expression; compute it before the call if it uses a condition. The build prints one line per palette, such as `shared palette "actors": 6 colors for 2 sheets.`, and stops when the sheets of the name need more than 15 opaque colors, with their count and the PNGs of the group.

To move two sheets from `[PoseSheet]` to `LoadSheet`, give each call the name of the palette, and draw the frames with `SpriteImage.Draw` instead of `Tile` and `Write`. Before:

```csharp
[PoseSheet("Resources/hero.png", 32, 32, SharedPalette = "actors")]
static int HeroPoses() => 0;

[PoseSheet("Resources/spark.png", 16, 16, SharedPalette = "actors")]
static int SparkPoses() => 0;

var hero = PoseSheet.Load(HeroPoses());
var spark = PoseSheet.Load(SparkPoses());
Ppu.SetSprite(0, 32, 40, hero.Tile(1), hero.Palette, 3, false, false, true);
Ppu.SetSprite(1, 136, 48, spark.Tile(0), spark.Palette, 3, false, false, false);
```

After:

```csharp
var hero = Graphics.LoadSheet("Resources/hero.png", 32, sharedPalette: "actors");
var spark = Graphics.LoadSheet("Resources/spark.png", 16, sharedPalette: "actors");
hero.Draw(0, 32, 40, 1);
spark.Draw(1, 136, 48, 0);
```

Both versions show the same pixels, on one sprite palette. Keep `[PoseSheet]` for poses made of several sprites, transitions, `LoadBlock`, `KeepColorIndexes` or `ReservedColorIndexes`. A group can mix both: one sheet with `[PoseSheet]`, another with `LoadSheet`.

The call returns null like `LoadSheet`, and also when no sheet of the name is loaded yet and the eight sprite palettes are used. In a [video scene](#video-memory-plan-and-scene-loads), the images come back on each visit, as for `LoadSheet`. Both forms of `LoadSheet` and `LoadImage` share one loader. It costs a game that loads sheets without a shared palette about 230 bytes of code compared with 0.5.4: 237 in Mushroom Quest, whose OAM and sprite palettes stay the same over 4,000 frames, and 231 in the example built with two ordinary `LoadSheet` calls, which also takes 16 more bytes of variables. In the example, the two shared sheets take 10,478 bytes of code, against 10,107 with two ordinary calls and 8,123 with `[PoseSheet]`; one sheet of each form takes 10,534. Drawing is the same `SpriteImage.Draw`. [Example](../../Examples/SharedSheets) · [Test](../../Tests/Sections/shared-sheets.ps1)

**Every pose in VRAM.** `PoseSheet.Load(sheet)` reserves OBJ tiles for all the poses, loads them and the 16 colors into the next free sprite palette, or reuses the sprite palette of a sheet of the same `SharedPalette` already loaded. Call it during forced blank. It returns null when the sprite size does not match the active pair, when OBJ memory lacks room for the whole sheet, or when the eight sprite palettes are used. Then `sheet.Tile(pose, sprite)` gives the first OBJ tile of a sprite of a pose, for `SpriteBatch.Write`, `Ppu.SetSprite` or a `Metasprite`. It suits small poses shared by many sprites, such as particles or a trail.

**One pose at a time.** `PoseSheet.LoadBlock(sheet, pose = 0)` reserves a single block, the size of one pose, loads that pose and the palette. `sheet.ShowPose(pose)` then changes the block through the [transfer queue](#transfer-queue): the tiles change at the next `WaitForFrame()`. It suits a large animated object, such as a portal or a boss, whose poses would not all fit in VRAM. `Tile(pose, sprite)` returns the tile in the block, whatever the pose, and `Pose` the pose the block holds once the queued copies are sent.

`Transitions` lists the poses in the order the animation shows them, separated by commas. `a-b` stands for every pose from `a` to `b`, in either direction. Each pose and the next one make a transition: `"8-12, 0-7, 0"` gives 8 → 9 up to 12 → 0 for an opening, then 0 → 1 up to 7 → 0, the return to the start of the loop. A semicolon starts an independent sequence, for example `"0-3, 0; 4-7, 4"` for two loops. For each transition, the compiler compares the two poses tile by tile and stores the runs of tiles that change, row by row of the block. A run skips three unchanged tiles or more, as long as the transition takes at most 8 of the 16 queue entries. `ShowPose` sends these runs only. A change that `Transitions` does not list sends the whole pose, so any order stays correct. The table goes into the ROM with the tiles.

`ShowPose` queues all the runs of a change or none of them. It returns false, and keeps the current pose, when the queue lacks entries or for an invalid pose: call it again on the next frame. The copies of one change are sent in the same vertical blank as long as they fit in the [budget](#transfer-queue) with the copies queued before them. Keep a pose within the budget, 2,048 bytes in NTSC: a larger pose is sent over two frames. Runs never exceed 2,048 bytes; after `Video.SetTransferBudget` lowers the budget below a run, `ShowPose` refuses the changes that contain it.

`sheet.Write(batch, index, pose, x, y, priority = 3, flipX = false, flipY = false)` writes the `SpriteCount` sprites of a pose into consecutive commands of a [sprite batch](#sprite-batches), from command `index`, at their place in the pose. A mirrored pose also swaps the sprites. Commands outside the batch are ignored. For a `LoadBlock` sheet, `Write` calls `ShowPose` first. `SpriteX(sprite, flipX)` and `SpriteY(sprite, flipY)` give the position of a sprite in the pose, and `SpriteCount`, `SpriteSize`, `Large`, `Palette` and `PoseCount` describe the sheet. `Palette` can be set; `Write` then uses the new sprite palette.

```csharp
static readonly SpriteBatch sprites = new SpriteBatch(0, 4 + StarCount);

PoseSheet portal = PoseSheet.LoadBlock(PortalPoses());
PoseSheet sparkle = PoseSheet.Load(SparklePoses());
// Each frame: the portal turns every 5 frames, each star twinkles with its own delay.
if (frame % 5 == 0) portal.Write(sprites, 0, frame / 5 % portal.PoseCount, PortalX, PortalY);
for (int i = 0; i < StarCount; i++)
    sparkle.Write(sprites, 4 + i, (frame / 4 + i) % sparkle.PoseCount, starX[i], starY[i]);
sprites.Apply();
```

`ShowPose` and `Write` run as 65816 code generated by the compiler; `ShowPose` finds the transition in the table without C# code. Measured in Mesen PAL on the example below, call included:

| Call | Master cycles | Time |
|---|---:|---:|
| `ShowPose`, listed transition of the portal (6 runs) | 11,807 | 0.55 ms |
| `ShowPose`, whole portal pose (1 run of 2,048 bytes) | 6,964 | 0.33 ms |
| `Write`, 4 sprites, same pose | 13,208 | 0.62 ms |
| `Write`, 1 sprite of a resident sheet | 6,184 | 0.29 ms |
| `Tile(pose, sprite)` | 4,062 | 0.19 ms |
| For comparison, `SpriteBatch.Write` | 3,258 | 0.15 ms |

On the portal, a listed transition sends 1,024 bytes on average instead of 2,048: at 8 master cycles per byte of DMA, about 0.39 ms less of vertical blank per pose change (computed, not measured). In a game, the feature adds about 4.5 KB of code, mostly loading, plus 160 bytes for the native queue routine; a game that does not use it builds exactly as before. [Example](../../Examples/PoseSheets) · [Test](../../Tests/Graphics/PoseSheet.cs.txt) · [Shared palette example](../../Examples/SharedPalettes) · [Shared palette test](../../Tests/Sections/shared-palette.ps1)

#### Animated sprites with LoadPoseBlock

`Graphics.LoadPoseBlock` loads a PNG of square poses into a block of OBJ tiles that holds one pose at a time, without `[PoseSheet]` and without a method. `Draw` then shows a pose: it sends the tiles of a new pose through the transfer queue and writes the sprite into the buffered sprite table, as `Ppu.SetSprite` does.

```csharp
Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
var hero = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors");
var enemy = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors");
Palette.FillSpritePalette(7, 31, 31, 31);   // all white, for a hit
Video.SetBrightness(15);

// Each frame:
hero.Draw(0, heroX, heroY, pose, flipX: facingLeft);
enemy.Draw(1, 180, 120, enemyPose, palette: hit ? 7 : enemy.Palette);
```

- `fileName`: the PNG, a string constant. Poses are numbered left to right, then top to bottom.
- `frameSize`: the side of a pose, a number written in the call: 8, 16, 32 or 64. One pose is one hardware sprite of that size, which must match the active sprite size pair.
- `sharedPalette`: the name of a [shared palette](#shared-palettes-with-loadsheet), a string constant, or nothing for a palette of its own. `LoadPoseBlock`, `LoadSheet` and `[PoseSheet]` sheets of one name share it.

The result is a `PoseSheet`, the one `PoseSheet.LoadBlock` returns for `[PoseSheet(fileName, frameSize, frameSize)]`: the compiler cuts the PNG with the same code and `Draw` uses the same queue as `ShowPose`. `PoseCount`, `Pose`, `Palette`, `Tile`, `ShowPose` and `Write` work as for any `LoadBlock` sheet. Call it during forced blank. It returns null when the size does not match the sprite size pair, when OBJ memory is full or when the eight sprite palettes are used. A size, a path or a name the compiler cannot read stops the build at the line of the call, such as `Graphics.LoadPoseBlock: write the pose size as a number in the call: 8, 16, 32 or 64.` Two calls with the same PNG share its tiles in the ROM, and each gets its own block in VRAM.

`sheet.Draw(slot, x, y, pose, flipX = false, flipY = false)` draws the `SpriteCount` sprites of a pose from hardware slot `slot`, with `sheet.Palette`:

- a pose already in the block sends nothing;
- a new pose is queued as `ShowPose` queues it, and shows at the same picture as with `ShowPose` followed by `Ppu.SetSprite`;
- when the queue lacks room, the block keeps the pose it holds, `Pose` does not change and the sprite keeps showing it: the next `Draw` of the new pose tries again;
- an invalid pose draws nothing.

`sheet.Draw(slot, x, y, pose, palette, flipX = false, flipY = false)` does the same with another sprite palette for this draw only. The sheet's `Palette` and its OBJ tiles do not change, and nothing is allocated: two sheets loaded from one PNG, or one sheet drawn twice, can show one instance white and the other normal. `Palette.FillSpritePalette(palette, red, green, blue)` sets the 15 opaque colors of a sprite palette to one color, so the flash keeps the outline and the transparent pixels of the pose. `SpriteImage` has the same overload: `image.Draw(slot, x, y, frame, palette, flipX, flipY)`.

Before, with the current API:

```csharp
[PoseSheet("Resources/actor.png", 32, 32, SharedPalette = "actors")]
static int Actor() => 0;

PoseSheet hero = PoseSheet.LoadBlock(Actor());
for (int i = 1; i < 16; i++) Palette.SetColor(128 + 7 * 16 + i, 31, 31, 31);
// Each frame:
if (pose != hero.Pose) hero.ShowPose(pose);
Ppu.SetSprite(0, heroX, heroY, hero.Tile(pose), hero.Palette, 3, facingLeft, false, true);
```

After:

```csharp
var hero = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors");
Palette.FillSpritePalette(7, 31, 31, 31);
// Each frame:
hero.Draw(0, heroX, heroY, pose, flipX: facingLeft);
```

Both versions of `Examples/AnimatedActors`, a hero that idles, walks right, turns back, jumps and lands, next to an enemy that walks in place and flashes white 4 frames out of 8 for 60 frames, give the same OAM and the same VRAM transfers on each of 260 frames in Mesen PAL. The check decodes both sprites from OAM, VRAM and CGRAM at the end of each picture and compares every pixel with the PNG: pose, mirror, colors, transparent outline, white only on the enemy and only on the flash frames. No byte goes to VRAM on a frame whose two poses stay the same.

`Draw` runs as 65816 code generated by the compiler, like `ShowPose` and `Write`. Measured in Mesen PAL on the example, from the return of `WaitForFrame` to the end of both draws, scenario computations included, over 260 frames:

| Version | Average | P95 | Maximum |
|---|---:|---:|---:|
| `[PoseSheet]`, `ShowPose`, `Ppu.SetSprite` | 1.144 ms | 1.562 ms | 1.828 ms |
| `LoadPoseBlock`, `Draw` | 0.968 ms | 1.340 ms | 1.583 ms |

Both maximums come from frame 120, where both actors change pose and queue 1,024 bytes. The example takes 249 bytes more code than the `[PoseSheet]` version and 4 bytes less of variables. A game that does not call `Draw` builds as before. [Example](../../Examples/AnimatedActors) · [Test](../../Tests/Sections/pose-block.ps1)

#### Poses of several sprites with LoadPoses

`Graphics.LoadPoses` loads a PNG of poses larger than one hardware sprite, such as a robot of 48 × 32 pixels cut into six sprites of 16 × 16, and keeps every pose in OBJ memory. `SpriteRange.TryDraw` then draws a pose from the next free slots of the range: the game gives a position, a pose and a mirror, and the SDK places each sprite and picks its tile.

```csharp
Ppu.SetSpriteSizes(SpriteSizePair.Size8x8And16x16);
var robot = Graphics.LoadPoses("Resources/robot.png", 48, 32, 16);
var sprites = new SpriteRange(0, 64);
Palette.FillSpritePalette(7, 31, 31, 31);   // all white, for a hit
Video.SetBrightness(15);

// Each frame:
sprites.BeginFrame();
sprites.TryDraw(robot, x, 120, pose, flipX: facesLeft);
sprites.TryDraw(robot, 150, 40, enemyPose, palette: hit ? 7 : robot.Palette);
sprites.EndFrame();
```

- `fileName`: the PNG, a string constant. Poses are numbered left to right, then top to bottom.
- `poseWidth`, `poseHeight`: the size of a pose, numbers written in the call, multiples of `spriteSize`.
- `spriteSize`: the side of the hardware sprites of a pose, 8, 16, 32 or 64, a number written in the call. It must be a size of the active sprite size pair. A pose is cut into sprites left to right, then top to bottom.
- `sharedPalette`: the name of a [shared palette](#shared-palettes-with-loadsheet), or nothing for a palette of its own.

The compiler cuts the PNG with the code of `[PoseSheet(fileName, poseWidth, poseHeight, SpriteSize = spriteSize)]`, and the result is a `PoseSheet`: `PoseCount`, `SpriteCount`, `Width`, `Height`, `Palette`, `Tile`, `Draw` and `Write` work as for a `PoseSheet.Load` sheet. Each sprite of each pose takes its own block of OBJ tiles, wherever one is free: the sheet fits when OBJ memory has enough free tiles in all, even in holes too small for a whole pose, and drawing a pose never sends tiles to VRAM. When the room runs out, the call returns null and takes nothing. It also returns null when the sprite size does not match the size pair or when the eight sprite palettes are used. Call it during forced blank. A size, a path or a name the compiler cannot read stops the build at the line of the call, such as `Graphics.LoadPoses: write the sprite size as a number in the call: 8, 16, 32 or 64.` Poses are read left to right, then top to bottom; for poses numbered down the columns or for transition tables, use `[PoseSheet]`.

`range.TryDraw(sheet, x, y, pose, flipX = false, flipY = false)` draws the `SpriteCount` sprites of the pose from the next free slots, with the sheet's `Palette`, and returns `true`:

- `x` and `y` are the top-left corner of the pose. A mirror flips the whole pose within its width or height, so a robot that turns around stays in the same box;
- a pose entirely off screen, an invalid pose or a range with fewer free slots than `SpriteCount` returns `false` and takes no slot: the range never shows half a pose;
- a pose that crosses an edge of the screen hides its sprites that show no pixel, so none wraps to the other side;
- `EndFrame` hides the slots left over from the previous frame, such as the five extra slots when a pose of six sprites becomes a single sprite.

`range.TryDraw(sheet, x, y, pose, palette, flipX = false, flipY = false)` does the same with another sprite palette for this draw only. It works with any `PoseSheet`: a `LoadPoseBlock` or `LoadBlock` sheet first queues the tiles of a new pose, as its `Draw` does.

Before, with the current API:

```csharp
[PoseSheet("Resources/robot.png", 48, 32, SpriteSize = 16)]
static int Robot() => 0;

var robot = PoseSheet.Load(Robot());
// Each frame, slots counted by the game, nothing hidden at the edges:
robot.Draw(0, x, 120, pose, flipX: facesLeft);
robot.Draw(6, 150, 40, enemyPose, palette: hit ? 7 : robot.Palette);
```

After:

```csharp
var robot = Graphics.LoadPoses("Resources/robot.png", 48, 32, 16);
// Each frame:
sprites.TryDraw(robot, x, 120, pose, flipX: facesLeft);
sprites.TryDraw(robot, 150, 40, enemyPose, palette: hit ? 7 : robot.Palette);
```

`Examples/ComposedSprites` draws two robots in three poses, one walking and turning back, one flashing white 4 frames out of 8 for 60 frames, and 40 coins in the fourth pose of a coin sheet. On each of 300 frames in Mesen PAL, the check decodes both robots from OAM, VRAM and CGRAM and compares every pixel of the 48 × 32 pose with the PNG, mirror included; no byte goes to VRAM once the game runs. The `[PoseSheet]` version shows the same pixels. Measured from the start of the robots to the end of their draws, over 302 frames:

| Version | Average | P95 | Maximum |
|---|---:|---:|---:|
| `[PoseSheet]`, `PoseSheet.Load`, `Draw` at slots counted by the game | 2.09 ms | 2.26 ms | 2.26 ms |
| `LoadPoses`, `SpriteRange.TryDraw` | 2.32 ms | 2.49 ms | 2.49 ms |

Both maximums come from frame 264, where the first robot faces left. `TryDraw` costs about 0.11 ms more per pose than `Draw` at a fixed slot: it checks the room left in the range and the position against the edges of the screen. `PoseSheet.Load` puts each pose in a band of 16 OBJ tiles, 96 tiles for the three robot poses, where `LoadPoses` takes 72 tiles in 18 blocks of 2 × 2. A game that uses `[PoseSheet]` takes about 180 bytes more code in the `PoseSheet` constructor, 190 more in `Tile` when it calls it, and 12 more bytes of RAM per sheet: 393 bytes in Mushroom Quest, whose frame times stay the same. A game that does not call `LoadPoses` builds `Draw` and `Write` as before. [Example](../../Examples/ComposedSprites) · [Test](../../Tests/Sections/composed-sprites.ps1)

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

Measurements in Mesen NTSC, call only: `QueueVram` 2,884 master cycles (0.13 ms), `QueuePalette` 3,006 (0.14 ms), `QueueTiles` 10,700 (0.50 ms, PNG lookup included), `PendingTransfers` 320 (0.015 ms). For comparison, an immediate `LoadVram` of 128 bytes takes 11,348 master cycles. In a game that does not use the queue, `WaitForFrame` costs the same, and the code grows by 4 bytes. [Test](../../Tests/Graphics/TransferQueue.cs.txt)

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

The `LoadBackground` times include its palette upload. One frame lasts 16.7 ms at 60 Hz. The more a sheet compresses, the more its load costs compared with DMA. A sheet that barely compresses loads almost as fast, but saves little ROM. Use `LoadPackedVram` when ROM space matters more than about one frame of black screen per sheet. Put a packed `.bin` file outside `Resources`: every `.bin` file of that folder is also stored uncompressed in the ROM. [Test](../../Tests/Graphics/PackedVram.cs.txt)

### ScreenFade

`ScreenFade.Start(int from, int to)` prepares a fade in either direction. Levels are clamped from 0 to 15. Use `Start(0, 15)` for a fade-in and `Start(15, 0)` for a fade to black. `Start` keeps the settings in RAM without writing to the PPU.

After each `WaitForFrame()`, call `bool Advance()` during VBlank. The first call shows the starting level. Each following call moves one level. The one that shows the target returns `true`. A full fade therefore shows 16 levels over 16 frames. The game can keep updating the music and the animations between calls.

Each instance uses 8 bytes on the WRAM heap. The compiler emits a direct write of the brightness to INIDISP and compares the levels in 16 bits. In Mushroom Quest, the exit fade cost 1.43 ms per frame on average in Mesen PAL, portal and music updates included, compared with 1.46 ms for the manual loop on the same sequence. To load resources after the fade to black, then call `Video.ForceBlank()`.

## Palette

- `void SetColor(int index, int red, int green, int blue)` — Changes a CGRAM color at index 0 to 255. Each red, green and blue component goes from 0 to 31. Write during VBlank or with the screen off.
- `void SetColorRgb8(int index, int red, int green, int blue)` accepts the colors of an RGB picker, with components from 0 to 255. The SDK rounds each component to the nearest SNES level.

- `void FillSpritePalette(int palette, int red, int green, int blue)` sets the 15 opaque colors of a sprite palette, from 0 to 7, to one color of 0 to 31 per component, for example white for a hit flash. Call it during vertical blank or forced blank.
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

Measured in Mesen on the [test](../../Tests/Graphics/ColorMath.cs.txt), each call takes 0.02 to 0.36 ms in PAL: `Off` 0.02 ms, `Blend` 0.14 ms, `Windows.Set` 0.15 ms, `Windows.Off` 0.16 ms, `LimitColorMath` 0.18 ms, `SetColor` 0.21 ms, `Tint` 0.32 ms, `Mask` 0.36 ms. Once set, color math and the windows cost nothing per frame: the PPU applies them while drawing. A flash that calls `SetColor` each frame costs 0.21 ms per frame. A game that uses every method takes 1,922 bytes of code and 20 bytes of WRAM; only the methods called are compiled in.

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

The effects take HDMA channels 7 down to 2, in the order of creation. Channels 0 and 1 serve the sprite table and the video loads. S-DD1 cartridges use channel 3 for their decompression: in such a game, keep to four effects at a time. The game's own HDMA channels, reserved with `Dma.Reserve` or `Dma.ConfigureHdma`, are skipped, and `Dma.EnableHdma` leaves the effects running. [Hardware ownership](hardware.md#hardware-ownership)

An effect owns its register while it runs. A wave or bands on a layer replace the scroll that `BackgroundLayer.SetScrollX` or `Ppu.SetScroll` write. A gradient changes its color on every line: `Palette.SetColor` on the same color is overwritten. A window shape replaces the edges set by `Windows.Set`.

### Cost

Measured in Mesen PAL on the [test](../../Tests/Graphics/RasterEffect.cs.txt) and on a measurement program.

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
