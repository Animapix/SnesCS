// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Limits hitbox movement and tests point paths against nonzero grid cells. Coordinates are relative to the grid origin.</summary>
public sealed partial class CollisionGrid
{
    readonly byte[,]? cells;
    readonly LdtkIntGrid? imported;
    readonly int rows, columns, size;

    /// <summary>Uses the supplied grid directly. Later cell edits affect the next query.</summary>
    /// <param name="cells">Row-major collision cells. Zero is empty.</param>
    /// <param name="cellSize">Side of one square cell in pixels.</param>
    public CollisionGrid(byte[,] cells, int cellSize)
    {
        this.cells = cells;
        rows = cells.GetLength(0);
        columns = cells.GetLength(1);
        size = ValidSize(rows, columns, cellSize);
    }

    /// <summary>Uses the authored IntGrid values and cell size directly from the imported layer.</summary>
    /// <param name="grid">An LDtk IntGrid opened from the ROM.</param>
    public CollisionGrid(LdtkIntGrid grid)
    {
        imported = grid;
        rows = grid.Rows;
        columns = grid.Columns;
        size = ValidSize(rows, columns, grid.CellSize);
    }

    static int ValidSize(int rows, int columns, int size)
    {
        if (size <= 0) return 0;
        int limit = int.MaxValue / size;
        return rows <= limit && columns <= limit ? size : 0;
    }

    /// <summary>Returns the signed horizontal displacement allowed before touching a solid cell.</summary>
    /// <param name="x">Left edge in pixels.</param>
    /// <param name="y">Top edge in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="dx">Requested displacement. Positive moves right.</param>
    public int MoveX(int x, int y, int width, int height, int dx) =>
        Sweep(x, width, y, height, dx, true);

    /// <summary>Returns the signed vertical displacement allowed before touching a solid cell.</summary>
    /// <param name="x">Left edge in pixels, including any horizontal move already applied.</param>
    /// <param name="y">Top edge in pixels.</param>
    /// <param name="width">Hitbox width in pixels.</param>
    /// <param name="height">Hitbox height in pixels.</param>
    /// <param name="dy">Requested displacement. Positive moves down.</param>
    public int MoveY(int x, int y, int width, int height, int dy) =>
        Sweep(y, height, x, width, dy, false);

    static int AddExtent(int position, int extent) =>
        position > int.MaxValue - extent ? int.MaxValue : position + extent;

    int Sweep(int origin, int extent, int across, int breadth, int delta, bool horizontal)
    {
        if (delta == 0 || extent <= 0 || breadth <= 0 || size == 0) return 0;
        int count = horizontal ? columns : rows;
        int span = horizontal ? rows : columns;
        if (count == 0 || span == 0) return delta;

        // Start at the first face the leading edge can enter, clipped to the map.
        int cell, distance, direction;
        if (delta > 0)
        {
            int front = AddExtent(origin, extent);
            cell = front <= 0 ? 0 : (front - 1) / size + 1;
            if (cell >= count) return delta;
            int face = cell * size;
            if (front <= face - delta) return delta;
            distance = face - front;
            direction = 1;
        }
        else
        {
            if (origin <= 0) return delta;
            int end = origin / size;
            if (end > count) end = count;
            cell = end - 1;
            distance = end * size - origin;
            if (cell < 0 || distance <= delta) return delta;
            direction = -1;
        }

        int lastPixel = AddExtent(across, breadth - 1);
        if (lastPixel < 0) return delta;
        int first = across <= 0 ? 0 : across / size;
        int last = lastPixel / size;
        if (last >= span) last = span - 1;
        if (first > last) return delta;

        while (true)
        {
            for (int i = first; i <= last; i++)
            {
                int row = horizontal ? i : cell;
                int col = horizontal ? cell : i;
                int value = imported == null ? cells![row, col] : imported.GetValue(row, col);
                if (value != 0) return distance;
            }
            cell += direction;
            if (cell < 0 || cell >= count) return delta;
            // Compare remaining travel before adding a full cell (including Int32 limits).
            if (direction > 0)
            {
                if (distance >= delta - size) return delta;
                distance += size;
            }
            else
            {
                if (distance <= delta + size) return delta;
                distance -= size;
            }
        }
    }
}
