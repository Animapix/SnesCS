// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Assigns consecutive buffered sprite slots in draw order. Create once and keep the range exclusive.</summary>
public sealed class SpriteRange
{
    readonly int first;
    int capacity;
    int used, previous;

    /// <summary>Claims a range by convention. Invalid or empty ranges accept no draws.</summary>
    /// <param name="first">First hardware slot, from 0 to 127.</param>
    /// <param name="capacity">Number of consecutive slots, up to 128 minus first.</param>
    public SpriteRange(int first, int capacity)
    {
        this.first = first;
        if (first >= 0 && first < 128 && capacity > 0 && capacity <= 128 - first)
        {
            this.capacity = capacity;
            Claim(first, capacity);
        }
    }

    // Marks slots as taken by a range or a SpriteBatch. Overlapping claims still work: the overlap is only reported.
    internal static void Claim(int first, int count)
    {
        int overlap = -1;
        for (int word = 3; word >= 0; word--)
        {
            int mask = Mask(word, first, count);
            int both = Claimed(word) & mask;
            if (both != 0)
            {
                int bit = 0;
                while ((both & (1 << bit)) == 0) bit++;
                overlap = word * 32 + bit;
            }
            SetClaimed(word, Claimed(word) | mask);
        }
        if (overlap >= 0) Ownership.Report(HardwareResource.SpriteSlot, overlap, HardwareOwner.None);
    }

    /// <summary>Hides the slots used by the range and gives them back, so that a new range can take them
    /// without an overlap. The range accepts no more draws.</summary>
    public void Release()
    {
        for (int i = 0; i < previous; i++) Graphics.HideSprite(first + i);
        for (int word = 0; word < 4; word++) SetClaimed(word, Claimed(word) & ~Mask(word, first, capacity));
        capacity = 0;
        used = 0;
        previous = 0;
    }

    // Slots claimed by the ranges, 32 per word.
    static int claimed0, claimed1, claimed2, claimed3;

    static int Claimed(int word) => word == 0 ? claimed0 : word == 1 ? claimed1 : word == 2 ? claimed2 : claimed3;

    static void SetClaimed(int word, int value)
    {
        if (word == 0) claimed0 = value;
        else if (word == 1) claimed1 = value;
        else if (word == 2) claimed2 = value;
        else claimed3 = value;
    }

    // Bits of word 0 to 3 that fall between first and first + count - 1.
    static int Mask(int word, int first, int count)
    {
        int low = word * 32;
        int from = first > low ? first : low;
        int to = first + count < low + 32 ? first + count : low + 32;
        if (from >= to) return 0;
        int bits = to - from == 32 ? -1 : (1 << (to - from)) - 1;
        return bits << (from - low);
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
