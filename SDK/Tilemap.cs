// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A scrolling Mode 1 background made from square PNG tiles. Instances share the console's BG1 layer and VRAM allocation; load the active instance before drawing.</summary>
public sealed class Tilemap
{
    internal static int ActiveMapEnd;
    internal static int FontLayers;
    internal static int BackdropLayers;
    internal static void ResetLayout()
    {
        EditableTilemap.Active = null;
        ActiveMapEnd = 0;
        FontLayers = 0;
        BackdropLayers = 0;
    }

    const int TilesBase = 0x2000;
    const int MapBase = 0x4000;
    const int FirstTile = 96; // Reserve the first 96 characters for an optional ASCII font.
    readonly int cellPixels;
    int cellsPerPage, pages, tileCount, mapBlocks, textMap, cameraX, maxCamera, columns;
    int originalIds, cameraY, mapRows, maxCameraY;
    bool fontLoaded;
    TilemapStream? stream;
    int FirstGraphic => cellPixels == 16 ? 128 : FirstTile;
    int FontOffset => cellPixels == 16 ? 32 : 0;

    /// <summary>Creates a tilemap using a single square cell size.</summary>
    /// <param name="tileSize">Cell width and height in pixels: 8 or 16. Load returns false for other sizes.</param>
    public Tilemap(int tileSize)
    {
        cellPixels = tileSize;
    }

    static void Address(int word)
    {
        Bus.Write8(Registers.VMAIN, 128);
        Bus.Write8(Registers.VMADDL, word);
        Bus.Write8(Registers.VMADDH, word >> 8);
    }

    static void Clear(int word, int bytes)
    {
        Address(word);
        // DMA repeats the zero terminator of the empty ROM string on both VRAM ports.
        int zero = Graphics.ReadInt32(Text.GetDescriptor("") + 20);
        Dma.Configure(1, 9, 0x18, zero, bytes);
        Dma.Transfer(2);
    }

    /// <summary>Loads the atlas into BG1 using palette 1. Call while the screen is blank. Uses VRAM words $2000 through $3FFF for graphics and pages starting at $4000.</summary>
    /// <param name="png">Path to a PNG containing complete square tiles of the configured size in row order.</param>
    /// <param name="screenCount">Number of 256-pixel map pages to reserve, from 1 to 16.</param>
    public bool Load(string png, int screenCount) => LoadAtlas(Graphics.GetDescriptor(png), screenCount);

    internal bool LoadAtlas(int descriptor, int screenCount)
    {
        if (VideoScene.BlocksSdkBackgrounds || (cellPixels != 8 && cellPixels != 16)) return false;
        if (screenCount < 1 || screenCount > 16) return false;

        int kind = Bus.Read8(descriptor + 24);
        if (kind != 1 && kind != 8) return false;
        int width = Graphics.ReadInt32(descriptor + 60);
        int height = Graphics.ReadInt32(descriptor + 64);
        int mask = cellPixels - 1;
        if ((width & mask) != 0 || (height & mask) != 0) return false;
        int characters = Graphics.ReadInt32(descriptor + 4) >> 5;
        if ((characters == 0 && kind != 8) || characters > 512 - FirstGraphic) return false;
        EditableTilemap.Active = null;
        ReadAtlasIds(descriptor);
        int source = Graphics.ReadInt32(descriptor);
        if (cellPixels == 16)
            LoadLargeTiles(source, width, height);
        else if (characters != 0)
            Video.LoadVram(source, TilesBase + FirstGraphic * 16, characters * 32);
        Video.LoadPalette(Graphics.ReadInt32(descriptor + 8), 16, 32);
        cellsPerPage = 256 / cellPixels;
        stream = null;
        SetLayerRows(32);
        cameraY = 0;
        pages = screenCount;
        maxCamera = (pages - 1) * 256;
        columns = pages * cellsPerPage;
        mapBlocks = cellPixels == 16 ? (pages + 1) >> 1 : pages;
        textMap = cellPixels == 16 ? MapBase + mapBlocks * 1024 : MapBase;
        ActiveMapEnd = MapBase + mapBlocks * 1024;
        FontLayers = 0;
        BackdropLayers = 0;
        fontLoaded = false;
        Ppu.SetMode(1, cellPixels == 16 ? 1 : 0);
        Bus.Write8(Registers.BG12NBA, cellPixels == 16 ? 0x22 : 0x02);
        // Entry zero must be transparent, including the three adjacent characters in large mode.
        Clear(TilesBase, cellPixels == 16 ? 18 * 32 : 32);
        Clear(MapBase, mapBlocks * 2048);
        SetCamera(0);
        return true;
    }

    internal void ReadAtlasIds(int descriptor)
    {
        int characters = Graphics.ReadInt32(descriptor + 4) >> 5;
        tileCount = cellPixels == 16 ? characters >> 2 : characters;
        originalIds = Bus.Read8(descriptor + 24) == 8 ? Graphics.ReadInt32(descriptor + 68) : 0;
    }

    internal bool LoadColumns(int atlas, TilemapStream source, int worldColumns)
    {
        if (!LoadAtlas(atlas, 2)) return false;
        stream = source;
        SetLayerRows(source.Rows);
        columns = worldColumns;
        pages = (columns * cellPixels + 255) >> 8;
        maxCamera = columns * cellPixels - 256;
        if (maxCamera < 0) maxCamera = 0;
        Ppu.SetTilemap(0, MapBase, mapBlocks == 2 ? 1 : 0);
        SetCamera(0);
        return true;
    }

    // A native 16x16 entry selects N, N+1, N+16 and N+17. Transfer contiguous
    // runs directly from the existing PNG resource, with eight large tiles per VRAM strip.
    void LoadLargeTiles(int start, int width, int height)
    {
        int source = start;
        int columns = width >> 4;
        int index = 0;
        for (int row = 0; row < height >> 4; row++)
        {
            for (int col = 0; col < columns;)
            {
                int run = 8 - (index & 7);
                if (run > columns - col) run = columns - col;
                int dest = TilesBase + (LargeCharacter(index) << 4);
                int bytes = run << 6;
                Video.LoadVram(source + (col << 6), dest, bytes);
                Video.LoadVram(source + ((columns + col) << 6), dest + 256, bytes);
                col += run;
                index += run;
            }
            source = source + (columns << 7);
        }
    }

    static int LargeCharacter(int index) => 128 + ((index >> 3) << 5) + ((index & 7) << 1);

    int TileEntry(int id) => 0x0400 | (cellPixels == 16 ? LargeCharacter(id - 1) : FirstTile + id - 1);

    static int CellAddress(int col, int row) => MapBase + ((col >> 5) << 10) + (row << 5) + (col & 31);

    // The importer has already validated this nonempty cell on a resident BG1 map.
    internal void DrawLayerTile(int col, int row, int id, int flip)
    {
        WriteMapEntry(CellAddress(col, row), TileEntry(id) | (flip << 14));
    }

    /// <summary>Clears the reserved pages and draws a row-major array during forced blank. Zero clears a cell and 1 is the top-left atlas tile.</summary>
    /// <param name="map">Tile IDs indexed by row and column, within the reserved 256 by 256 pixel pages.</param>
    public void Draw(byte[,] map)
    {
        if (pages == 0) return;
        int rows = map.GetLength(0);
        int width = map.GetLength(1);
        if (stream != null)
        {
            for (int col = 0; col < columns; col++)
                for (int row = 0; row < stream.Rows; row++)
                {
                    int id = row < rows && col < width ? map[row, col] : 0;
                    WriteTile(col, row, PackedId(id));
                }
            return;
        }
        Clear(MapBase, mapBlocks * 2048);
        for (int row = 0; row < rows && row < mapRows; row++)
            for (int col = 0; col < width && col < pages * cellsPerPage; col++)
            {
                int id = map[row, col];
                if (id != 0) SetTile(col, row, id);
            }
    }

    /// <summary>Replaces one map cell during forced or vertical blank. Streamed layers retain edits when a cell leaves the screen.</summary>
    /// <param name="col">World column in map cells.</param>
    /// <param name="row">World row in map cells.</param>
    /// <param name="id">One-based source atlas index, or zero to erase. An LDtk layer can reuse any tile placed in that layer.</param>
    public void SetTile(int col, int row, int id)
    {
        int slot = PackedId(id);
        if (id == 0 || slot != 0) WriteTile(col, row, slot);
    }

    internal TilemapStream? Stream => stream;

    internal int DisplayEntry(int id, bool streamed)
    {
        if (id == 0) return streamed ? 0 : 0x0400;
        int slot = PackedId(id);
        return slot == 0 ? -1 : TileEntry(slot);
    }

    internal void DrawDisplayEntry(int col, int row, int entry)
    {
        int physical = col;
        if (stream != null)
        {
            if (!stream.Contains(col, row)) return;
            physical = col & (2 * cellsPerPage - 1);
        }
        WriteMapEntry(CellAddress(physical, row & 31), entry);
    }

    // Imported layers retain their public atlas IDs. Only explicitly edited cells need this lookup.
    int PackedId(int id)
    {
        if (id <= 0) return 0;
        if (originalIds == 0) return id <= tileCount ? id : 0;
        int low = 1, high = tileCount;
        while (low <= high)
        {
            int mid = (low + high) >> 1;
            int source = Graphics.ReadInt32(originalIds + mid * 4);
            if (source == id) return mid;
            if (source < id) low = mid + 1;
            else high = mid - 1;
        }
        return 0;
    }

    void WriteTile(int col, int row, int id)
    {
        if (col < 0 || col >= columns || row < 0 || row >= mapRows) return;
        int entry = id == 0 ? 0x0400 : TileEntry(id);
        int physical = col;
        if (stream != null)
        {
            if (id == 0) entry = 0;
            if (!stream.SetEntry(col, row, entry)) return;
            physical = col & (2 * cellsPerPage - 1);
        }
        WriteMapEntry(CellAddress(physical, row & 31), entry);
    }

    static void WriteMapEntry(int address, int entry)
    {
        Address(address);
        Bus.Write8(Registers.VMDATAL, entry);
        Bus.Write8(Registers.VMDATAH, entry >> 8);
    }

    /// <summary>Scrolls BG1 horizontally. On a streamed LDtk layer, uploads the entering columns or the destination view after a jump. Call at the start of vertical blank or during forced blank.</summary>
    /// <param name="pixels">Camera position in world pixels.</param>
    public void SetCamera(int pixels) => SetCamera(pixels, 0);

    internal void SetLayerRows(int rows)
    {
        mapRows = rows;
        maxCameraY = rows * cellPixels - 224;
        if (maxCameraY < 0) maxCameraY = 0;
    }

    internal void SetDimensions(int width, int height)
    {
        columns = width;
        maxCamera = width * cellPixels - 256;
        if (maxCamera < 0) maxCamera = 0;
        SetLayerRows(height);
    }

    /// <summary>Scrolls BG1 to a world position, clamped to the map and the 256 by 224 viewport.</summary>
    /// <param name="x">Horizontal offset in pixels.</param>
    /// <param name="y">Vertical offset in pixels.</param>
    public void SetCamera(int x, int y)
    {
        if (pages == 0) return;
        cameraY = y <= 0 ? 0 : y > maxCameraY ? maxCameraY : y;
        int camera = x;
        if (camera < 0) camera = 0;
        if (camera > maxCamera) camera = maxCamera;
        if (stream != null)
        {
            if (mapRows > 32) stream.MoveWindow(camera, cameraY);
            else stream.Move(camera);
            cameraX = camera;
            Ppu.SetScroll(0, camera & 511, cameraY - 1);
            return;
        }
        Position(camera, true);
    }

    void Position(int pixels, bool scroll)
    {
        cameraX = pixels;
        int block = cellPixels == 16 ? pixels >> 9 : pixels >> 8;
        int offset = cellPixels == 16 ? pixels & 511 : pixels & 255;
        Ppu.SetTilemap(0, MapBase + block * 1024, scroll && block + 1 < mapBlocks ? 1 : 0);
        Ppu.SetScroll(0, offset, cameraY - 1);
        if (fontLoaded && cellPixels == 16)
        {
            int page = pixels >> 8;
            Ppu.SetTilemap(1, textMap + page * 1024, scroll && page + 1 < pages ? 1 : 0);
            Ppu.SetScroll(1, pixels & 255, -1);
        }
    }

    /// <summary>Displays one 256-pixel screen without scrolling.</summary>
    /// <param name="page">Zero-based screen number.</param>
    public void ShowPage(int page)
    {
        if (page < 0 || page >= pages) return;
        if (stream != null) SetCamera(page << 8);
        else { cameraY = 0; Position(page * 256, false); }
    }

    /// <summary>Loads the project font. Large mode uses BG2 for text; enable BG2 when displaying it.
    /// Returns false on a streamed layer or if the extra text map does not fit in the reserved VRAM region.</summary>
    /// <param name="png">PNG with 96 consecutive 8 by 8 glyphs starting at a transparent space.</param>
    public bool LoadFont(string png)
    {
        int requiredLayers = cellPixels == 16 ? Layer.BG2 | Layer.BG3 : Layer.BG3;
        if (stream != null || (BackdropLayers & requiredLayers) != 0 || pages == 0 || (cellPixels == 16 && mapBlocks + pages > 16)) return false;
        if (Graphics.ReadInt32(Graphics.GetDescriptor(png) + 4) != 96 * 32) return false;
        if (!Graphics.LoadBackground(png, TilesBase + FontOffset * 16, 0)) return false;
        if (cellPixels == 16 && !fontLoaded) Clear(textMap, pages * 2048);
        FontLayers = requiredLayers;
        fontLoaded = true;
        SetCamera(cameraX, cameraY);
        return true;
    }

    /// <summary>Writes text up to the right edge of its page during forced or vertical blank.</summary>
    /// <param name="column">World column in 8-pixel characters.</param>
    /// <param name="row">Character row from 0 to 31.</param>
    /// <param name="text">Text using the project font repertoire.</param>
    public void WriteText(int column, int row, string text)
    {
        if (!fontLoaded || column < 0 || column >= pages * 32) return;
        Text.WriteTiles(textMap + (column >> 5) * 1024, column & 31, row, text, FontOffset, cellPixels == 16 ? 32 : 0);
    }

    /// <summary>Writes one font tile during VBlank or forced blank.</summary>
    /// <param name="column">World column in 8-pixel characters.</param>
    /// <param name="row">Character row from 0 to 31.</param>
    /// <param name="glyph">Zero-based index in the loaded font (0 to 95).</param>
    public void WriteGlyph(int column, int row, int glyph)
    {
        if (!fontLoaded || column < 0 || column >= pages * 32 || row < 0 || row >= 32 ||
            glyph < 0 || glyph >= 96) return;
        int address = textMap + (column >> 5) * 1024 + row * 32 + (column & 31);
        WriteMapEntry(address, glyph + FontOffset + (cellPixels == 16 ? 0x2000 : 0));
    }

    /// <summary>Replaces a rectangular text field during forced blank. Wraps at spaces, honors LF or CRLF and pads unused cells with spaces. An empty string clears the window.</summary>
    /// <param name="column">World column in 8-pixel characters.</param>
    /// <param name="row">First character row on the page.</param>
    /// <param name="width">Window width in characters, within a single 32-column page.</param>
    /// <param name="height">Number of character rows, within the 32-row page.</param>
    /// <param name="text">Project-encoded message with optional line breaks. Long words split across rows.</param>
    /// <returns>False for invalid bounds or an unloaded font. Excess text is clipped in a valid window.</returns>
    public bool WriteWindow(int column, int row, int width, int height, string text)
        => WriteWindowPage(column, row, width, height, text, 0) >= 0;

    /// <summary>Writes one page of a wrapped message during forced blank.</summary>
    /// <param name="column">World column in 8-pixel characters.</param>
    /// <param name="row">First character row.</param>
    /// <param name="width">Window width within one 32-column page.</param>
    /// <param name="height">Number of rows within the 32-row page.</param>
    /// <param name="text">The same message for each page.</param>
    /// <param name="offset">Zero for the first page, then the positive offset returned for this message.</param>
    /// <returns>The next byte offset, zero after the final page, or -1 for an invalid window or offset.</returns>
    public int WriteWindowPage(int column, int row, int width, int height, string text, int offset = 0)
    {
        if (!fontLoaded || column < 0 || column >= pages * 32 || row < 0 || row >= 32 ||
            width <= 0 || width > 32 - (column & 31) || height <= 0 || height > 32 - row) return -1;
        int descriptor = Text.GetDescriptor(text);
        if (offset < 0 || offset > Graphics.ReadInt32(descriptor + 16)) return -1;
        int start = Text.DisplayAddress(descriptor);
        int source = start + offset;
        int address = textMap + (column >> 5) * 1024 + row * 32 + (column & 31);
        int first = FontOffset;
        int attributes = cellPixels == 16 ? 32 : 0;
        for (int line = 0; line < height; line++)
        {
            int count = Text.LineLength(source, width);
            Address(address);
            for (int i = 0; i < width; i++)
            {
                int glyph = first;
                if (i < count) glyph += Bus.Read8(source + i) - 32;
                Bus.Write8(Registers.VMDATAL, glyph);
                Bus.Write8(Registers.VMDATAH, attributes);
            }
            source = Text.NextLine(source + count);
            address += 32;
        }
        return Bus.Read8(source) == 0 ? 0 : source - start;
    }

    /// <summary>Writes a fixed-width signed decimal field using the loaded font during forced blank or VBlank.</summary>
    /// <param name="column">World column in 8-pixel characters.</param>
    /// <param name="row">Character row from 0 to 31.</param>
    /// <param name="value">Signed 32-bit value to display.</param>
    /// <param name="width">Width in characters. The field must fit on one page.</param>
    /// <param name="zeroPad">Place zeros after the sign instead of spaces before it.</param>
    /// <returns>False for an invalid field or if the value overflows the width. Overflow fills the field with '#'.</returns>
    public bool WriteNumber(int column, int row, int value, int width, bool zeroPad = false)
    {
        if (!fontLoaded || column < 0 || column >= pages * 32) return false;
        return Text.WriteNumberTiles(textMap + (column >> 5) * 1024, column & 31, row,
            value, width, zeroPad, FontOffset, cellPixels == 16 ? 32 : 0);
    }
}
