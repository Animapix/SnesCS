// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Assigns consecutive buffered sprite slots in draw order. Create once and keep the range exclusive.</summary>
public sealed class SpriteRange
{
    readonly int first, capacity;
    int used, previous;

    /// <summary>Claims a range by convention. Invalid or empty ranges accept no draws.</summary>
    /// <param name="first">First hardware slot, from 0 to 127.</param>
    /// <param name="capacity">Number of consecutive slots, up to 128 minus first.</param>
    public SpriteRange(int first, int capacity)
    {
        this.first = first;
        if (first >= 0 && first < 128 && capacity > 0 && capacity <= 128 - first)
            this.capacity = capacity;
    }

    /// <summary>Starts preparing the next frame using the same slots.</summary>
    public void BeginFrame() => used = 0;

    /// <summary>Returns true if drawn. Full range, invisible image or invalid pose returns false without consuming a slot.</summary>
    /// <param name="image">Resident square sprite with the size pair used at load time.</param>
    /// <param name="x">Left edge in screen pixels.</param>
    /// <param name="y">Top edge in screen pixels.</param>
    /// <param name="frame">Zero-based pose in the sheet.</param>
    /// <param name="flipX">Mirror horizontally.</param>
    /// <param name="flipY">Mirror vertically.</param>
    public bool TryDraw(SpriteImage image, int x, int y, int frame = 0, bool flipX = false, bool flipY = false)
    {
        if (used >= capacity || x >= 256 || y >= 224 || x <= -image.Size || y <= -image.Size ||
            frame < 0 || frame >= image.FrameCount) return false;
        image.Draw(first + used, x, y, frame, flipX, flipY);
        used++;
        return true;
    }

    internal int ReserveBlock(int count)
    {
        if (count <= 0 || count > capacity - used) return -1;
        int slot = first + used;
        used += count;
        return slot;
    }

    /// <summary>Hides surplus slots from the previous frame. WaitForFrame publishes the buffered table.</summary>
    public void EndFrame()
    {
        for (int i = used; i < previous; i++) Graphics.HideSprite(first + i);
        previous = used;
    }
}
