// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

public static class Graphics
{
    internal static int GetDescriptor(string fileName) => throw new System.PlatformNotSupportedException();
    internal static int ReadInt32(int p) =>
        Bus.Read8(p) | (Bus.Read8(p+1)<<8) | (Bus.Read8(p+2)<<16) | (Bus.Read8(p+3)<<24);

    /// <summary>Loads PNG tiles into VRAM at the given word address and loads their 16 colors starting at colorIndex. Returns true if the tiles were loaded. Call during vertical blank or forced blank.</summary>
    /// <param name="fileName">Project-relative PNG path or the file name of a PNG in the project root or Resources folder.</param>
    /// <param name="vramWordAddress">Destination tile address in VRAM, measured in 16-bit words.</param>
    /// <param name="colorIndex">First palette entry for the 16 background colors.</param>
    public static bool LoadBackground(string fileName,int vramWordAddress,int colorIndex)
    {
        int p=GetDescriptor(fileName);
        if(VideoScene.BlocksSdkBackgrounds || Bus.Read8(p+24)!=1) return false;
        int size=ReadInt32(p+4);
        if(size==0) return false;
        if (VideoScene.Active != null && (vramWordAddress < 0x2000 || vramWordAddress > 0x8000 - (size >> 1) ||
            colorIndex < 0 || colorIndex > 112)) return false;
        Video.LoadVram(ReadInt32(p),vramWordAddress,size);
        Video.LoadPalette(ReadInt32(p+8),colorIndex,32);
        return true;
    }
    /// <summary>Loads a repeating PNG strip on BG2 or BG3 during forced blank, after the Mode 1 terrain. Returns null for incompatible images or layouts.</summary>
    /// <param name="fileName">Project-relative PNG path. Width must divide 256 and both dimensions must be multiples of eight.</param>
    /// <param name="layer">Layer.BG2 for up to fifteen opaque colors or Layer.BG3 for up to three.</param>
    /// <param name="top">Vertical position of the strip in screen pixels, within the 256-pixel map.</param>
    public static BackgroundLayer? LoadBackdrop(string fileName, int layer, int top = 0)
    {
        if (VideoScene.BlocksSdkBackgrounds || (layer != Layer.BG2 && layer != Layer.BG3)) return null;
        int p = GetDescriptor(fileName);
        if (Bus.Read8(p + 24) != 1) return null;
        int width = ReadInt32(p + 60);
        int height = ReadInt32(p + 64);
        if (width > 256 || (width & (width - 1)) != 0 || top < 0 || top > 256 - height) return null;

        bool isBg2 = layer == Layer.BG2;
        int source = ReadInt32(p + (isBg2 ? 68 : 72));
        int tileBase = isBg2 ? 0x6000 : 0x7000;
        if (source == 0 || Tilemap.ActiveMapEnd > tileBase || (Tilemap.FontLayers & layer) != 0) return null;
        int map = isBg2 ? 0x7C00 : 0x7800;
        int index = isBg2 ? 1 : 2;
        Video.LoadVram(source, tileBase, ReadInt32(p + 76) * (isBg2 ? 32 : 16));
        Video.LoadVram(ReadInt32(p + 80), map, 2048);
        // Keep color zero (the main backdrop color) and unrelated palettes intact.
        Video.LoadPalette(ReadInt32(p + 8) + 2, isBg2 ? 33 : 9, isBg2 ? 30 : 6);
        if (isBg2) Bus.Write8(Registers.BG12NBA, 0x62);
        else Bus.Write8(Registers.BG34NBA, 7);
        Ppu.SetTilemap(index, map, 0);
        Ppu.SetScroll(index, 0, -top - 1);
        Tilemap.BackdropLayers |= layer;
        return isBg2 ? BackdropHandles.BG2 : BackdropHandles.BG3;
    }

    static int legacyTileCount;
    static int nextPalette;

    /// <summary>Reserves contiguous OBJ tiles until a VideoScene takes ownership or the game restarts. Returns the first tile index or -1 on failure. Does not upload graphics.</summary>
    /// <param name="count">Number of consecutive 8 by 8 tiles, from 1 to 512.</param>
    /// <param name="alignment">Required starting tile alignment, a power of two from 1 to 512.</param>
    /// <param name="firstTile">Exact starting tile, or -1 to find the first aligned free range.</param>
    public static int ReserveSpriteTiles(int count, int alignment = 1, int firstTile = -1)
        => VideoScene.BlocksSdkSprites ? -1 : SpriteTileMemory.Reserve(count, alignment, firstTile);

    /// <summary>Loads a sheet of square frames that keeps only the drawn frame in VRAM, during forced blank. Frames are numbered across each PNG row. Returns null for incompatible dimensions, when the eight sprite palettes are used or when OBJ memory is full.</summary>
    /// <param name="fileName">Project-relative PNG path.</param>
    /// <param name="frameSize">Square frame width in pixels (8, 16, 32 or 64), matching the current sprite size pair.</param>
    public static DynamicSprite? LoadDynamicSprite(string fileName, int frameSize)
    {
        int descriptor = GetDescriptor(fileName);
        if (Bus.Read8(descriptor + 24) != 1 || nextPalette >= 8) return null;
        int width = ReadInt32(descriptor + 60);
        int height = ReadInt32(descriptor + 64);
        int kind = SpriteSizeKind(frameSize);
        if (kind == 0 || (width & (frameSize - 1)) != 0 || (height & (frameSize - 1)) != 0 || width > 2040) return null;
        int side = frameSize >> 3;
        int tile = ReserveSpriteBlock(side);
        if (tile < 0) return null;
        int count = 0;
        for (int top = 0; top < height; top += frameSize)
            for (int left = 0; left < width; left += frameSize) count++;
        var offsets = new int[count];
        // Byte offset of the top-left tile of each frame in the PNG tiles, 32 bytes per tile.
        count = 0;
        for (int top = 0; top < height; top += frameSize)
            for (int left = 0; left < width; left += frameSize) offsets[count++] = ((top * width) >> 1) + (left << 2);
        Video.LoadPalette(ReadInt32(descriptor + 8), 128 + nextPalette * 16, 32);
        return new DynamicSprite(offsets, ReadInt32(descriptor), width >> 3, side, tile, nextPalette++, kind == 2);
    }

    // 1 for the small size of the current pair, 2 for the large one, 0 for neither.
    internal static int SpriteSizeKind(int size)
    {
        int pair = Ppu.CurrentSpriteSizes;
        int small = pair < 0x60 ? 8 : pair < 0xA0 ? 16 : pair == 0xA0 ? 32 : 0;
        int big = pair == 0 ? 16 : pair == 0x20 || pair == 0x60 || pair == 0xE0 ? 32 : pair == 0xC0 ? 0 : 64;
        return size <= 0 ? 0 : size == big ? 2 : size == small ? 1 : 0;
    }

    internal static int ReserveSpriteBlock(int side) => VideoScene.BlocksSdkSprites ? -1 : SpriteTileMemory.ReserveBlock(side);

    internal static int ReserveSpriteRect(int width, int height, int side) =>
        VideoScene.BlocksSdkSprites ? -1 : SpriteTileMemory.ReserveRect(width, height, side);

    // Takes the next free sprite palette and loads 16 colors into it. Returns -1 when all eight are used.
    // ROM palette of each sprite palette taken by a shared-palette sheet, 0 for the others. Cleared with the scene.
    // Allocated by the first shared palette, so that games without one keep the same heap.
    static int[]? sharedPalettes;

    // Next free sprite palette, loaded with the 16 colors at the given ROM address. A shared palette already loaded in
    // this scene gives the same sprite palette again.
    internal static int TakeSpritePalette(int colors, bool shared = false)
    {
        if (shared)
        {
            if (sharedPalettes == null) sharedPalettes = new int[8];
            for (int i = 0; i < nextPalette; i++)
                if (sharedPalettes[i] == colors) return i;
        }
        if (nextPalette >= 8) return -1;
        Video.LoadPalette(colors, 128 + nextPalette * 16, 32);
        if (sharedPalettes != null) sharedPalettes[nextPalette] = shared ? colors : 0;
        return nextPalette++;
    }

    /// <summary>Uploads one square PNG as a drawable OBJ image during forced blank. Returns null for incompatible assets or insufficient space.</summary>
    /// <param name="fileName">Project-relative PNG path.</param>
    public static SpriteImage? LoadImage(string fileName) => LoadAsset(GetDescriptor(fileName), 0);

    /// <summary>Uploads a sheet during forced blank. Frames are numbered across each PNG row. Returns null for incompatible dimensions or insufficient OBJ memory.</summary>
    /// <param name="fileName">Project-relative PNG path.</param>
    /// <param name="frameSize">Square frame width in pixels (8, 16, 32 or 64), matching the current sprite size pair.</param>
    public static SpriteImage? LoadSheet(string fileName, int frameSize)
    {
        if (frameSize <= 0) return null;
        return LoadAsset(GetDescriptor(fileName), frameSize);
    }

    /// <summary>Loads a PNG of square poses into a block of OBJ tiles that holds one pose at a time, during forced blank, as
    /// PoseSheet.LoadBlock does for a [PoseSheet]: the compiler converts the PNG at build time, and Draw or ShowPose then
    /// sends the tiles of a new pose through the transfer queue. Poses are numbered left to right, then top to bottom. With
    /// sharedPalette, the sheet joins that shared palette, with LoadSheet and [PoseSheet] sheets of the same name.
    /// Returns null when the size does not match the current sprite size pair, when OBJ memory is full or when the eight
    /// sprite palettes are used.</summary>
    /// <param name="fileName">Project-relative PNG path, written as a string constant: the compiler reads the PNG.</param>
    /// <param name="frameSize">Side of a pose in pixels, 8, 16, 32 or 64, written as a number: one hardware sprite per pose.</param>
    /// <param name="sharedPalette">Name of a shared palette, written as a string constant, or null for a palette of its own.</param>
    public static PoseSheet? LoadPoseBlock(string fileName, int frameSize, string? sharedPalette = null) =>
        PoseSheet.LoadBlock(GetDescriptor(fileName));

    /// <summary>Loads a PNG of poses made of several hardware sprites, such as poses of 48 × 32 pixels cut into sprites of
    /// 16 × 16, and keeps every pose in OBJ memory, during forced blank. The compiler cuts the PNG at build time, as for a
    /// [PoseSheet]. Each sprite takes its own block of OBJ tiles, wherever one is free, so the sheet fits when OBJ memory
    /// has enough free tiles in all, even without one free area large enough. Drawing a pose then sends nothing to VRAM.
    /// Poses are numbered left to right, then top to bottom. Draw a pose with SpriteRange.TryDraw. Returns null when the
    /// sprite size does not match the current sprite size pair, when OBJ memory is full (the sheet then takes nothing)
    /// or when the eight sprite palettes are used.</summary>
    /// <param name="fileName">Project-relative PNG path, written as a string constant: the compiler reads the PNG.</param>
    /// <param name="poseWidth">Width of a pose in pixels, a multiple of spriteSize, written as a number.</param>
    /// <param name="poseHeight">Height of a pose in pixels, a multiple of spriteSize, written as a number.</param>
    /// <param name="spriteSize">Side of the square hardware sprites of a pose, 8, 16, 32 or 64, written as a number. A pose
    /// is cut into sprites left to right, then top to bottom.</param>
    /// <param name="sharedPalette">Name of a shared palette, written as a string constant, or null for a palette of its own.</param>
    public static PoseSheet? LoadPoses(string fileName, int poseWidth, int poseHeight, int spriteSize, string? sharedPalette = null) =>
        PoseSheet.LoadCompact(GetDescriptor(fileName));

    /// <summary>Uploads a sheet whose colors belong to a palette shared with other sheets, during forced blank. The compiler
    /// builds one 16-color palette from the exact SNES colors of every sheet of that name across the project, LoadSheet
    /// calls and [PoseSheet(SharedPalette = ...)] sheets alike, and rewrites their tiles for it. Sheets of one name loaded
    /// in the same scene use a single sprite palette. Returns null for incompatible dimensions, insufficient OBJ memory,
    /// or when no sheet of the name is loaded yet and the eight sprite palettes are used.</summary>
    /// <param name="fileName">Project-relative PNG path, written as a string constant: the compiler reads the PNG.</param>
    /// <param name="frameSize">Square frame width in pixels (8, 16, 32 or 64), matching the current sprite size pair.</param>
    /// <param name="sharedPalette">Name of the shared palette, written as a string constant.</param>
    public static SpriteImage? LoadSheet(string fileName, int frameSize, string sharedPalette)
    {
        if (frameSize <= 0) return null;
        int descriptor = GetDescriptor(fileName);
        int colors = ReadInt32(descriptor + 8);
        // The first sheet of the name in the scene loads the colors into the next sprite palette, the next ones reuse it.
        if (sharedPalettes == null) sharedPalettes = new int[8];
        for (int i = 0; i < nextPalette; i++)
            if (sharedPalettes[i] == colors) return LoadAsset(descriptor, frameSize, i);
        var image = LoadAsset(descriptor, frameSize);
        if (image != null) sharedPalettes[image.palette] = colors;
        return image;
    }

    // palette: the sprite palette of the sheet when its shared palette is already loaded, or -1 to load the colors into
    // the next sprite palette.
    static SpriteImage? LoadAsset(int descriptor, int requestedSize, int palette = -1)
    {
        int size = requestedSize;
        if (Bus.Read8(descriptor + 24) != 1 || (palette < 0 && nextPalette >= 8)) return null;
        int width = ReadInt32(descriptor + 60);
        int height = ReadInt32(descriptor + 64);
        if (size == 0)
        {
            if (width != height) return null;
            size = width;
        }
        int kind = SpriteSizeKind(size);
        if (kind == 0) return null;
        if (width % size != 0 || height % size != 0) return null;

        int side = size >> 3;
        int sourceColumns = width / size;
        int count = sourceColumns * (height / size);
        int columns = 128 / size;
        int layout = descriptor + (size == 32 ? 36 : 48);
        bool packed = size >= 32 && ReadInt32(layout + 4) != 0;
        if (!packed && sourceColumns < columns) columns = sourceColumns;
        if (count < 1 || columns < 1) return null;
        int firstTile = ReserveSpriteTiles(((count + columns - 1) / columns) * side * 16, side * 16);
        if (firstTile < 0) return null;
        int firstRow = firstTile >> 4;
        int sheetPalette = palette;
        if (palette < 0)
        {
            Video.LoadPalette(ReadInt32(descriptor + 8), 128 + nextPalette * 16, 32);
            sheetPalette = nextPalette++;
        }

        // A scene keeps the images it loads, in loading order, so that a new visit allocates nothing: an image of an
        // earlier visit, found by its first tile, comes before the first free entry.
        SpriteImage?[]? images = VideoScene.Active == null ? null : VideoScene.Active.spriteImages;
        int slot = 0;
        if (images != null)
            while (slot < 16 && images[slot] != null && images[slot]!.tiles[0] != firstTile) slot++;
        SpriteImage? image = images == null || slot == 16 ? null : images[slot];
        if (image != null && (image.Size != size || image.large != (kind == 2) ||
            image.tiles.Length != count || image.palette != sheetPalette)) image = null;
        var tiles = image == null ? new int[count] : image.tiles;
        int source = ReadInt32(descriptor);
        if (packed)
            Video.LoadVram(ReadInt32(layout), firstRow << 8, ReadInt32(layout + 4));
        else if (columns == sourceColumns)
        {
            int pitch = width * 4;
            for (int row = 0; row < height / 8; row++)
                Video.LoadVram(source + row * pitch, (firstRow + row) << 8, pitch);
        }
        for (int frame = 0; frame < count; frame++)
        {
            int tile = (firstRow + frame / columns * side) * 16 + frame % columns * side;
            tiles[frame] = tile;
            if (!packed && columns != sourceColumns)
            {
                int offset = (frame / sourceColumns * side * (width / 8) + frame % sourceColumns * side) * 32;
                for (int row = 0; row < side; row++)
                    Video.LoadVram(source + offset + row * width * 4, tile * 16 + row * 256, side * 32);
            }
        }
        if (image == null)
        {
            image = new SpriteImage(tiles, sheetPalette, kind == 2, size);
            if (images != null && slot < 16) images[slot] = image;
        }
        return image;
    }

    static int loadedFrameCount;
    static int loadedFrameSize;

    internal static void ResetSceneMemory()
    {
        SpriteTileMemory.Reset();
        legacyTileCount = 0;
        nextPalette = 0;
        if (sharedPalettes != null)
            for (int i = 0; i < 8; i++) sharedPalettes[i] = 0;
        loadedFrameCount = 0;
        loadedFrameSize = 0;
    }

    /// <summary>Number of frames in the currently loaded sprite sheet, or zero for an ordinary sprite.</summary>
    public static int FrameCount => loadedFrameCount;

    /// <summary>Hides an OBJ slot in the buffered sprite table. Repeated calls leave an already hidden slot alone.</summary>
    /// <param name="slot">Hardware sprite slot, from 0 to 127. Other values are ignored.</param>
    public static void HideSprite(int slot) => throw new System.PlatformNotSupportedException();

    /// <summary>Hides a sprite that lies entirely outside the 256 by 224 viewport and returns true when drawing can be skipped. Partially visible sprites are retained.</summary>
    /// <param name="slot">Hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Left edge in screen pixels, after subtracting the camera position.</param>
    /// <param name="y">Top edge in screen pixels.</param>
    /// <param name="width">Sprite width in pixels.</param>
    /// <param name="height">Sprite height in pixels.</param>
    public static bool CullSprite(int slot, int x, int y, int width, int height) => throw new System.PlatformNotSupportedException();

    /// <summary>Loads PNG sprite tiles at the start of VRAM and their palette at color index 128. Returns false if the resource has no sprite tiles. Call during vertical blank or forced blank.</summary>
    /// <param name="fileName">Project-relative PNG path, such as Graphics/hero.png, or the file name of a PNG in the project root or Resources folder.</param>
    public static bool LoadSprite(string fileName)
    {
        int p=GetDescriptor(fileName);
        if(Bus.Read8(p+24)!=1) return false;
        int size=ReadInt32(p+16);
        if(size==0) return false;
        return UploadSprite(p, ReadInt32(p+12), size, ReadInt32(p+28), ReadInt32(p+32));
    }

    /// <summary>Loads a PNG sheet of square frames, ordered left to right and then top to bottom. Call during forced or vertical blank. Returns false if the sheet does not fit the requested layout.</summary>
    /// <param name="fileName">Project-relative PNG path, or a PNG file name in the project root or Resources folder.</param>
    /// <param name="frameSize">Width and height of each frame in pixels. Use 32 for up to 16 frames or 64 for up to 4.</param>
    public static bool LoadSprite(string fileName, int frameSize)
    {
        if (frameSize != 32 && frameSize != 64) return false;
        int p = GetDescriptor(fileName);
        if (Bus.Read8(p+24) != 1) return false;
        int layout = p + (frameSize == 32 ? 36 : 48);
        int size = ReadInt32(layout+4);
        if (size == 0) return false;
        return UploadSprite(p, ReadInt32(layout), size, ReadInt32(layout+8), frameSize);
    }

    static bool UploadSprite(int descriptor, int tiles, int size, int frameCount, int frameSize)
    {
        int count = (size + 31) >> 5;
        if (legacyTileCount == 0 && nextPalette != 0) return false;
        if (count > legacyTileCount)
        {
            if (ReserveSpriteTiles(count - legacyTileCount, 1, legacyTileCount) < 0) return false;
            legacyTileCount = count;
        }
        if (nextPalette == 0) nextPalette = 1;
        Video.LoadVram(tiles, 0, size);
        Video.LoadPalette(ReadInt32(descriptor+8), 128, 32);
        loadedFrameCount = frameCount;
        loadedFrameSize = frameSize;
        return true;
    }
    /// <summary>Displays a frame of the loaded sprite sheet using the default 32/64 sprite size setting. Out-of-range frames are ignored.</summary>
    /// <param name="slot">Sprite slot, from 0 to 127.</param>
    /// <param name="x">Horizontal position in pixels.</param>
    /// <param name="y">Vertical position in pixels.</param>
    /// <param name="frame">Zero-based frame number, counted left to right and then top to bottom in the original PNG.</param>
    /// <param name="flipX">Mirror the sprite horizontally.</param>
    /// <param name="flipY">Mirror the sprite vertically.</param>
    public static void DrawSpriteFrame(int slot, int x, int y, int frame, bool flipX = false, bool flipY = false)
    {
        if (frame < 0 || frame >= loadedFrameCount) return;
        bool large = loadedFrameSize == 64;
        int tile = large ? (frame >> 1) * 128 + (frame & 1) * 8
                         : (frame >> 2) * 64 + (frame & 3) * 4;
        Ppu.SetSprite(slot, x, y, tile, 0, 3, flipX, flipY, large);
    }

    /// <summary>Places the first tile loaded by LoadSprite at pixel coordinates x and y. Reuse the same sprite slot (0 to 127) to move it.</summary>
    /// <param name="slot">Sprite slot to update, from 0 to 127. Reuse it to move the same sprite.</param>
    /// <param name="x">Horizontal position in pixels.</param>
    /// <param name="y">Vertical position in pixels.</param>
    /// <param name="flipX">Mirror the sprite horizontally.</param>
    /// <param name="flipY">Mirror the sprite vertically.</param>
    public static void DrawSprite(int slot, int x, int y, bool flipX = false, bool flipY = false) =>
        Ppu.SetSprite(slot, x, y, 0, 0, 3, flipX, flipY, false);
}
