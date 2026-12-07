// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A writable BG1 tilemap backed by a C# array or a ROM layer with a bounded edit table.</summary>
public sealed class EditableTilemap
{
    internal static EditableTilemap? Active;
    readonly LdtkLayer? layer;
    readonly byte[,]? cells;
    readonly int[,]? edits;
    readonly int atlas;
    readonly int tileSize;
    readonly Tilemap map;
    int count;

    /// <summary>Creates a tilemap backed by the supplied writable array. Tile changes update the array in place.</summary>
    /// <param name="png">Project-relative tile atlas path.</param>
    /// <param name="tileSize">Cell width and height in pixels, either 8 or 16.</param>
    /// <param name="cells">Nonempty resident map indexed by row and column, up to 32 rows and 16 screen widths.</param>
    public EditableTilemap(string png, int tileSize, byte[,] cells)
    {
        atlas = Graphics.GetDescriptor(png);
        this.tileSize = tileSize;
        this.cells = cells;
        map = new Tilemap(tileSize);
        map.ReadAtlasIds(atlas);
    }

    /// <summary>Creates a tilemap backed by an imported layer and reserves a bounded table of tile replacements.</summary>
    /// <param name="layer">Source layer containing the map layout and atlas.</param>
    /// <param name="capacity">Maximum number of distinct edited cells. Zero allows read-only use.</param>
    public EditableTilemap(LdtkLayer layer, int capacity)
    {
        this.layer = layer;
        atlas = layer.Atlas;
        map = new Tilemap(layer.TileSize);
        if (atlas != 0) map.ReadAtlasIds(atlas);
        edits = new int[capacity, 4];
    }

    /// <summary>Displays the current tile data on BG1 at camera origin zero. Call during forced blank. Returns false if loading fails.</summary>
    public bool Draw()
    {
        if (layer != null)
        {
            if (!layer.DrawTo(map)) return false;
            for (int i = 0; i < count; i++)
                map.DrawDisplayEntry(edits![i, 0], edits[i, 1], edits[i, 3]);
        }
        else
        {
            int width = cells!.GetLength(1);
            int height = cells.GetLength(0);
            if ((tileSize != 8 && tileSize != 16) || height < 1 || height > 32 ||
                width < 1 || width > 4096 / tileSize) return false;
            if (!map.LoadAtlas(atlas, (width * tileSize + 255) >> 8)) return false;
            map.SetDimensions(width, height);
            map.Draw(cells);
        }
        Active = this;
        return true;
    }

    /// <summary>Scrolls the displayed map and restores replacements on newly loaded strips during vertical or forced blank.</summary>
    /// <param name="x">Horizontal camera origin in world pixels.</param>
    /// <param name="y">Vertical camera origin in world pixels.</param>
    public void SetCamera(int x, int y = 0)
    {
        if (Active != this) return;
        var stream = map.Stream;
        if (stream == null || count == 0) { map.SetCamera(x, y); return; }
        int left = stream.first, right = stream.end, north = stream.top, south = stream.bottom;
        map.SetCamera(x, y);
        if (left == stream.first && right == stream.end && north == stream.top && south == stream.bottom) return;
        for (int i = 0; i < count; i++)
        {
            int col = edits![i, 0], row = edits[i, 1];
            if (col < left || col >= right || (stream.Rows > 32 && (row < north || row >= south)))
                map.DrawDisplayEntry(col, row, edits[i, 3]);
        }
    }

    bool Contains(int col, int row) => col >= 0 && row >= 0 &&
        (layer != null ? col < layer.Columns && row < layer.Rows :
            col < cells!.GetLength(1) && row < cells.GetLength(0));

    int Find(int col, int row)
    {
        for (int i = 0; i < count; i++)
            if (edits![i, 0] == col && edits[i, 1] == row) return i;
        return -1;
    }

    /// <summary>Reads the current tile ID, including edits, even before drawing. Returns zero outside the map.</summary>
    /// <param name="col">Zero-based world column.</param>
    /// <param name="row">Zero-based world row.</param>
    public int GetTile(int col, int row)
    {
        if (!Contains(col, row)) return 0;
        if (cells != null) return cells[row, col];
        int i = Find(col, row);
        return i < 0 ? layer!.GetTile(row, col) : edits![i, 2];
    }

    /// <summary>Stores one tile and updates BG1 if displayed. Edit a displayed map during forced or vertical blank. Returns false for invalid coordinates or IDs, or a full edit table.</summary>
    /// <param name="col">Zero-based world column.</param>
    /// <param name="row">Zero-based world row.</param>
    /// <param name="id">One-based atlas ID, or zero to clear the cell.</param>
    public bool SetTile(int col, int row, int id)
    {
        if (!Contains(col, row)) return false;
        int entry = map.DisplayEntry(id, layer != null && layer.Streamed);
        if (entry < 0) return false;
        if (cells != null)
        {
            if (id > 255) return false;
            if (Active == this) map.DrawDisplayEntry(col, row, entry);
            cells[row, col] = (byte)id;
            return true;
        }
        int i = Find(col, row);
        if (i < 0 && count == edits!.GetLength(0)) return false;
        if (Active == this) map.DrawDisplayEntry(col, row, entry);
        if (i < 0)
        {
            i = count++;
            edits![i, 0] = col;
            edits[i, 1] = row;
        }
        edits![i, 2] = id;
        edits[i, 3] = entry;
        return true;
    }
}
