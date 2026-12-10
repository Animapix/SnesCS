// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

public sealed partial class CollisionGrid
{
    bool landed;

    /// <summary>True when the last MoveYSlopes call left the feet on a surface.</summary>
    public bool Landed => landed;

    /// <summary>Moves the feet of a hitbox down onto the floors of a slope grid. Each nonzero cell value selects a height
    /// profile: heights[(value - 1) × cellSize + column] is the height of the floor in pixels above the bottom of the cell,
    /// for each pixel column of the cell, from 0 (no floor) to cellSize. A value beyond the table is a full cell.
    /// The point at the bottom center of the hitbox decides. A floor up to one cell above the feet lifts them, so that
    /// walking into a rising slope climbs it. Upward travel is unrestricted.</summary>
    /// <param name="x">Left edge of the hitbox in pixels, after the horizontal move.</param>
    /// <param name="y">Top edge of the hitbox in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="dy">Requested vertical travel, for example the fall speed. Positive moves down.</param>
    /// <param name="heights">Height profiles, cellSize bytes per cell value from 1.</param>
    /// <param name="snap">Extra pixels searched below the travel, so that a hitbox walking down a slope stays on it.
    /// Pass 0 while jumping or falling, a few pixels while on the ground.</param>
    public int MoveYSlopes(int x, int y, int width, int height, int dy, byte[] heights, int snap = 0)
    {
        landed = false;
        if (width <= 0 || height <= 0 || size == 0) return 0;
        if (dy < 0) return dy;
        int foot = x + (width >> 1);
        if (foot < 0 || foot >= columns * size) return dy;
        int col = foot / size;
        int column = foot - col * size;
        int feet = y + height;
        int top = feet - size;
        int bottom = feet + dy + (snap > 0 ? snap : 0);
        if (bottom < 0) return dy;
        int row = top < 0 ? 0 : top / size;
        int last = bottom / size;
        if (last >= rows) last = rows - 1;
        int profiles = heights.Length;
        for (; row <= last; row++)
        {
            int value = CellValue(row, col);
            if (value == 0) continue;
            int index = (value - 1) * size + column;
            int floor = index < profiles ? heights[index] : size;
            if (floor == 0) continue;
            if (floor > size) floor = size;
            int surface = (row + 1) * size - floor;
            if (surface < top || surface > bottom) continue;
            landed = true;
            return surface - feet;
        }
        return dy;
    }
}
