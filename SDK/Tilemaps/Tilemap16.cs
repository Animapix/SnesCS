// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>A horizontally scrolling Mode 1 background made from 16 by 16 pixel PNG tiles.</summary>
public static class Tilemap16
{
    static readonly Tilemap Map = new Tilemap(16);

    /// <summary>Loads the atlas into BG1 using palette 1. Call while the screen is blank. Uses VRAM words $2000 through $3FFF for graphics and pages starting at $4000.</summary>
    /// <param name="png">Path to a PNG containing complete 16 by 16 pixel tiles in row order.</param>
    /// <param name="tilesPerRow">Number of 16-pixel tiles across the PNG.</param>
    /// <param name="screenCount">Number of 256-pixel map pages to reserve, from 1 to 16.</param>
    public static bool Load(string png, int tilesPerRow, int screenCount)
    {
        int descriptor = Graphics.GetDescriptor(png);
        return Bus.Read8(descriptor + 24) == 1 && tilesPerRow > 0 &&
            Graphics.ReadInt32(descriptor + 60) / 16 == tilesPerRow && Map.Load(png, screenCount);
    }

    /// <summary>Clears the reserved pages and draws a row-major array during forced blank. Zero clears a cell and 1 is the top-left atlas tile.</summary>
    /// <param name="map">Tile IDs indexed by row and column, up to 16 rows and 16 columns per reserved page.</param>
    public static void Draw(byte[,] map) => Map.Draw(map);

    /// <summary>Replaces one visible map cell during forced or vertical blank.</summary>
    /// <param name="col">World column in 16-pixel cells.</param>
    /// <param name="row">World row in 16-pixel cells.</param>
    /// <param name="id">One-based atlas index, or zero to erase.</param>
    public static void SetTile(int col, int row, int id) => Map.SetTile(col, row, id);

    /// <summary>Scrolls BG1 horizontally. Call during vertical blank.</summary>
    /// <param name="pixels">Camera position in world pixels.</param>
    public static void SetCamera(int pixels) => Map.SetCamera(pixels);

    /// <summary>Displays one map page without scrolling.</summary>
    /// <param name="page">Zero-based screen number.</param>
    public static void ShowPage(int page) => Map.ShowPage(page);

    /// <summary>Loads an optional ASCII font into BG palette 0 during forced blank.</summary>
    /// <param name="png">PNG with 96 consecutive 8 by 8 glyphs starting at space. The space glyph must be transparent.</param>
    public static bool LoadFont(string png) => Map.LoadFont(png);

    /// <summary>Writes ASCII text up to the right edge of its page during forced or vertical blank.</summary>
    /// <param name="column">World column in 8-pixel characters.</param>
    /// <param name="row">Character row from 0 to 31.</param>
    /// <param name="text">Printable ASCII text.</param>
    public static void WriteText(int column, int row, string text) => Map.WriteText(column, row, text);
}
