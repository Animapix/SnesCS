// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Declares a PNG of poses converted by the ROM compiler. Put it on a parameterless static int method:
/// the method returns the ROM address of the sheet, to pass to PoseSheet.Load or PoseSheet.LoadBlock.
/// The compiler reads the PNG, puts its tiles in VRAM order and writes them into the ROM; no file is generated.</summary>
/// <param name="fileName">PNG path relative to the project, such as Resources/Graphics/portal.png. Up to 15 opaque colors.</param>
/// <param name="poseWidth">Width of a pose in pixels, a multiple of SpriteSize.</param>
/// <param name="poseHeight">Height of a pose in pixels, a multiple of SpriteSize.</param>
[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class PoseSheetAttribute(string fileName, int poseWidth, int poseHeight) : System.Attribute
{
    public string FileName { get; } = fileName;
    public int PoseWidth { get; } = poseWidth;
    public int PoseHeight { get; } = poseHeight;
    /// <summary>Side of the square hardware sprites that make up a pose: 8, 16, 32 or 64 pixels. By default, the pose size for a square pose.
    /// A pose is cut into sprites left to right, then top to bottom.</summary>
    public int SpriteSize { get; set; }
    /// <summary>Numbers the poses top to bottom, then left to right. By default, left to right, then top to bottom.</summary>
    public bool Columns { get; set; }
    /// <summary>Number of poses to keep, from the first one. By default, every pose of the image.</summary>
    public int PoseCount { get; set; }
    /// <summary>Keeps the color indexes of an indexed PNG, so that several sheets can share a sprite palette: a pixel at
    /// PNG palette index 5 uses color 5 of the sprite palette. Index 0 is transparent; opaque pixels use indexes 1 to 15.
    /// By default, colors are numbered in the order they first appear in the image.</summary>
    public bool KeepColorIndexes { get; set; }
    /// <summary>Name of a palette shared with other sheets: the compiler builds one 16-color palette from the exact SNES
    /// colors of every sheet of that name, Graphics.LoadSheet calls with that sharedPalette included, and gives each color
    /// an index. A KeepColorIndexes sheet keeps its indexes; the colors of the others take the free indexes. Sheets of
    /// one name loaded in the same scene use a single sprite palette. The build stops when the sheets need more than 15
    /// opaque colors, or when two KeepColorIndexes sheets put different colors at one index.</summary>
    public string? SharedPalette { get; set; }
    /// <summary>With SharedPalette, indexes that the compiler gives to no color of a sheet without KeepColorIndexes, such as
    /// "14-15" or "3, 15": the game writes their colors itself, for a flash or color math. A KeepColorIndexes sheet may draw
    /// with them; its PNG color is then the starting color, black otherwise. Index 0 is always transparent.</summary>
    public string? ReservedColorIndexes { get; set; }
    /// <summary>Poses in the order the animation shows them, such as "8-12, 0-7, 0": each pose and the next one make a
    /// transition, here 8 to 9 up to 12 to 0, then 0 to 1 up to 7 to 0, the return to the start of the loop.
    /// A semicolon separates independent sequences. For each transition, the compiler stores the tiles that change,
    /// which LoadBlock sheets send instead of the whole pose.</summary>
    public string? Transitions { get; set; }
}

/// <summary>Poses of a PNG declared with [PoseSheet], or loaded with Graphics.LoadPoses or Graphics.LoadPoseBlock, for
/// SpriteRange.TryDraw, SpriteBatch or any sprite call. Load and LoadPoses keep every pose in VRAM; LoadBlock keeps one pose
/// in a shared block and sends only the tiles that change.</summary>
public sealed class PoseSheet
{
    readonly int tiles;
    readonly int runs;
    internal readonly int poseCount;
    internal readonly int spriteCount;
    readonly int spriteSize;
    readonly int firstTile;
    int palette;
    readonly bool large;
    readonly bool shared;
    // Per sprite of a pose: position in the pose, position in the mirrored pose and first tile from
    // the start of the pose block. Per pose: first OBJ tile, the block for a LoadBlock sheet.
    // The compiler computes them (Compiler/Resources/Resources.PoseSheets.cs); the constructor copies them.
    readonly int[] spriteX;
    readonly int[] spriteY;
    readonly int[] mirrorX;
    readonly int[] mirrorY;
    readonly int[] spriteTile;
    readonly int[] poseTile;
    int pose;
    // For a Graphics.LoadPoses sheet, the OBJ tile of each sprite of each pose, pose after pose, and poseTile holds the
    // byte offset of each pose in this table. Null for the other sheets.
    readonly int[]? poseSprites;
    internal readonly int poseWidth, poseHeight;

    PoseSheet(int descriptor, int firstTile, int palette, bool large, bool shared, int pose, int[]? poseSprites = null)
    {
        tiles = Graphics.ReadInt32(descriptor);
        poseCount = Graphics.ReadInt32(descriptor + 12);
        spriteCount = Graphics.ReadInt32(descriptor + 16);
        spriteSize = Graphics.ReadInt32(descriptor + 20);
        runs = Graphics.ReadInt32(descriptor + 44);
        this.firstTile = firstTile;
        this.palette = palette;
        this.large = large;
        this.shared = shared;
        this.pose = pose;
        this.poseSprites = poseSprites;
        poseWidth = Graphics.ReadInt32(descriptor + 24);
        poseHeight = Graphics.ReadInt32(descriptor + 28);
        spriteX = new int[spriteCount];
        spriteY = new int[spriteCount];
        mirrorX = new int[spriteCount];
        mirrorY = new int[spriteCount];
        spriteTile = new int[spriteCount];
        // Per sprite: x, y, mirrored x, mirrored y, tile. Per pose: first tile from the first pose.
        int at = Graphics.ReadInt32(descriptor + 48);
        for (int i = 0; i < spriteCount; i++)
        {
            spriteX[i] = Graphics.ReadInt32(at);
            spriteY[i] = Graphics.ReadInt32(at + 4);
            mirrorX[i] = Graphics.ReadInt32(at + 8);
            mirrorY[i] = Graphics.ReadInt32(at + 12);
            spriteTile[i] = Graphics.ReadInt32(at + 16);
            at += 20;
        }
        poseTile = new int[poseCount];
        for (int i = 0; i < poseCount; i++)
        {
            poseTile[i] = poseSprites != null ? i * spriteCount * 4 : shared ? firstTile : firstTile + Graphics.ReadInt32(at);
            at += 4;
        }
    }

    /// <summary>Loads every pose into OBJ memory and the 16 colors into the next free sprite palette, or reuses the sprite
    /// palette of a sheet of the same SharedPalette already loaded in the scene. Call during forced blank.
    /// Returns null when the sprite size does not match the current sprite size pair, when OBJ memory is full or when the
    /// eight sprite palettes are used.</summary>
    /// <param name="sheet">Value returned by a method marked with [PoseSheet].</param>
    public static PoseSheet? Load(int sheet)
    {
        int kind = Graphics.SpriteSizeKind(Graphics.ReadInt32(sheet + 20));
        int bytes = Graphics.ReadInt32(sheet + 4);
        if (kind == 0 || bytes > 16384) return null;
        int first = Graphics.ReserveSpriteTiles(bytes >> 5, Graphics.ReadInt32(sheet + 20) << 1);
        if (first < 0) return null;
        int palette = Graphics.TakeSpritePalette(Graphics.ReadInt32(sheet + 8), Graphics.ReadInt32(sheet + 56) != 0);
        if (palette < 0) return null;
        Video.LoadVram(Graphics.ReadInt32(sheet), first << 4, bytes);
        return new PoseSheet(sheet, first, palette, kind == 2, false, -1);
    }

    // Graphics.LoadPoses: every pose in VRAM, each sprite in its own block of OBJ tiles, wherever one is free.
    internal static PoseSheet? LoadCompact(int sheet)
    {
        int size = Graphics.ReadInt32(sheet + 20);
        int kind = Graphics.SpriteSizeKind(size);
        if (kind == 0) return null;
        int poses = Graphics.ReadInt32(sheet + 12);
        int sprites = Graphics.ReadInt32(sheet + 16);
        int side = size >> 3;
        var blocks = new int[poses * sprites];
        for (int i = 0; i < blocks.Length; i++)
        {
            blocks[i] = Graphics.ReserveSpriteBlock(side);
            if (blocks[i] >= 0) continue;
            // Not enough room: give back the blocks taken so far.
            for (int k = 0; k < i; k++) SpriteTileMemory.ReleaseBlock(blocks[k], side);
            return null;
        }
        int palette = Graphics.TakeSpritePalette(Graphics.ReadInt32(sheet + 8), Graphics.ReadInt32(sheet + 56) != 0);
        if (palette < 0)
        {
            for (int k = 0; k < blocks.Length; k++) SpriteTileMemory.ReleaseBlock(blocks[k], side);
            return null;
        }
        var poseSheet = new PoseSheet(sheet, blocks[0], palette, kind == 2, false, -1, blocks);
        // The ROM holds the poses as Load sends them: the sprite of a pose starts at the first tile of the pose plus
        // spriteTile, and each of its rows of tiles is 16 tiles further.
        int source = Graphics.ReadInt32(sheet);
        int poseTable = Graphics.ReadInt32(sheet + 52);
        int next = 0;
        for (int p = 0; p < poses; p++)
        {
            int poseFirst = Graphics.ReadInt32(poseTable + (p << 2));
            for (int s = 0; s < sprites; s++)
            {
                int from = poseFirst + poseSheet.spriteTile[s], to = blocks[next++];
                for (int row = 0; row < side; row++)
                    Video.LoadVram(source + ((from + (row << 4)) << 5), (to + (row << 4)) << 4, side << 5);
            }
        }
        return poseSheet;
    }

    /// <summary>Reserves a block of OBJ tiles for one pose at a time, loads that pose and the 16 colors into the next free
    /// sprite palette, or reuses the sprite palette of a sheet of the same SharedPalette. Call during forced blank. ShowPose, or Write, then changes the pose through the transfer queue.
    /// Returns null when the sprite size does not match the current sprite size pair, when OBJ memory is full, when
    /// the eight sprite palettes are used or for an invalid pose.</summary>
    /// <param name="sheet">Value returned by a method marked with [PoseSheet].</param>
    /// <param name="pose">Pose loaded in the block, from 0.</param>
    public static PoseSheet? LoadBlock(int sheet, int pose = 0)
    {
        int size = Graphics.ReadInt32(sheet + 20);
        int kind = Graphics.SpriteSizeKind(size);
        if (kind == 0 || pose < 0 || pose >= Graphics.ReadInt32(sheet + 12)) return null;
        int width = Graphics.ReadInt32(sheet + 32);
        int height = Graphics.ReadInt32(sheet + 36);
        int first = Graphics.ReserveSpriteRect(width, height, size >> 3);
        if (first < 0) return null;
        int palette = Graphics.TakeSpritePalette(Graphics.ReadInt32(sheet + 8), Graphics.ReadInt32(sheet + 56) != 0);
        if (palette < 0) return null;
        var poses = new PoseSheet(sheet, first, palette, kind == 2, true, pose);
        int source = poses.tiles + (Graphics.ReadInt32(Graphics.ReadInt32(sheet + 52) + (pose << 2)) << 5);
        for (int row = 0; row < height; row++)
            Video.LoadVram(source + (row << 9), (first + (row << 4)) << 4, width << 5);
        return poses;
    }

    /// <summary>Number of poses.</summary>
    public int PoseCount => poseCount;

    /// <summary>Number of hardware sprites in a pose.</summary>
    public int SpriteCount => spriteCount;

    /// <summary>Side of the sprites in pixels.</summary>
    public int SpriteSize => spriteSize;

    /// <summary>Width of a pose in pixels.</summary>
    public int Width => poseWidth;

    /// <summary>Height of a pose in pixels.</summary>
    public int Height => poseHeight;

    /// <summary>True when the sprites use the large size of the current sprite size pair.</summary>
    public bool Large => large;

    /// <summary>Sprite palette that Write uses, from 0 to 7: by default, the one that Load or LoadBlock filled with the colors
    /// of the sheet. Set it to draw the next poses with another palette, such as one whose colors the game changed for a
    /// flash or one loaded with Video.LoadPalette. Only the lowest three bits are kept.</summary>
    public int Palette { get => palette; set => palette = value & 7; }

    /// <summary>For a LoadBlock sheet, the pose in the block, the one shown once the queued tiles are sent. -1 for a Load sheet.</summary>
    public int Pose => pose;

    /// <summary>First OBJ tile of a sprite of a pose, for SpriteBatch.Write, Ppu.SetSprite or a Metasprite. For a LoadBlock
    /// sheet, the tile in the block, whatever the pose. Returns -1 for an invalid pose or sprite.</summary>
    /// <param name="pose">Pose number, from 0.</param>
    /// <param name="sprite">Sprite of the pose, from 0, left to right then top to bottom.</param>
    public int Tile(int pose, int sprite = 0)
    {
        if (pose < 0 || pose >= poseCount || sprite < 0 || sprite >= spriteCount) return -1;
        if (poseSprites != null) return poseSprites[(poseTile[pose] >> 2) + sprite];
        return poseTile[pose] + spriteTile[sprite];
    }

    // SpriteRange.TryDraw for a pose that crosses an edge of the screen: draws the sprites of the pose that show at least
    // one pixel, and hides the others, so that none wraps to the other side.
    internal void DrawClipped(int slot, int x, int y, int pose, int palette, bool flipX, bool flipY)
    {
        if (shared) ShowPose(pose);
        for (int i = 0; i < spriteCount; i++)
        {
            int px = x + (flipX ? mirrorX[i] : spriteX[i]);
            int py = y + (flipY ? mirrorY[i] : spriteY[i]);
            if (px <= -spriteSize || px >= 256 || py <= -spriteSize || py >= 224) Graphics.HideSprite(slot + i);
            else Ppu.SetSprite(slot + i, px, py, Tile(pose, i), palette, 3, flipX, flipY, large);
        }
    }

    /// <summary>Horizontal position of a sprite in the pose, in pixels. Returns 0 for an invalid sprite.</summary>
    /// <param name="sprite">Sprite of the pose, from 0.</param>
    /// <param name="flipX">Position in the mirrored pose.</param>
    public int SpriteX(int sprite, bool flipX = false)
    {
        if (sprite < 0 || sprite >= spriteCount) return 0;
        return flipX ? mirrorX[sprite] : spriteX[sprite];
    }

    /// <summary>Vertical position of a sprite in the pose, in pixels. Returns 0 for an invalid sprite.</summary>
    /// <param name="sprite">Sprite of the pose, from 0.</param>
    /// <param name="flipY">Position in the mirrored pose.</param>
    public int SpriteY(int sprite, bool flipY = false)
    {
        if (sprite < 0 || sprite >= spriteCount) return 0;
        return flipY ? mirrorY[sprite] : spriteY[sprite];
    }

    // The compiler replaces the bodies of ShowPose, Write and Draw with native code that reads the fields of this class
    // by name (Compiler/Translation/SdkFastPaths/Translator.PoseSheet.cs, Native/pose-queue.asm).

    /// <summary>For a LoadBlock sheet, queues the tiles that change from the pose in the block to this one: the runs stored
    /// for this transition, or the whole pose when Transitions does not list it. The block changes at the next WaitForFrame.
    /// Returns false, and keeps the pose, when the queue lacks room; call again on the next frame. Returns false for a Load
    /// sheet or an invalid pose.</summary>
    /// <param name="pose">Pose to show, from 0.</param>
    public bool ShowPose(int pose) => throw new System.PlatformNotSupportedException();

    /// <summary>Writes the sprites of a pose into consecutive commands of a batch, from command index, as SpriteBatch.Write
    /// does: SpriteCount commands, at the positions of the sprites in the pose. A LoadBlock sheet calls ShowPose first.
    /// Invalid poses are ignored, and so are commands outside the batch.</summary>
    /// <param name="batch">Batch that receives the commands.</param>
    /// <param name="index">First command, from 0.</param>
    /// <param name="pose">Pose number, from 0.</param>
    /// <param name="x">Left edge of the pose in pixels.</param>
    /// <param name="y">Top edge of the pose in pixels.</param>
    /// <param name="priority">Priority relative to the backgrounds, from 0 to 3.</param>
    /// <param name="flipX">Mirrors the pose horizontally.</param>
    /// <param name="flipY">Mirrors the pose vertically.</param>
    public void Write(SpriteBatch batch, int index, int pose, int x, int y, int priority = 3, bool flipX = false, bool flipY = false) =>
        throw new System.PlatformNotSupportedException();

    /// <summary>Draws a pose in the buffered sprite table, from hardware slot slot: SpriteCount slots, at the positions of the
    /// sprites in the pose, with the sheet's Palette. A LoadBlock sheet calls ShowPose first: when the queue is full, the
    /// block keeps the pose it holds, and the next Draw of the new pose tries again. Invalid poses are ignored.</summary>
    /// <param name="slot">First hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Left edge of the pose in pixels.</param>
    /// <param name="y">Top edge of the pose in pixels.</param>
    /// <param name="pose">Pose number, from 0.</param>
    /// <param name="flipX">Mirrors the pose horizontally.</param>
    /// <param name="flipY">Mirrors the pose vertically.</param>
    public void Draw(int slot, int x, int y, int pose, bool flipX = false, bool flipY = false) =>
        throw new System.PlatformNotSupportedException();

    /// <summary>Draws a pose as the other Draw does, with another sprite palette for this draw only, such as one whose
    /// colors the game made all white for a flash. The sheet's Palette and its OBJ tiles stay the same.</summary>
    /// <param name="slot">First hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Left edge of the pose in pixels.</param>
    /// <param name="y">Top edge of the pose in pixels.</param>
    /// <param name="pose">Pose number, from 0.</param>
    /// <param name="palette">Sprite palette of this draw, from 0 to 7. Only the lowest three bits are kept.</param>
    /// <param name="flipX">Mirrors the pose horizontally.</param>
    /// <param name="flipY">Mirrors the pose vertically.</param>
    public void Draw(int slot, int x, int y, int pose, int palette, bool flipX = false, bool flipY = false) =>
        throw new System.PlatformNotSupportedException();
}
