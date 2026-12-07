// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>One hardware sprite positioned relative to a metasprite's anchor.</summary>
public sealed class SpritePart
{
    internal readonly int X, Y, Tile;
    internal readonly bool FlipX, FlipY;

    /// <param name="x">Left offset from the anchor, in pixels (-32768 to 32767).</param>
    /// <param name="y">Top offset from the anchor, in pixels (-32768 to 32767).</param>
    /// <param name="tile">First OBJ tile index (0 to 511).</param>
    /// <param name="flipX">Mirror this part horizontally in the original layout.</param>
    /// <param name="flipY">Mirror this part vertically in the original layout.</param>
    public SpritePart(int x, int y, int tile, bool flipX = false, bool flipY = false)
    {
        X = x;
        Y = y;
        Tile = tile;
        FlipX = flipX;
        FlipY = flipY;
    }
}

/// <summary>A reusable layout of equally sized hardware sprites, in OAM order.</summary>
public sealed class Metasprite
{
    readonly SpritePart[]? parts;
    readonly int width, height;
    readonly bool large;
    int left, right, top, bottom;
    // Cached anchor windows for the 16-bit renderer. Zero selects the Int32 path.
    readonly int xWindow, yWindow;

    /// <summary>Copies the layout at load time. An invalid layout cannot draw.</summary>
    /// <param name="width">Hardware width of one part for the configured OBJ size.</param>
    /// <param name="height">Hardware height of one part for the configured OBJ size.</param>
    /// <param name="large">Select the larger size in the active OBJ size pair.</param>
    /// <param name="layout">One to 128 parts, with offsets measured from the desired anchor.</param>
    public Metasprite(int width, int height, bool large, SpritePart[] layout)
    {
        this.width = width;
        this.height = height;
        this.large = large;
        if (layout == null || layout.Length == 0 || layout.Length > 128 ||
            width <= 0 || width > 64 || height <= 0 || height > 64) return;
        var copy = new SpritePart[layout.Length];
        for (int i = 0; i < layout.Length; i++)
        {
            var p = layout[i];
            if (p == null || p.Tile < 0 || p.Tile > 511 || p.X < -32768 ||
                p.X > 32767 || p.Y < -32768 || p.Y > 32767) return;
            copy[i] = p;
            if (i == 0 || p.X < left) left = p.X;
            if (i == 0 || p.X + width > right) right = p.X + width;
            if (i == 0 || p.Y < top) top = p.Y;
            if (i == 0 || p.Y + height > bottom) bottom = p.Y + height;
        }
        parts = copy;
        if (left >= -8192 && right <= 8192 && top >= -8192 && bottom <= 8192)
        {
            xWindow = 255 + right - left;
            yWindow = 223 + bottom - top;
        }
    }

    /// <summary>Reserves the whole layout if any part is visible. Returns false without consuming slots on failure.</summary>
    /// <param name="range">Exclusive range between BeginFrame and EndFrame.</param>
    /// <param name="x">Horizontal screen coordinate of the anchor.</param>
    /// <param name="y">Vertical screen coordinate of the anchor.</param>
    /// <param name="palette">OBJ palette (0 to 7).</param>
    /// <param name="priority">OBJ priority (0 to 3).</param>
    /// <param name="flipX">Reflect the composition horizontally about the anchor.</param>
    /// <param name="flipY">Reflect the composition vertically about the anchor.</param>
    public bool TryDraw(SpriteRange range, int x, int y, int palette, int priority,
        bool flipX = false, bool flipY = false)
    {
        if (parts == null || palette < 0 || palette > 7 || priority < 0 || priority > 3 ||
            x <= (flipX ? left : -right) || x >= 256 - (flipX ? -right : left) ||
            y <= (flipY ? top : -bottom) || y >= 224 - (flipY ? -bottom : top)) return false;
        int first = -1;
        for (int i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            int px = x + (flipX ? -p.X - width : p.X);
            int py = y + (flipY ? -p.Y - height : p.Y);
            if (px <= -width || px >= 256 || py <= -height || py >= 224)
            {
                if (first >= 0) Graphics.HideSprite(first + i);
                continue;
            }
            if (first < 0)
            {
                first = range.ReserveBlock(parts.Length);
                if (first < 0) return false;
                for (int skipped = 0; skipped < i; skipped++) Graphics.HideSprite(first + skipped);
            }
            Ppu.SetSprite(first + i, px, py, p.Tile, palette, priority,
                flipX != p.FlipX, flipY != p.FlipY, large);
        }
        return first >= 0;
    }
}
