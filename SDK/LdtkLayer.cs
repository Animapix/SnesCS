// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A painted or rule-generated LDtk tile layer backed by read-only cartridge memory.</summary>
public sealed class LdtkLayer
{
    readonly int originalIds, rowTable, displayColumns, displayRows, flips, atlas, tags, tagStride, wideCells;
    int cachedTagName, cachedTileBits;
    TilemapStream? stream;
    /// <summary>Number of tile rows.</summary>
    public readonly int Rows;
    /// <summary>Number of tile columns.</summary>
    public readonly int Columns;
    /// <summary>Width and height of a tile in pixels.</summary>
    public readonly int TileSize;
    /// <summary>The BG1 map used to draw and scroll this layer.</summary>
    public readonly Tilemap Map;

    /// <summary>Opens a layer packed into the ROM by the compiler.</summary>
    /// <param name="resource">A literal project-relative path and case-sensitive identifiers, e.g. Levels/World.ldtk#Level_0/Terrain.</param>
    public LdtkLayer(string resource)
    {
        int p = Graphics.GetDescriptor(resource);
        if (Bus.Read8(p + 24) == 4)
        {
            originalIds = Graphics.ReadInt32(p);
            atlas = Graphics.ReadInt32(p + 4);
            Rows = Graphics.ReadInt32(p + 8);
            rowTable = Graphics.ReadInt32(p + 32);
            displayColumns = Graphics.ReadInt32(p + 36);
            flips = Graphics.ReadInt32(p + 40);
            wideCells = Graphics.ReadInt32(p + 44);
            displayRows = Graphics.ReadInt32(p + 48);
            Columns = Graphics.ReadInt32(p + 12);
            TileSize = Graphics.ReadInt32(p + 16);
            tags = Graphics.ReadInt32(p + 20);
            tagStride = Graphics.ReadInt32(p + 28);
        }
        Map = new Tilemap(TileSize);
    }

    /// <summary>Reads a one-based atlas ID from ROM. Empty and out-of-range cells return zero.</summary>
    /// <param name="row">Zero-based vertical position in tiles.</param>
    /// <param name="column">Zero-based horizontal position in tiles.</param>
    public int GetTile(int row, int column)
    {
        int slot = GetPackedTile(row, column);
        return slot == 0 ? 0 : Graphics.ReadInt32(originalIds + slot * 4);
    }

    int GetPackedTile(int row, int column)
    {
        if (row < 0 || column < 0 || row >= Rows || column >= Columns) return 0;
        int address = Graphics.ReadInt32(rowTable + row * 4);
        if (wideCells == 0) return Bus.Read8(address + column);
        address += column * 2;
        return Bus.Read8(address) | (Bus.Read8(address + 1) << 8);
    }

    /// <summary>Returns whether the tile at this position carries the named LDtk tileset tag. Empty cells, out-of-range positions and unknown tags return false.</summary>
    /// <param name="row">Zero-based vertical position in tiles.</param>
    /// <param name="column">Zero-based horizontal position in tiles.</param>
    /// <param name="tag">Case-sensitive enum value identifier as written in LDtk.</param>
    public bool HasTag(int row, int column, string tag)
    {
        if (tags == 0) return false;
        int tile = GetPackedTile(row, column) - 1;
        if (tile < 0) return false;
        int name = Text.GetDescriptor(tag);
        if (cachedTagName != name)
        {
            for (int record = tags; ; record += tagStride)
            {
                int candidate = Graphics.ReadInt32(record);
                if (candidate == 0) return false;
                if (candidate != name) continue;
                cachedTagName = name;
                cachedTileBits = record + 4;
                break;
            }
        }
        return (Bus.Read8(cachedTileBits + (tile >> 3)) & (1 << (tile & 7))) != 0;
    }

    /// <summary>Loads the atlas and initializes BG1 during forced blank. Layers over 32 rows stream on both axes. Shorter layers wider than 4096 pixels stream columns. Returns true on success.</summary>
    public bool Draw() => DrawTo(Map);

    internal int Atlas => atlas;
    internal bool Streamed => displayColumns != 0;

    internal bool DrawTo(Tilemap destination)
    {
        if (VideoScene.BlocksSdkBackgrounds || atlas == 0) return false;
        if (displayColumns != 0)
        {
            if (stream == null) stream = new TilemapStream(displayColumns, displayRows, Columns, Rows, TileSize);
            else stream.Reset();
            return destination.LoadColumns(atlas, stream, Columns);
        }
        if (!destination.LoadAtlas(atlas, (Columns * TileSize + 255) / 256)) return false;
        destination.SetLayerRows(Rows);
        int cell = 0;
        for (int row = 0; row < Rows; row++)
        {
            int address = Graphics.ReadInt32(rowTable + row * 4);
            for (int col = 0; col < Columns; col++, cell++)
            {
                int id = Bus.Read8(address++);
                if (wideCells != 0) id |= Bus.Read8(address++) << 8;
                if (id == 0) continue;
                int flip = flips == 0 ? 0 : (Bus.Read8(flips + (cell >> 2)) >> ((cell & 3) * 2)) & 3;
                destination.DrawLayerTile(col, row, id, flip);
            }
        }
        return true;
    }
}
