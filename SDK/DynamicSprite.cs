// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A sprite sheet that keeps a single frame in VRAM. Draw sends the requested frame through the transfer queue when it changes.</summary>
public sealed class DynamicSprite
{
    readonly int[] offsets;
    readonly int source;
    readonly int stride;
    readonly int side;
    readonly int tile;
    readonly int palette;
    readonly bool large;
    // A one-frame image on the block, drawn through the compiler's sprite fast path.
    readonly SpriteImage image;
    int shown;

    internal DynamicSprite(int[] offsets, int source, int stride, int side, int tile, int palette, bool large)
    {
        this.offsets = offsets;
        this.source = source;
        this.stride = stride;
        this.side = side;
        this.tile = tile;
        this.palette = palette;
        this.large = large;
        image = new SpriteImage(new int[] { tile }, palette, large, side << 3);
        // The block receives frame 0 at load time.
        Video.LoadVramBlock(source, tile << 4, side, stride);
    }

    /// <summary>Number of frames of the sheet.</summary>
    public int FrameCount => offsets.Length;

    /// <summary>First OBJ tile of the block that holds the current frame.</summary>
    public int Tile => tile;

    /// <summary>Draws a frame in the buffered sprite table. When the frame changes, queues its tiles for the next vertical blank. Invalid frame numbers are ignored.</summary>
    /// <param name="slot">Hardware sprite slot, from 0 to 127.</param>
    /// <param name="x">Horizontal screen position in pixels.</param>
    /// <param name="y">Vertical screen position in pixels.</param>
    /// <param name="frame">Zero-based frame number in PNG reading order.</param>
    /// <param name="flipX">Mirrors the frame horizontally.</param>
    /// <param name="flipY">Mirrors the frame vertically.</param>
    public void Draw(int slot, int x, int y, int frame, bool flipX = false, bool flipY = false)
    {
        if (frame < 0 || frame >= offsets.Length) return;
        // A full queue keeps the previous frame on screen; the next Draw tries again.
        if (frame != shown && Video.EnqueueBlock(source + offsets[frame], tile << 4, side, stride)) shown = frame;
        image.Draw(slot, x, y, 0, flipX, flipY);
    }

    /// <summary>Creates another sprite with the same sheet and palette and its own VRAM block, for a second character. Call during forced blank. Returns null when OBJ memory is full.</summary>
    public DynamicSprite? Copy()
    {
        int block = Graphics.ReserveSpriteBlock(side);
        return block < 0 ? null : new DynamicSprite(offsets, source, stride, side, block, palette, large);
    }
}
