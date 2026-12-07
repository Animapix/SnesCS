// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public sealed partial class CollisionGrid
{
    /// <summary>Limits downward travel against the tops of nonempty cells on a dedicated one-way grid.</summary>
    /// <param name="x">Left edge of the hitbox in pixels.</param>
    /// <param name="y">Top edge of the hitbox in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="dy">Requested vertical travel. Upward travel is unrestricted.</param>
    /// <param name="ignoreTop">World Y of a platform top to drop through, or -1 to use every top.</param>
    public int MoveYOneWay(int x, int y, int width, int height, int dy, int ignoreTop = -1)
    {
        if (width <= 0 || height <= 0 || size == 0) return 0;
        if (dy <= 0) return dy;
        int allowed = MoveY(x, y, width, height, dy);
        if (allowed == dy || ignoreTop < 0 || y + allowed + height != ignoreTop) return allowed;
        int skip = allowed + 1;
        return skip + MoveY(x, y + skip, width, height, dy - skip);
    }

    int CellValue(int row, int col) => imported == null ? cells![row, col] : imported.GetValue(row, col);

    // Collapse the entire exterior into one cell on either side of the grid.
    int SegmentCell(int pixel, int count) => pixel < 0 ? -1 : pixel >= count * size ? count : pixel / size;

    // Upper word of an unsigned 32 x 32 product using only supported Int32 operations.
    static int ProductHigh(int a, int b)
    {
        int loA = a & 65535, loB = b & 65535;
        int hiA = a >>> 16, hiB = b >>> 16;
        int middle = hiA * loB + ((loA * loB) >>> 16);
        return hiA * hiB + (middle >>> 16) + (((middle & 65535) + loA * hiB) >>> 16);
    }

    static int CompareCrossings(int xDistance, int dy, int yDistance, int dx)
    {
        if (((dx | dy) >>> 16) != 0)
        {
            int xHigh = ProductHigh(xDistance, dy), yHigh = ProductHigh(yDistance, dx);
            if (xHigh != yHigh) return (uint)xHigh < (uint)yHigh ? -1 : 1;
        }
        int xLow = xDistance * dy, yLow = yDistance * dx;
        return xLow == yLow ? 0 : (uint)xLow < (uint)yLow ? -1 : 1;
    }

    // The compiler walks WRAM bytes or banked ROM rows. Exterior cells are
    // checked separately. Only the ordering of two active axes needs an error.
    bool WalkCells(int col, int row, int endCol, int endRow, int sx, int sy,
        int error, int stepX, int stepY) => throw new System.PlatformNotSupportedException();

    /// <summary>Tests a moving point's straight segment against nonempty grid cells, including both endpoints.</summary>
    /// <param name="x0">Starting world X in pixels.</param>
    /// <param name="y0">Starting world Y in pixels.</param>
    /// <param name="x1">Ending world X in pixels.</param>
    /// <param name="y1">Ending world Y in pixels.</param>
    public bool HitsAlongPath(int x0, int y0, int x1, int y1)
    {
        if (size == 0 || rows == 0 || columns == 0) return false;
        int col = SegmentCell(x0, columns), endCol = SegmentCell(x1, columns);
        int row = SegmentCell(y0, rows), endRow = SegmentCell(y1, rows);
        if ((col == endCol && (col < 0 || col == columns)) ||
            (row == endRow && (row < 0 || row == rows))) return false;
        int sx = x1 >= x0 ? 1 : -1, sy = y1 >= y0 ? 1 : -1;
        int dx = sx > 0 ? x1 - x0 : x0 - x1, dy = sy > 0 ? y1 - y0 : y0 - y1;
        int nextX = sx > 0 ? (col + 1) * size - x0 : x0 - col * size;
        int nextY = sy > 0 ? (row + 1) * size - y0 : y0 - row * size;
        // For ordinary game coordinates both cross products fit in a signed word pair.
        // Advance their difference by addition instead of multiplying at every boundary.
        bool incremental = ((dx | dy | size) >>> 15) == 0 && col != endCol && row != endRow;
        int error = 0, stepX = 0, stepY = 0;
        if (incremental)
        {
            // Equal magnitudes have a common factor. Cancelling it preserves
            // all boundary comparisons, including exact corner crossings.
            if (dx == dy) { dx = 1; dy = 1; }
            error = nextX * dy - nextY * dx;
            stepX = size * dy;
            stepY = size * dx;
        }
        if (col == endCol || row == endRow ||
            (incremental && stepX <= 32767 && stepY <= 32767 && error >= -32768 && error <= 32767))
            return WalkCells(col, row, endCol, endRow, sx, sy, error, stepX, stepY);
        while (true)
        {
            if (col >= 0 && col < columns && row >= 0 && row < rows && CellValue(row, col) != 0) return true;
            if (col == endCol && row == endRow) return false;
            // Equal crossing times enter the diagonal cell, skipping side-only corner contacts.
            int order = col == endCol ? 1 : row == endRow ? -1 :
                incremental ? error : CompareCrossings(nextX, dy, nextY, dx);
            if (order <= 0) { col += sx; nextX += size; error += stepX; }
            if (order >= 0) { row += sy; nextY += size; error -= stepY; }
        }
    }
}
