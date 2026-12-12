// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A resident square OBJ image or sheet. Share it across multiple sprite slots.</summary>
public sealed class SpriteImage
{
    internal readonly int[] tiles;
    readonly int firstTileAttributes;
    internal readonly int palette;
    internal readonly bool large;

    internal readonly int Size;

    internal SpriteImage(int[] tiles, int palette, bool large, int size)
    {
        Size = size;
        this.tiles = tiles;
        // OAM bytes 2 and 3: tile index and attributes for the unflipped first frame.
        int tile = tiles[0];
        firstTileAttributes = (tile & 511) | ((palette & 7) << 9) | (3 << 12);
        this.palette = palette;
        this.large = large;
    }

    /// <summary>Number of drawable frames.</summary>
    public int FrameCount => tiles.Length;

    /// <summary>Returns an image of one frame of this sheet, which uses the same OBJ tiles and palette: nothing is sent to
    /// VRAM. Its frame 0 is that frame, so Draw(slot, x, y) and SpriteRange.TryDraw(image, x, y) show it, such as a coin
    /// icon in a HUD or many objects with the same pose. Create it once, outside the game loop. Returns null for an
    /// invalid frame.</summary>
    /// <param name="frame">Zero-based frame number in PNG reading order.</param>
    public SpriteImage? Frame(int frame)
    {
        if (frame < 0 || frame >= tiles.Length) return null;
        return new SpriteImage(new int[] { tiles[frame] }, palette, large, Size);
    }

    /// <summary>Draws the first frame in the buffered sprite table.</summary>
    /// <param name="slot">Hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Horizontal screen position in pixels.</param>
    /// <param name="y">Vertical screen position in pixels.</param>
    public void Draw(int slot, int x, int y) =>
        Ppu.SetSprite(slot, x, y, firstTileAttributes & 511, palette, 3, false, false, large);

    /// <summary>Draws a frame in the buffered sprite table. Invalid frame numbers are ignored.</summary>
    /// <param name="slot">Hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Horizontal screen position in pixels.</param>
    /// <param name="y">Vertical screen position in pixels.</param>
    /// <param name="frame">Zero-based frame number in PNG reading order.</param>
    /// <param name="flipX">Mirrors the frame horizontally.</param>
    /// <param name="flipY">Mirrors the frame vertically.</param>
    public void Draw(int slot, int x, int y, int frame, bool flipX = false, bool flipY = false)
    {
        if (frame < 0 || frame >= tiles.Length) return;
        Ppu.SetSprite(slot, x, y, tiles[frame], palette, 3, flipX, flipY, large);
    }

    /// <summary>Draws a frame with another sprite palette for this draw only, such as one whose colors the game made all
    /// white for a flash. The image and its OBJ tiles stay the same. Invalid frame numbers are ignored.</summary>
    /// <param name="slot">Hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Horizontal screen position in pixels.</param>
    /// <param name="y">Vertical screen position in pixels.</param>
    /// <param name="frame">Zero-based frame number in PNG reading order.</param>
    /// <param name="palette">Sprite palette of this draw, from 0 to 7. Only the lowest three bits are kept.</param>
    /// <param name="flipX">Mirrors the frame horizontally.</param>
    /// <param name="flipY">Mirrors the frame vertically.</param>
    public void Draw(int slot, int x, int y, int frame, int palette, bool flipX = false, bool flipY = false)
    {
        if (frame < 0 || frame >= tiles.Length) return;
        Ppu.SetSprite(slot, x, y, tiles[frame], palette & 7, 3, flipX, flipY, large);
    }
}
