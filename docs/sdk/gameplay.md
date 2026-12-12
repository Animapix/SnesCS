# Gameplay

[SDK reference](../SDK.md) · Collisions, camera, subpixel movement, game math, random numbers and active areas.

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

The routines are 65816 code, 744 bytes for the four of them, emitted only in games that call `GameMath`. `Angle` adds a 129-byte arc tangent table, `Distance` a 129-byte table, and the speeds use the 512-byte sine table shared with Mode 7 and raster waves. [Test](../../Tests/Gameplay/GameMath.cs.txt)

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

#### Platform queries

These four queries name what a platform game asks. They run on `MoveX`, `MoveY` and `MoveYOneWay` and keep their fast paths. Call them on the grid of solid cells and pass the grid of one-way platforms, or nothing when the level has none.

| Call | Result |
|---|---|
| `FindFloor(x, y, width, height, maxDistance, platforms = null, ignoreTop = -1)` | Distance from the feet down to the first floor, a solid cell or a platform top: 0 when the hitbox stands on it, -1 when no floor is within `maxDistance` pixels. |
| `MoveDown(x, y, width, height, dy, platforms = null, ignoreTop = -1)` | Allowed fall, as far as `dy`. Solid cells and platform tops stop it, except the top at `ignoreTop`. A platform below the ignored one still stops it in the same move. A negative `dy` comes back unchanged. |
| `DropThroughTop(x, y, width, height, platforms)` | World Y of the platform top the hitbox stands on, to pass as `ignoreTop`, or -1 when its feet are on no platform or a solid cell also holds them. |
| `MoveUp(x, y, width, height, dy, cornerTolerance = 0)` | Allowed rise, as far as `dy` (negative). With a tolerance, a head that catches the corner of a ceiling by at most that many pixels slips sideways when the side is free and the rise goes further there. `CornerShift` then gives the shift to add to `x`, 0 otherwise. A positive `dy` comes back unchanged. |

Before, with `MoveY` and `MoveYOneWay`:

```csharp
if (vy > 0)
{
    int fall = walls.MoveY(x, y, 12, 24, vy);
    int top = platforms.MoveYOneWay(x, y, 12, 24, fall, ignoreTop);
    if (top < fall) fall = top;
    y += fall;
}
bool onGround = walls.MoveY(x, y, 12, 24, 1) == 0 || platforms.MoveYOneWay(x, y, 12, 24, 1, ignoreTop) == 0;
if (onGround && down && walls.MoveY(x, y, 12, 24, 1) != 0) ignoreTop = y + 24;
```

After:

```csharp
if (vy > 0) y += walls.MoveDown(x, y, 12, 24, vy, platforms, ignoreTop);
if (vy < 0)
{
    y += walls.MoveUp(x, y, 12, 24, vy, cornerTolerance: 4);
    x += walls.CornerShift;
}
bool onGround = walls.FindFloor(x, y, 12, 24, 0, platforms, ignoreTop) == 0;
if (onGround && down) ignoreTop = walls.DropThroughTop(x, y, 12, 24, platforms);
// Once the feet are below the platform, the game sets ignoreTop back to -1.
if (ignoreTop >= 0 && y + 24 > ignoreTop) ignoreTop = -1;
```

`MoveUp` tries at most two shifts: within a cell, only the shift that brings the left edge to the next cell line on the right, and the one that brings the right edge to the previous line on the left, change the cells under the head. The smaller one goes first, the right one on a tie, and each one must pass `MoveX`, so a wall stops it. The tolerance stays below one cell. These queries do not move the hitbox and keep no state, except `CornerShift`, which takes 4 bytes per grid. They are not a character controller: speeds, jumps, gravity and the input stay in the game.

The [test](../../Tests/Gameplay/PlatformQueries.cs.txt) plays scripted falls, landings, drops and jumps into ceiling corners with a hitbox of 12 × 24 on cells of 8 pixels. The same game written with `MoveY`, `MoveYOneWay` and a loop over every shift by hand reaches the same position on every frame. Collision step per frame, in Mesen PAL, over 370 frames:

| Steps | By hand: average | Maximum | Queries: average | Maximum |
|---|---:|---:|---:|---:|
| Falls, landings, drops (210) | 0.73 ms | 1.82 ms | 0.78 ms | 1.93 ms |
| Jumps into corners, tolerance 4 (120) | 0.92 ms | 7.55 ms | 0.86 ms | 2.32 ms |
| Jumps, no tolerance (40) | 0.88 ms | 2.22 ms | 0.96 ms | 2.32 ms |

Each query adds about 0.05 to 0.09 ms of call to the `MoveY` and `MoveYOneWay` calls it makes. The corner test costs less than the loop over each pixel: the worst step, a head 4 pixels under a block with a wall on the other side, drops from 7.55 to 2.32 ms. A game that does not call them builds the same code, with 4 more bytes in each `CollisionGrid` object. [Test](../../Tests/Sections/platform-queries.ps1)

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

The [test](../../Tests/Gameplay/Slopes.cs.txt) walks a hitbox over a hill of 45° slopes and a 2:1 ramp, pixel by pixel to the right, then at 3 pixels per frame to the left, and compares each position with the expected ground. It also checks a fast fall, rises, the lift limit, the edges of the map and an LDtk IntGrid in ROM, which agrees with `MoveYOneWay` on full cells.

The compiler runs the call as 65816 code with the hardware divider and multiplier when the coordinates, sizes and travels are non-negative and below 65,536 and the cells measure 1 to 255 pixels; other calls run the C# body, with the same results. Measured in Mesen PAL on a grid of 8-pixel cells, call included, the time grows with the rows crossed by the search: 0.43 ms for a hitbox walking on the ground (fall of 2, snap of 4), 0.37 ms in the air with a fall of 2, 0.43 ms for 16 pixels, 0.63 ms for 64 pixels and 1.35 ms for 256 pixels, against 1.03, 0.80, 1.06, 1.86 and 4.86 ms for the C# body alone. 2,384 bytes of code and 84 bytes of variables, only in games that call it. The test compares both paths on a RAM grid and an LDtk grid in ROM.

## CollisionGroup

A group maps each identifier to an axis-aligned rectangle. All coordinates must use the same frame of reference. Changes take effect at once.

- `new CollisionGroup(capacity)` allocates 16 bytes of RAM per slot, plus the headers of the group and of the array. Identifiers go from zero to `capacity - 1`. All slots start empty.
- `Set(id, x, y, width, height)` adds a rectangle or replaces the one of this identifier. `x` and `y` are the top-left corner. A width or height less than or equal to zero frees the slot.
- `Remove(id)` frees the slot for immediate reuse. `Set` and `Remove` ignore identifiers outside the group.
- `int Find(x, y, width, height, start = 0)` searches from `start` inclusive and returns the first identifier that covers part of the requested area. Two edges that only touch make no contact. The result is `-1` when there is no contact, for an empty area or for a start outside the group.

To go through several contacts, run the same search again with `start = id + 1` after each result. The search walks through the slots in increasing order and stops at the first contact. The cost depends on the number of slots walked through. Queries and movements make no allocation.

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

## UniformActiveArea

The same service as [ActiveArea](#activearea) for objects that all have the same size, such as coins, enemies of one kind or tiles of a destructible wall. The API keeps the same shape, without the size in `Set`:

- `new UniformActiveArea(capacity, width, height)` allocates the arrays once, for IDs from 0 to `capacity - 1`, up to 1024. Every object is `width` × `height` pixels.
- `new UniformActiveArea(capacity, width, height, cellWidth, cellHeight)` does the same in [grid mode](#grid-mode).
- `Set(id, x, y)` registers or moves an object by its top left corner, in world pixels. A `Set` at the same place costs almost nothing. `Remove(id)` disables it; `Set` registers it again.
- `SetActiveArea(x, y, width, height)` computes the selection for the window. A partial overlap counts as visible; an object whose edge only touches the window's edge does not. A window with a width or height of zero or less is empty.
- `ActiveCount`, `GetActiveId(i)`, `ExitedCount` and `GetExitedId(i)` read the visible IDs and the IDs that left the selection since the previous query, removals included, as with ActiveArea.

As with ActiveArea, the class only keeps lists: drawing, collisions and game logic stay with the game. The arrays live on the SDK heap, with no WRAM address in the game: 48 bytes per ID of capacity, against 64 for ActiveArea.

Objects of one size keep the same order by left edge and by right edge, and by top edge and by bottom edge. The SDK keeps one sorted list per axis instead of two, and a cursor at each end of the window. Between two windows of the same size that overlap, it moves the cursors over the objects that the window edges cross, on each axis. An object that the window leaves on one axis is outside without further test; an object that the window reaches on one axis is tested only on the other one. A diagonal scroll costs about as much as a straight one. A jump to a window that does not overlap the previous one finds the cursors by binary search, then reads only the objects of the narrower band. A moved object moves in the lists by swapping with its neighbors, so an object that moves a few pixels costs little. `Set`, `Remove` and `SetActiveArea` run as 65816 code generated by the compiler.

Measured in Mesen PAL with 256 objects of 16 × 16 pixels in a 2048 × 1024 world, window of 320 × 288 pixels (the screen with a 32-pixel margin), call included. Both classes give the same lists.

| Case | ActiveArea | UniformActiveArea |
|---|---:|---:|
| Horizontal scroll of 2 pixels, average (worst) | 0.28 ms (0.84 ms) | 0.36 ms (0.56 ms) |
| Diagonal scroll of 2 and 1 pixels, average (worst) | 1.02 ms (1.68 ms) | 0.53 ms (0.69 ms) |
| Jump to a distant window, average | 8.5 ms | 3.9 ms |
| First query after registration | 10.6 ms | 8.6 ms |
| Same window, nothing moved | 0.09 ms | 0.09 ms |
| `Set` of an object moved 3 pixels | 0.63 ms | 0.55 ms |
| `Set` at the same place | 0.31 ms | 0.15 ms |
| Horizontal scroll after an object moved 3 pixels | 0.23 ms | 0.41 ms |
| Registration of the 256 objects | 3.78 s | 1.55 s |

UniformActiveArea halves the cost of diagonal scrolling and of jumps, and divides the worst diagonal frame by two. A pure horizontal scroll and a scroll after moves cost a little more than with ActiveArea, because of a fixed cost per query; they stay under 0.45 ms. In a game, the class adds about 4.3 KB of code, against about 14 KB for ActiveArea; a game that does not use it builds exactly as before. [Example](../../Examples/VisibleObjects) · [Test](../../Tests/Gameplay/UniformActiveArea.cs.txt)

A large move between windows that still overlap costs in proportion to the objects that the edges cross: about 60 µs per object, whether it enters, leaves or stays outside on the other axis. `Bench\UniformActiveArea\UniformActiveArea.ps1` measures it in Mesen PAL with 41 objects of 16 × 16 pixels in clusters and a window of 256 × 224 pixels, every query checked against a test of all objects:

| Case, SetActiveArea alone | 0.5.4 | Current |
|---|---:|---:|
| Jump from X=616 to X=755, 12 objects crossed per edge | 2.63 ms | 1.69 ms |
| Steps of 1 to 4 pixels, average (95th percentile) | 0.59 ms (0.69 ms) | 0.39 ms (0.46 ms) |
| Diagonal scroll of 2 and 1 pixels, average (95th percentile) | 0.67 ms (0.80 ms) | 0.55 ms (0.64 ms) |
| Jump between windows that do not overlap, average | 2.84 ms | 2.40 ms |

Reading the IDs adds about 60 to 80 µs per visible or exited ID in a game loop, which this class does not change. A binary search of the new cursors, followed by the objects between the old and new cursors without comparisons, was measured on the same cases: it is slower up to 24 to 32 objects crossed per edge, and at most 9 % faster beyond (80 per edge in a line of 256 objects), because most of the cost is the work on each crossed object, not the comparison. The walk stays incremental.

### Grid mode

When the objects sit on a grid, a scroll of a few pixels often changes nothing: the window edges stay between the same grid lines, and the same objects stay visible. In grid mode, the area works by cells and `SetActiveArea` returns at once in that case.

- `new UniformActiveArea(capacity, width, height, cellWidth, cellHeight)`: cells of `cellWidth` × `cellHeight` pixels, each a power of two from 1 to 16,384 (another value is rounded down to one).
- `Set(id, x, y)` rounds the position down to the corner of its cell, and the object covers `width` × `height` pixels from that corner. `Set` with another position in the same cell changes nothing.
- `SetActiveArea` gives the same active and exited IDs as an exact area given the rounded corners, with the same edges: an object that only touches the window is outside. `Set` in another cell, `Remove` and a new size are taken into account at the next query, even when the camera does not move. The order of the IDs is not specified, as before.
- While the window keeps its size, an axis on which each edge stays in the cell it was in at the latest computed query needs no work: the edges cross no object. When both axes are in that case, the query only tests the objects moved to another cell or removed since the previous query, and returns at once when there are none. Otherwise only the axes on which an edge changed cell move their cursors.

Two uses:

- Objects fixed on a grid, such as coins or blocks of 16 × 16 pixels on a grid of 16: `new UniformActiveArea(count, 16, 16, 16, 16)`. Their positions are already corners of cells: the selection is exactly the one of their rectangles.
- Objects that move, registered by the cell they stand in: an envelope covers the object anywhere in its cell, that is the cell size plus the object size minus one. For enemies of 16 × 16 pixels in columns of 32 pixels and rows of 16: `new UniformActiveArea(count, 32 + 16 - 1, 16 + 16 - 1, 32, 16)`. The game calls `Set` with the real position at every frame; the area only works when an enemy enters another cell. An enemy is active while its envelope meets the window, so a little before it is visible. For a larger margin, widen the window: `SetActiveArea(cameraX - 16, cameraY - 16, 256 + 32, 224 + 32)`.
- Enemies tracked by columns with their exact height: a cell height of 1 keeps the vertical position exact. For enemies of 16 × 16 pixels in columns of 32 pixels: `new UniformActiveArea(count, 32 + 16 - 1, 16, 32, 1)`. A horizontal scroll that keeps the columns of the edges then only tests the enemies that moved.

Before, a game had to round the positions itself, and every query computed the selection again:

```csharp
static readonly UniformActiveArea enemies = new UniformActiveArea(8, 47, 31);

enemies.Set(id, x & -32, y & -16);
enemies.SetActiveArea(cameraX - 16, cameraY - 16, 288, 256);
```

After:

```csharp
static readonly UniformActiveArea enemies = new UniformActiveArea(8, 47, 31, 32, 16);

enemies.Set(id, x, y);
enemies.SetActiveArea(cameraX - 16, cameraY - 16, 288, 256);
```

A query whose window edges change cell then finds the new cells of the edges on that axis. Grid mode therefore suits scrolls of a few pixels per frame. A game that jumps at every query pays that cost without the gain.

`Bench\UniformActiveArea\UniformActiveArea.ps1 -Game Grid -Reference <checkout of 0.5.6>` measures it in Mesen PAL with `Grid/Game.cs`: 41 coins of 16 × 16 pixels on a grid of 16 with a window of 256 × 224 pixels, then 12 walkers of 16 × 16 pixels that pace and bob, registered by cells of 32 × 16 pixels, then the same walkers by columns of 32 pixels with their exact height, with a margin of 16 pixels. The exact build is the same game with exact areas and positions rounded by the game. Each query of every build is checked against a test of every rectangle, and each grid query against an exact area: 3,795 queries, no difference. SetActiveArea alone, average / 95th percentile / maximum, for the exact build, grid mode in 0.5.6 and grid mode in 0.5.7:

| Case | Queries | Exact | Grid 0.5.6 | Grid 0.5.7 |
|---|---:|---:|---:|---:|
| Coins, steps of 1 to 4 pixels on X | 480 | 0.36 / 0.46 / 2.00 ms | 0.22 / 0.55 / 2.16 ms | 0.22 / 0.53 / 2.16 ms |
| Coins, steps of 1 to 4 pixels on Y | 576 | 0.37 / 0.49 / 2.09 ms | 0.23 / 0.61 / 2.25 ms | 0.22 / 0.56 / 2.24 ms |
| Coins, diagonal of 2 and 1 pixels | 200 | 0.50 / 0.62 / 1.29 ms | 0.35 / 0.78 / 1.44 ms | 0.29 / 0.58 / 1.25 ms |
| Coins, edges before, on and after the grid lines | 60 | 0.61 / 0.77 / 1.28 ms | 0.78 / 0.94 / 1.45 ms | 0.71 / 0.88 / 1.44 ms |
| Coins, jumps with overlap | 40 | 2.07 / 2.11 / 2.39 ms | 2.23 / 2.27 / 2.54 ms | 2.22 / 2.27 / 2.53 ms |
| Coins, jumps between disjoint windows | 40 | 2.20 / 2.27 / 2.27 ms | 2.35 / 2.42 / 2.42 ms | 2.35 / 2.41 / 2.41 ms |
| Coins, camera still, some removed or moved | 35 | 0.27 / 0.31 / 0.32 ms | 0.27 / 0.32 / 0.32 ms | 0.24 / 0.28 / 0.28 ms |
| Walkers, steps of 1 to 4 pixels | 640 | 0.39 / 0.48 / 0.59 ms | 0.30 / 0.54 / 0.65 ms | 0.25 / 0.52 / 0.67 ms |
| Walkers, diagonal | 200 | 0.50 / 0.61 / 0.65 ms | 0.38 / 0.74 / 0.79 ms | 0.28 / 0.61 / 0.80 ms |
| Walkers, jumps with overlap | 40 | 0.87 / 0.96 / 0.99 ms | 1.01 / 1.09 / 1.10 ms | 1.02 / 1.13 / 1.14 ms |
| Walkers, jumps between disjoint windows | 40 | 1.23 / 1.28 / 1.30 ms | 1.38 / 1.42 / 1.42 ms | 1.38 / 1.43 / 1.44 ms |
| Walkers, camera still, some change cell | 300 | 0.19 / 0.32 / 1.34 ms | 0.19 / 0.32 / 1.46 ms | 0.18 / 0.28 / 1.49 ms |
| Columns, steps of 1 to 4 pixels | 640 | 0.58 / 0.65 / 0.73 ms | 0.64 / 0.71 / 0.79 ms | 0.47 / 0.71 / 0.82 ms |
| Columns, diagonal | 200 | 0.70 / 0.78 / 0.86 ms | 0.81 / 0.90 / 0.97 ms | 0.69 / 0.88 / 0.96 ms |
| Columns, camera still | 300 | 0.45 / 0.52 / 1.19 ms | 0.46 / 0.52 / 1.31 ms | 0.42 / 0.48 / 1.36 ms |

The maximum of each case is its first query, which arrives from the end of the previous case. The 95th percentile of a scroll stays higher in grid mode than in the exact build, by 0.04 to 0.07 ms: a query whose edges change cell also finds the new cells. Columns with the exact height move at almost every frame, because the walkers bob: in 0.5.6 every query of that case computed the selection again, and now a horizontal scroll that keeps the columns only tests the moved walkers. Reading the visible and exited IDs after the query costs the same in all builds, from 0.31 to 0.37 ms for walkers and columns, 0.54 to 0.79 ms for coins after a scroll and 1.34 ms after a jump, on average. Grid mode adds about 730 bytes of code, only to a game that creates an area in grid mode, and each area takes 28 more bytes of RAM. In such a game, the exact areas take the same path: `Jump/Game.cs` with an area in grid mode added runs 0.40 ms per scroll step, against 0.42 ms in 0.5.6 and 0.39 ms without an area in grid mode. A game without an area in grid mode builds the same code as before. [Example](../../Examples/GridObjects) · [Test](../../Tests/Sections/gameplay.ps1)

## GameRandom

`new GameRandom(int seed = 1234)` creates an independent generator with eight bytes of state. All `int` seed values are accepted. Two instances that get the same seed and then the same calls produce the same sequence. To vary the games, the game can pass the number of frames elapsed before the first press on Start.

| Call | Result |
| --- | --- |
| `rnd.Next(maxExclusive)` | Integer from 0 inclusive to `maxExclusive` exclusive. Returns 0 if the bound is zero or negative. |
| `rnd.Next(minInclusive, maxExclusive)` | Integer from `minInclusive` inclusive to `maxExclusive` exclusive. Returns `minInclusive` if the range is empty. |

An empty range keeps the state. Each draw on a valid range advances the sequence, with no allocation. For a width that is a power of two, a single sample is enough. For other widths, the generator rejects the values outside the range to avoid bias.
