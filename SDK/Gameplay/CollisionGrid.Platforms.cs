// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

// Queries named after what a platform game asks: is there a floor under the feet, can the hero drop through the
// platform it stands on, can a jump slip past the corner of a ceiling. They run on MoveX, MoveY and MoveYOneWay and
// keep their fast paths. The grid is the solid grid; platforms, when given, is a grid of one-way platforms.
public sealed partial class CollisionGrid
{
    int cornerShift;

    /// <summary>Horizontal shift that the last MoveUp applied to slip past the corner of a ceiling, in pixels: negative to
    /// the left, positive to the right, 0 when it applied none. Add it to the left edge of the hitbox.</summary>
    public int CornerShift => cornerShift;

    /// <summary>Returns the distance from the feet of a hitbox down to the first floor within maxDistance pixels: the top
    /// of a solid cell of this grid, or of a cell of platforms. 0 when the hitbox already stands on a floor, -1 when there
    /// is no floor within maxDistance.</summary>
    /// <param name="x">Left edge of the hitbox in pixels.</param>
    /// <param name="y">Top edge of the hitbox in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="maxDistance">Largest distance searched, in pixels, from 0.</param>
    /// <param name="platforms">Grid of one-way platforms, or null for none.</param>
    /// <param name="ignoreTop">World Y of a platform top to drop through, as MoveYOneWay takes it, or -1.</param>
    public int FindFloor(int x, int y, int width, int height, int maxDistance, CollisionGrid? platforms = null, int ignoreTop = -1)
    {
        if (maxDistance < 0 || width <= 0 || height <= 0 || size == 0) return -1;
        int reach = maxDistance + 1;
        int floor = MoveY(x, y, width, height, reach);
        if (platforms != null && floor > 0)
        {
            int top = platforms.MoveYOneWay(x, y, width, height, reach, ignoreTop);
            if (top < floor) floor = top;
        }
        return floor > maxDistance ? -1 : floor;
    }

    /// <summary>Returns the allowed downward travel of a hitbox, as far as dy: solid cells of this grid stop it, and so do
    /// the tops of platforms that it crosses, except the top at ignoreTop. A platform or a solid floor below the ignored one
    /// still stops it in the same move. Upward travel is returned unchanged; use MoveUp to rise.</summary>
    /// <param name="x">Left edge of the hitbox in pixels.</param>
    /// <param name="y">Top edge of the hitbox in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="dy">Requested downward travel, such as the fall speed.</param>
    /// <param name="platforms">Grid of one-way platforms, or null for none.</param>
    /// <param name="ignoreTop">World Y of the platform top the hitbox drops through, from DropThroughTop, or -1.</param>
    public int MoveDown(int x, int y, int width, int height, int dy, CollisionGrid? platforms = null, int ignoreTop = -1)
    {
        if (dy <= 0) return dy;
        int allowed = MoveY(x, y, width, height, dy);
        if (platforms != null && allowed > 0)
        {
            int top = platforms.MoveYOneWay(x, y, width, height, allowed, ignoreTop);
            if (top < allowed) allowed = top;
        }
        return allowed;
    }

    /// <summary>Returns the world Y of the platform top that a hitbox stands on when it can drop through it, -1 otherwise:
    /// when its feet rest on no platform, or when a solid cell of this grid also holds them. Pass the result to MoveDown and
    /// FindFloor as ignoreTop while the hitbox falls; once its feet are below that Y, the platform cannot stop it again, and
    /// the game can set ignoreTop back to -1.</summary>
    /// <param name="x">Left edge of the hitbox in pixels.</param>
    /// <param name="y">Top edge of the hitbox in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="platforms">Grid of one-way platforms.</param>
    public int DropThroughTop(int x, int y, int width, int height, CollisionGrid platforms)
    {
        if (width <= 0 || height <= 0 || size == 0) return -1;
        if (MoveY(x, y, width, height, 1) == 0) return -1;
        if (platforms.MoveYOneWay(x, y, width, height, 1) != 0) return -1;
        return y + height;
    }

    /// <summary>Returns the allowed upward travel of a hitbox, as far as dy, against the solid cells of this grid. With a
    /// corner tolerance, a head that hits a ceiling with at most that many pixels of its width under it slips sideways out
    /// from under it, when the side is free and the rise goes further there: CornerShift then gives the shift to add to x.
    /// Downward travel is returned unchanged; use MoveDown to fall.</summary>
    /// <param name="x">Left edge of the hitbox in pixels.</param>
    /// <param name="y">Top edge of the hitbox in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="dy">Requested travel, negative to rise, such as the jump speed.</param>
    /// <param name="cornerTolerance">Largest shift tried on each side, in pixels, or 0 for none.</param>
    public int MoveUp(int x, int y, int width, int height, int dy, int cornerTolerance = 0)
    {
        cornerShift = 0;
        if (dy >= 0) return dy;
        int allowed = MoveY(x, y, width, height, dy);
        if (allowed == dy || cornerTolerance <= 0) return allowed;
        // Within a cell, only two shifts change the columns under the head: the one that brings the left edge to the
        // next line on the right, and the one that brings the right edge to the previous line on the left. A smaller
        // shift reads the same cells. The smaller of the two is tried first, the right one on a tie.
        int tolerance = cornerTolerance < size ? cornerTolerance : size - 1;
        int offset = x % size, end = (x + width) % size;
        if (offset < 0) offset += size;
        if (end < 0) end += size;
        int right = size - offset, left = end == 0 ? size : end;
        for (int pass = 0; pass < 2; pass++)
        {
            bool tryRight = (right <= left) == (pass == 0);
            int dx = tryRight ? right : -left;
            if ((tryRight ? right : left) > tolerance) continue;
            if (MoveX(x, y, width, height, dx) != dx) continue;
            int rise = MoveY(x + dx, y, width, height, dy);
            if (rise < allowed)
            {
                cornerShift = dx;
                return rise;
            }
        }
        return allowed;
    }
}
