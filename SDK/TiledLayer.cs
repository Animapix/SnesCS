// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A tile layer of a Tiled map (.tmj) backed by read-only cartridge memory. The compiler converts the layer
/// into the same ROM data as an LDtk layer, so drawing, scrolling and tags behave like LdtkLayer.</summary>
public sealed class TiledLayer
{
    readonly LdtkLayer layer;
    /// <summary>Number of tile rows.</summary>
    public readonly int Rows;
    /// <summary>Number of tile columns.</summary>
    public readonly int Columns;
    /// <summary>Width and height of a tile in pixels.</summary>
    public readonly int TileSize;
    /// <summary>The BG1 map used to draw and scroll this layer.</summary>
    public readonly Tilemap Map;

    /// <summary>Opens a tile layer packed into the ROM by the compiler.</summary>
    /// <param name="resource">A literal project-relative path and the case-sensitive name of a top-level tile layer,
    /// e.g. Levels/room.tmj#Ground.</param>
    public TiledLayer(string resource)
    {
        layer = new LdtkLayer(resource);
        Rows = layer.Rows;
        Columns = layer.Columns;
        TileSize = layer.TileSize;
        Map = layer.Map;
    }

    /// <summary>Returns the tile number in the tileset plus 1. Empty and out-of-range cells return zero.</summary>
    /// <param name="row">Zero-based vertical position in tiles.</param>
    /// <param name="column">Zero-based horizontal position in tiles.</param>
    public int GetTile(int row, int column) => layer.GetTile(row, column);

    /// <summary>Tells whether the tile has the tag: its class, or a bool property set to true in Tiled.</summary>
    /// <param name="row">Zero-based vertical position in tiles.</param>
    /// <param name="column">Zero-based horizontal position in tiles.</param>
    /// <param name="tag">Class or property name, case-sensitive.</param>
    public bool HasTag(int row, int column, string tag) => layer.HasTag(row, column, tag);

    /// <summary>Loads the graphics used by this layer and initializes BG1 during forced blanking. Returns true if
    /// loading succeeds.</summary>
    public bool Draw() => layer.Draw();
}
