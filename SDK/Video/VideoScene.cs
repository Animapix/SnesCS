// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A reusable video memory layout and its ROM transfers. Prepare once, then load it during scene transitions.</summary>
public sealed class VideoScene
{
    // VRAM words and CGRAM colors occupy adjacent, disjoint ranges in the planner only.
    const int Colors = 0x8000;
    internal static VideoScene? Active;
    readonly int[] starts, lengths, sources, bytes;
    readonly int[] tileBases = new int[4], mapSettings = new int[4];
    int used, layers;
    bool usesSdkBackgrounds;
    bool usesSdkSprites;
    internal SpriteImage?[]? spriteImages;
    // Images of LoadSheet calls with a shared palette, in loading order.
    internal SpriteImage?[]? sharedImages;
    internal static bool BlocksSdkSprites => Active != null && !Active.usesSdkSprites;
    internal static bool BlocksSdkBackgrounds => Active != null && !Active.usesSdkBackgrounds;

    /// <summary>Allocates storage once. Each tile range, map range or palette uses one entry.</summary>
    /// <param name="capacity">Maximum simultaneous reservations in this plan, from 1 to 256. Invalid values create an empty plan.</param>
    public VideoScene(int capacity = 16)
    {
        int entries = capacity >= 1 && capacity <= 256 ? capacity : 0;
        starts = new int[entries];
        lengths = new int[entries];
        sources = new int[entries];
        bytes = new int[entries];
    }

    /// <summary>Reserves words $2000 through $7FFF and BG colors 0 through 127 for the fixed Tilemap, LDtk, font and backdrop loaders. Uses two entries.</summary>
    public bool UseSdkBackgroundLayout()
    {
        if (Active == this) return false;
        if (usesSdkBackgrounds) return true;
        if (ReserveBackground(0x6000, 4096, 0x2000) < 0) return false;
        if (ReservePalette(128, 1, 0) < 0)
        {
            used--;
            return false;
        }
        usesSdkBackgrounds = true;
        return true;
    }

    /// <summary>Reserves the two OBJ pages and eight OBJ palettes for Graphics sprite loaders. Uses two entries. Reload the same assets in the same order on each visit.</summary>
    public bool UseSdkSpriteLayout()
    {
        if (Active == this) return false;
        if (usesSdkSprites) return true;
        if (ReserveSpriteTiles(512, 1, 0) < 0) return false;
        if (ReservePalette(128, 1, 128) < 0)
        {
            used--;
            return false;
        }
        usesSdkSprites = true;
        if (spriteImages == null) spriteImages = new SpriteImage[8];
        return true;
    }

    // An explicit base that overlaps a range already reserved in the plan: words, OBJ tiles or colors.
    static void Report(int at, int end)
    {
        if (at >= Colors) Ownership.Report(HardwareResource.Color, at - Colors, HardwareOwner.None);
        else if (end == 8192) Ownership.Report(HardwareResource.SpriteTile, at >> 4, HardwareOwner.None);
        else Ownership.Report(HardwareResource.VramWord, at, HardwareOwner.None);
    }

    int Reserve(int length, int alignment, int first, int low, int end)
    {
        if (Active == this || used >= starts.Length || length < 1 || length > end - low ||
            alignment < 1 || alignment > end - low || (alignment & (alignment - 1)) != 0 ||
            first < -1 || (first >= 0 && (first < low || (first & (alignment - 1)) != 0))) return -1;

        int start = first == -1 ? low : first;
        int i = 0;
        while (start <= end - length)
        {
            if (i == used)
            {
                starts[used] = start;
                lengths[used] = length;
                bytes[used] = 0;
                used++;
                return start;
            }
            int next = starts[i] + lengths[i];
            if (start < next && starts[i] < start + length)
            {
                if (first != -1)
                {
                    Report(start > starts[i] ? start : starts[i], end);
                    return -1;
                }
                start = (next + alignment - 1) & -alignment;
                i = 0;
            }
            else i++;
        }
        return -1;
    }

    /// <summary>Reserves BG character data. Automatic placement prefers VRAM above the SDK OBJ pages.</summary>
    /// <param name="words">Capacity in 16-bit VRAM words.</param>
    /// <param name="firstWord">Base aligned to 4096 words, or -1 for automatic placement.</param>
    public int ReserveTiles(int words, int firstWord = -1) => ReserveBackground(words, 4096, firstWord);

    /// <summary>Reserves consecutive 32 by 32 tilemap pages. Returns the VRAM word address or -1.</summary>
    /// <param name="pages">Number of 1024-word pages, from 1 to 32.</param>
    /// <param name="firstWord">Base aligned to 1024 words, or -1 for automatic placement.</param>
    public int ReserveMap(int pages, int firstWord = -1)
    {
        if (pages < 1 || pages > 32) return -1;
        return ReserveBackground(pages * 1024, 1024, firstWord);
    }

    int ReserveBackground(int words, int alignment, int firstWord)
    {
        if (firstWord == -1)
        {
            int high = Reserve(words, alignment, -1, 8192, Colors);
            if (high >= 0) return high;
        }
        return Reserve(words, alignment, firstWord, 0, Colors);
    }

    /// <summary>Reserves tiles in the SDK OBJ layout. Returns a tile index or -1.</summary>
    /// <param name="count">Number of consecutive 8 by 8 tiles.</param>
    /// <param name="alignment">Power-of-two alignment in tiles.</param>
    /// <param name="firstTile">Exact tile index from 0 to 511, or -1 for automatic placement.</param>
    public int ReserveSpriteTiles(int count, int alignment = 1, int firstTile = -1)
    {
        if (count < 1 || count > 512 || alignment < 1 || alignment > 512 || firstTile < -1 || firstTile > 511) return -1;
        int word = Reserve(count * 16, alignment * 16, firstTile == -1 ? -1 : firstTile * 16, 0, 8192);
        return word < 0 ? -1 : word >> 4;
    }

    /// <summary>Reserves consecutive CGRAM entries and returns the first color index or -1.</summary>
    /// <param name="count">Number of colors, from 1 to 256.</param>
    /// <param name="alignment">Power-of-two alignment in colors.</param>
    /// <param name="firstColor">Exact color index, or -1 for automatic placement.</param>
    public int ReservePalette(int count, int alignment = 1, int firstColor = -1)
    {
        if (firstColor < -1 || firstColor > 255) return -1;
        int start = Reserve(count, alignment, firstColor == -1 ? -1 : Colors + firstColor, Colors, Colors + 256);
        return start < 0 ? -1 : start - Colors;
    }

    /// <summary>Reserves one 16-color OBJ palette and returns its hardware palette number or -1.</summary>
    /// <param name="palette">Palette 0 to 7, or -1 for automatic placement in the upper half of CGRAM.</param>
    public int ReserveSpritePalette(int palette = -1)
    {
        if (palette < -1 || palette > 7) return -1;
        int start = Reserve(16, 16, palette < 0 ? -1 : Colors + 128 + palette * 16, Colors + 128, Colors + 256);
        return start < 0 ? -1 : (start - Colors - 128) >> 4;
    }

    int Find(int start, int words)
    {
        if ((usesSdkBackgrounds && (start == 0x2000 || start == Colors)) ||
            (usesSdkSprites && (start == 0 || start == Colors + 128))) return -1;
        for (int i = 0; i < used; i++)
            if (starts[i] == start && lengths[i] >= words) return i;
        return -1;
    }

    static bool ValidTransfer(int source, int size) =>
        source >= 0 && source <= 0xffffff && size > 0 && size <= 65536 &&
        (size & 1) == 0 && (source & 65535) <= 65536 - size;

    bool Bind(int start, int source, int size)
    {
        if (Active == this || !ValidTransfer(source, size)) return false;
        int id = Find(start, size >> 1);
        if (id < 0) return false;
        sources[id] = source;
        bytes[id] = size;
        return true;
    }

    /// <summary>Records a DMA transfer replayed on each Load. The data must fit the reservation and one source bank.</summary>
    /// <param name="firstWord">Start of a VRAM reservation in words. Multiply an OBJ tile index by 16.</param>
    /// <param name="source">24-bit source bus address.</param>
    /// <param name="byteCount">Even number of bytes.</param>
    public bool SetVramData(int firstWord, int source, int byteCount) =>
        firstWord >= 0 && firstWord < Colors && Bind(firstWord, source, byteCount);

    /// <summary>Records a CGRAM transfer replayed on each Load.</summary>
    /// <param name="firstColor">First index of a palette reservation.</param>
    /// <param name="source">Bus address of the packed BGR555 colors in a single bank.</param>
    /// <param name="byteCount">Two bytes per color.</param>
    public bool SetPaletteData(int firstColor, int source, int byteCount) =>
        firstColor >= 0 && firstColor < 256 && Bind(Colors + firstColor, source, byteCount);

    /// <summary>Binds a PNG's 4bpp background characters and 16-color palette to two reservations. Both bindings succeed together.</summary>
    /// <param name="fileName">Project-relative PNG path.</param>
    /// <param name="firstWord">First word of the reserved tile range.</param>
    /// <param name="firstColor">First entry of the reserved palette.</param>
    public bool SetImage(string fileName, int firstWord, int firstColor)
    {
        return BindImage(Graphics.GetDescriptor(fileName), firstWord, firstColor, 0);
    }

    /// <summary>Binds the compiler's padded OBJ layout of a PNG and its 16 colors. The OBJ layout must exist in the resource.</summary>
    /// <param name="fileName">Project-relative sprite PNG path.</param>
    /// <param name="firstTile">First reserved 8 by 8 OBJ tile, aligned for the sprite layout.</param>
    /// <param name="palette">Reserved OBJ palette number (0 to 7).</param>
    public bool SetSpriteImage(string fileName, int firstTile, int palette)
    {
        if (firstTile < 0 || firstTile > 511 || palette < 0 || palette > 7) return false;
        return BindImage(Graphics.GetDescriptor(fileName), firstTile * 16, 128 + palette * 16, 12);
    }

    bool BindImage(int p, int firstWord, int firstColor, int layout)
    {
        if (Active == this || firstWord < 0 || firstWord >= Colors || firstColor < 0 || firstColor > 240) return false;
        if (Bus.Read8(p + 24) != 1) return false;
        int size = Graphics.ReadInt32(p + layout + 4);
        int source = Graphics.ReadInt32(p + layout);
        int palette = Graphics.ReadInt32(p + 8);
        int tiles = Find(firstWord, size >> 1);
        int colors = Find(Colors + firstColor, 16);
        if (tiles < 0 || colors < 0 || !ValidTransfer(source, size) || !ValidTransfer(palette, 32)) return false;
        sources[tiles] = source;
        bytes[tiles] = size;
        sources[colors] = palette;
        bytes[colors] = 32;
        return true;
    }

    /// <summary>Records BG character and map bases for tiled modes 0 through 6.</summary>
    /// <param name="layer">Background index from 0 (BG1) to 3 (BG4).</param>
    /// <param name="tiles">Character base in VRAM words.</param>
    /// <param name="map">Map base in VRAM words.</param>
    /// <param name="size">PPU map size code, from 0 to 3.</param>
    public bool SetBackground(int layer, int tiles, int map, int size = 0)
    {
        if (Active == this || layer < 0 || layer > 3 || size < 0 || size > 3 ||
            tiles < 0 || tiles >= Colors || (tiles & 4095) != 0 ||
            map < 0 || map >= Colors || (map & 1023) != 0 || tiles == map ||
            Find(tiles, 1) < 0 || Find(map, size == 0 ? 1024 : size == 3 ? 4096 : 2048) < 0) return false;
        tileBases[layer] = tiles >> 12;
        mapSettings[layer] = ((map >> 8) | size);
        layers |= 1 << layer;
        return true;
    }

    /// <summary>Blanks the display, replaces the active layout, hides old sprites and replays its transfers. Select layers and brightness after loading.</summary>
    public void Load()
    {
        BlankAndHideSprites();
        Graphics.ResetSceneMemory();
        Active = this;
        Ppu.SetSpriteSizes(Ppu.CurrentSpriteSizes);
        Tilemap.ResetLayout();
        for (int i = 0; i < used; i++)
        {
            if (bytes[i] == 0) continue;
            if (starts[i] >= Colors) Video.LoadPalette(sources[i], starts[i] - Colors, bytes[i]);
            else Video.LoadVram(sources[i], starts[i], bytes[i]);
        }
        Bus.Write8(Registers.BG12NBA, tileBases[0] | (tileBases[1] << 4));
        Bus.Write8(Registers.BG34NBA, tileBases[2] | (tileBases[3] << 4));
        for (int bg = 0; bg < 4; bg++)
            if ((layers & (1 << bg)) != 0)
            {
                Bus.Write8(0x2107 + bg, mapSettings[bg]);
                Ppu.SetScroll(bg, 0, 0);
            }
    }

    /// <summary>Releases this scene's active video memory ownership under forced blank. Its plan can be loaded again.</summary>
    public void Release()
    {
        if (Active != this) return;
        BlankAndHideSprites();
        Tilemap.ResetLayout();
        Graphics.ResetSceneMemory();
        Active = null;
    }

    static void BlankAndHideSprites()
    {
        Video.ForceBlank();
        Ppu.SetScreens(0, 0);
        for (int slot = 0; slot < 128; slot++) Graphics.HideSprite(slot);
    }

    /// <summary>Releases this scene if active and clears its declarations. Reuses all allocated planning storage.</summary>
    public void Clear()
    {
        Release();
        usesSdkSprites = false;
        usesSdkBackgrounds = false;
        used = 0;
        layers = 0;
        for (int i = 0; i < 4; i++) tileBases[i] = 0;
    }
}
