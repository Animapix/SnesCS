// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>A manually painted LDtk tile layer backed by read-only cartridge memory.</summary>
public sealed class LdtkLayer
{
    readonly int cells, atlas, tags, tagStride;
    int cachedTagName, cachedTileBits;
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
            cells = Graphics.ReadInt32(p);
            atlas = Graphics.ReadInt32(p + 4);
            Rows = Graphics.ReadInt32(p + 8);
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
        if (row < 0 || column < 0 || row >= Rows || column >= Columns) return 0;
        return Bus.Read8(cells + row * Columns + column);
    }

    /// <summary>Returns whether the tile at this position carries the named LDtk tileset tag. Empty cells, out-of-range positions and unknown tags return false.</summary>
    /// <param name="row">Zero-based vertical position in tiles.</param>
    /// <param name="column">Zero-based horizontal position in tiles.</param>
    /// <param name="tag">Case-sensitive enum value identifier as written in LDtk.</param>
    public bool HasTag(int row, int column, string tag)
    {
        if (tags == 0) return false;
        int tile = GetTile(row, column) - 1;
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

    /// <summary>Loads the referenced PNG and paints BG1 during forced blank. Returns true on success.</summary>
    public bool Draw()
    {
        if (atlas == 0 || !Map.LoadAtlas(atlas, (Columns * TileSize + 255) / 256)) return false;
        int source = cells;
        for (int row = 0; row < Rows; row++)
            for (int col = 0; col < Columns; col++)
            {
                int id = Bus.Read8(source++);
                if (id != 0) Map.SetTile(col, row, id);
            }
        return true;
    }
}
