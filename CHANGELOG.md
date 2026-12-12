# Changes

## 0.5.7

Games written for 0.5.6 build without changes.

- `Graphics.LoadPoses("Resources/robot.png", 48, 32, 16)` loads a PNG of poses made of several sprites, here six of 16 × 16 per pose of 48 × 32, and keeps every pose in OBJ memory. Each sprite takes its own block of OBJ tiles wherever one is free, so the sheet fits in fragmented OBJ memory, and changing pose sends nothing to VRAM. `SpriteRange.TryDraw(sheet, x, y, pose, flipX, flipY)` draws a pose from the next free slots of a range, mirrors the whole pose, hides the sprites of a pose that cross an edge of the screen without showing, and draws nothing when the range lacks room for the whole pose; an overload takes a palette for this draw only. In Mesen PAL, two robots take 2.32 ms against 2.09 ms with `PoseSheet.Draw` at slots counted by the game ([poses of several sprites](docs/sdk/video.md#poses-of-several-sprites-with-loadposes), [example](Examples/ComposedSprites)).
- `SpriteRange.TryDraw(image, x, y, frame, palette, flipX, flipY)` draws with another sprite palette for this draw only, as `SpriteImage.Draw` does.
- `SpriteImage.Frame(frame)` returns an image of one frame on the same tiles, such as a coin icon, and `SpriteRange.TryDraw(image, x, y)` draws it without a frame lookup: 40 coins take 6.0 ms instead of 9.1 ms in Mesen PAL. Existing calls of `TryDraw(image, x, y)` draw frame 0 as before, faster.
- `CollisionGrid.FindFloor`, `MoveDown`, `DropThroughTop` and `MoveUp` answer the questions of a platform game on top of `MoveY` and `MoveYOneWay`: the distance to the first floor or platform under the feet (0 when standing on it), a fall that drops through one platform and still lands on the next, the platform top to drop through, and a rise that slips past the corner of a ceiling within a tolerance, given by `CornerShift`, unless a wall blocks the shift. They give the same positions as the code written by hand, for about 0.05 to 0.09 ms more per call; the corner test tries two shifts instead of each pixel, 2.32 ms instead of 7.55 ms in the worst step of the test ([platform queries](docs/sdk/gameplay.md#platform-queries)). Each `CollisionGrid` takes 4 more bytes.
- `UniformActiveArea.SetActiveArea` in grid mode does less work on small scrolls. An axis on which the edges of the window stay in their cells needs no work; when both do, the query only tests the objects moved to another cell or removed, instead of computing the selection again. Enemies tracked by columns of 32 pixels with their exact height (`new UniformActiveArea(count, 47, 16, 32, 1)`) take 0.47 ms on average for scrolls of 1 to 4 pixels while they move, against 0.64 ms in 0.5.6 and 0.58 ms with an exact area; a diagonal scroll over coins on a grid takes 0.29 ms instead of 0.35 ms, with a 95th percentile of 0.58 ms instead of 0.78 ms. The IDs stay those of an exact area. A game with an area in grid mode takes 133 bytes more code; its exact areas go a little faster, and games without one build the same code ([grid mode](docs/sdk/gameplay.md#grid-mode)).
- `new AnimationTransition(firstFrame, frameCount, forwardUnitsPerFrame, backwardUnitsPerFrame)` plays frames toward the last pose or back toward the first and stops at the end it reaches, such as a door that opens and closes: `PlayForward()` and `PlayBackward()` can be called at every frame, a change of direction starts from the pose on screen, and `PlayBackward(1)` gives a faster retreat on an event. 16 doors take 3.63 ms per frame in Mesen PAL, against 3.74 ms for the same logic written by hand ([transitions that go back](docs/sdk/video.md#transitions-that-go-back)).
- The Mesen scripts of the tests that wait for `$AA` at `$7F:0000` now wait for the game to write it: work RAM holds random values at power on, which could end a test too early.

## 0.5.6

Games written for 0.5.5 build without changes.

- `new UniformActiveArea(capacity, width, height, cellWidth, cellHeight)` creates an area in grid mode: `Set` rounds each position down to its cell, and `SetActiveArea` returns at once while the window keeps its size, nothing changed and its edges stay in the same cells. It gives the same IDs as an exact area over the same rectangles. Objects fixed on a grid use their size; objects that move are registered by cell with an envelope, and change nothing until they enter another cell. In Mesen PAL, scrolls of 1 to 4 pixels over 41 coins on a grid of 16 take 0.22 ms on average instead of 0.36 ms; a query that crosses a grid line costs about 65 µs more per axis. Games without an area in grid mode build the same code ([grid mode](docs/sdk/gameplay.md#grid-mode), [example](Examples/GridObjects)).
- `LdtkBackground.SetCamera` and `Map.SetCamera` on a streamed layer handle large moves: a move of more than two cells forces blank during the reload, then shows the window again at once if vertical blank is not over, else at the next `WaitForFrame`, with the brightness the game set (a fade included). If the game forced blank itself, the display stays blank. The game gives the new position and nothing else. A window that crosses the 32-row wrap of VRAM by one or two rows sends them row by row. In Mesen PAL, a game busy for 40 lines of vertical blank no longer loses map writes on a jump, and misses no frame where game-side code missed one per jump; jumps take 3.28 ms on average instead of 3.97 ([large camera moves](docs/sdk/levels.md#large-camera-moves), [example](Examples/CameraJumps)).
- `Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors")` loads a PNG of square poses into a block that holds one pose at a time, without `[PoseSheet]`, and `PoseSheet.Draw(slot, x, y, pose, flipX: ...)` shows a pose: it queues the tiles of a new pose as `ShowPose` does and writes the sprites into the sprite table. A full queue keeps the pose shown; the next `Draw` tries again. `Draw(slot, x, y, pose, palette: ...)` and `SpriteImage.Draw(slot, x, y, frame, palette, ...)` draw with another sprite palette for this draw only, and `Palette.FillSpritePalette` makes a palette of one color, for a hit flash without a second copy of the tiles. In Mesen PAL, `Examples/AnimatedActors` gives the same OAM and VRAM transfers as its `[PoseSheet]` version on 260 frames, in 0.97 ms per frame on average instead of 1.14 ([animated sprites with LoadPoseBlock](docs/sdk/video.md#animated-sprites-with-loadposeblock)).

## 0.5.5

Games written for 0.5.4 build without changes.

- `Graphics.LoadSheet(fileName, frameSize, sharedPalette: "actors")` puts a sheet in a shared palette without `[PoseSheet]`: the compiler builds one palette from the exact colors of every sheet of the name in the project, rewrites their tiles, and sheets of one name loaded in a scene use one sprite palette. `[PoseSheet(SharedPalette)]` sheets and `LoadSheet` sheets can share a palette. The path and the name must be string constants; any other argument stops the build at the line of the call. It adds about 230 bytes of code to games that load sheets without it. Example in `Examples/SharedSheets` ([Shared palettes with LoadSheet](docs/sdk/video.md#shared-palettes-with-loadsheet)).
- `UniformActiveArea.SetActiveArea` costs less, most of all when the window jumps but still overlaps the previous one. An object that the window leaves on one axis is no longer tested, and an object that it reaches is tested only on the other axis. With 41 objects and a window of 256 × 224 pixels in Mesen PAL, a jump that crosses 12 objects per edge goes from 2.63 to 1.69 ms, steps of 1 to 4 pixels from 0.59 to 0.39 ms on average, and a jump between windows that do not overlap from 2.84 to 2.40 ms. `Bench\UniformActiveArea\UniformActiveArea.ps1` measures these cases and checks every query ([UniformActiveArea](docs/sdk/gameplay.md#uniformactivearea)).

## 0.5.4

Games written for 0.5.3 build without changes.

- `UniformActiveArea` tracks objects of one size in a scrolling window, as `ActiveArea` does: `Set(id, x, y)`, `Remove(id)`, `SetActiveArea`, then the visible and exited IDs. One sorted list per axis halves the cost of diagonal scrolling and of jumps to another window, for 48 bytes of RAM per ID instead of 64 ([UniformActiveArea](docs/sdk/gameplay.md#uniformactivearea), [example](Examples/VisibleObjects)).
- `[PoseSheet(..., SharedPalette = "name")]`: sheets of one name share a 16-color palette that the compiler builds from their exact colors, keeping the indexes of `KeepColorIndexes` sheets and skipping `ReservedColorIndexes`. `Load` and `LoadBlock` give them a single sprite palette, and `PoseSheet.Palette` can be set to draw with another one ([shared palettes](docs/sdk/video.md#pose-sheets), [example](Examples/SharedPalettes)).
- `PoseSheet.Write` no longer overwrites the heap pointer: an array created after a `Write` could overlap one created before it.

## 0.5.3

Games written for 0.5.2 build without changes.

- `[PoseSheet]` declares a PNG of poses and its layout: pose size, sprite size, pose order. The compiler converts it in memory and writes the tiles into the ROM in VRAM order, with no `.bin` file and no script. `PoseSheet.Load` keeps every pose in VRAM; `PoseSheet.LoadBlock` keeps one pose in a shared block. With `Transitions`, such as `"8-12, 0-7, 0"`, the compiler also stores the tile runs that change between consecutive poses, loop return included, and `ShowPose` queues only those. `KeepColorIndexes` keeps the color indexes of an indexed PNG, so that sheets can share a palette. `PoseSheet.Write` places the sprites of a pose in a `SpriteBatch` ([pose sheets](docs/sdk/video.md#pose-sheets), [example](Examples/PoseSheets)).

## 0.5.2

Games written for 0.5.1 build without changes.

- `SpriteBatch` updates a group of consecutive sprite slots in one native pass: commands that stay in place from frame to frame, one `Apply` per frame, with the camera offset and off-screen culling done in 65816 code. The Mushroom Quest jump trail goes from 8.1 to 1.4 ms in its worst frame ([sprite batches](docs/sdk/video.md#sprite-batches)).

## 0.5.1

Games written for 0.5.0 build without changes.

- `Resources` accepts any file. An LDtk level, a Tiled map or a JSON file placed there no longer stops the build with "Accepted extensions": the compiler reads it by its path when the code uses it. A `.txt` file becomes a text map only when the code asks for its `.map`, so notes or other text files can stay there too, and an unused text map no longer takes ROM space.

## 0.5.0

Games written for 0.4.1 build without changes. The SDK now carries nullable annotations: a project with `<Nullable>enable</Nullable>` may get new warnings where a lookup can return nothing, such as `Graphics.LoadImage` or `LdtkEntities.Get`.

### C# language

- Structs, as locals, parameters, fields, return values and arrays. A struct is stored as its fields, without allocation.
- Generic classes, with `FixedList<T>`, a list with a fixed capacity.
- Refused C# is reported at its source line, with an `SNES0xx` error code ([list](docs/sdk/build.md#compilation-errors)).

### Generated code

- Faster code: short branches, direct page, fewer stack round trips, 32-bit results without the stack, faster array access.
- Static frames shared between methods never active together, which uses less work RAM.
- A cartridge budget report (`snes-budget.json`), the size of each method (`snes-code.json`) and Mesen debugger labels (`.mlb`) next to the ROM.

### Gameplay

- `CollisionGrid` with LDtk tile tags, one-way platforms, slopes with height profiles, path collision queries.
- `Camera2D`, `Subpixel` fixed-point movement, `ActiveArea` for objects that follow the camera.
- `GameMath`: angles, distances, square root and speeds in integers.
- `GameRandom`, seeded, with bounded draws.
- `GameClock`: the same durations in PAL and NTSC, missed frames caught up.
- `IndexPool` for reusable object slots.

### Input

- `InputActions`: buttons bound to named actions, with repeat.
- SNES mouse and multitap (five players).

### Video and sprites

- `SpriteRange`, `Metasprite`, `AnimationClip`, dynamic sprites that keep one frame in VRAM, reserved sprite tile ranges.
- `VideoScene` layouts, `ScreenFade`, `ColorMath` and windows, `RasterEffect` with HDMA tables.
- Mode 7 camera with rotation, zoom and perspective tables.
- A transfer queue sent during the vertical blank, and `Video.LoadPackedVram` for compressed VRAM data.
- Ownership checks for DMA channels, sprite slots and video memory.

### Text

- Text windows with word wrap, pagination and progressive display.
- Custom fonts with French characters, and message catalogs in several languages.
- `Tilemap.WriteNumber` and number fields without allocation.

### Levels

- LDtk: composed layers, auto-tiles, 16-bit cells, tile tags, streaming of rows and columns for two-axis cameras.
- `TiledLayer`: one tile layer of a Tiled map (`.tmj`).
- `EditableTilemap`: tile changes kept per map.

### Audio

- Hardware ADSR envelopes, stereo panning, separate music and sound effect volumes.
- Sound effects on one or two voices, with priorities.
- Scene audio banks loaded quickly with a resident driver.
- Echo with a reserved audio RAM budget.
- Errors for audio RAM overflow and badly aligned WAV loops.

### Storage and hardware

- Versioned SRAM saves with backup slots that survive an interruption.
- `Packed`: files compressed in ROM, expanded into work RAM arrays.
- `MemoryView`: bounded windows on ROM and work RAM.
- Constant hardware addresses compiled to direct accesses, and named hardware sequences.
- MSU-1: recorded tracks and data stream.
- FastROM LoROM profile.

### Resources

- Exact size and overflow reported for ROM resources too large to fit.
- PNG and LDtk palette errors reported at the pixel and the tile.

### Documentation

- The SDK reference is split into pages by area, with a section on writing fast code.
- A map of the repository for contributors ([ARCHITECTURE.md](docs/ARCHITECTURE.md)).

## 0.4.1 and earlier

See the history of the repository.
