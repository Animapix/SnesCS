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

    /// <summary>Draws the first frame of an image from the next free slot, such as an image of one frame that
    /// SpriteImage.Frame prepared: its OBJ tile and attributes are ready, so the draw only checks the position and the
    /// room left. Returns false, without consuming a slot, as the other TryDraw does.</summary>
    /// <param name="image">Resident square sprite with the size pair used at load time.</param>
    /// <param name="x">Left edge in screen pixels.</param>
    /// <param name="y">Top edge in screen pixels.</param>
    public bool TryDraw(SpriteImage image, int x, int y)
    {
        if (used >= capacity || x >= 256 || y >= 224 || x <= -image.Size || y <= -image.Size) return false;
        image.Draw(first + used, x, y);
        used++;
        return true;
    }

    /// <summary>Draws a frame as the other TryDraw does, with another sprite palette for this draw only, such as one whose
    /// colors the game made all white for a flash. The image and its OBJ tiles stay the same, so other instances keep
    /// their palette. Returns false, without consuming a slot, as the other TryDraw does.</summary>
    /// <param name="image">Resident square sprite with the size pair used at load time.</param>
    /// <param name="x">Left edge in screen pixels.</param>
    /// <param name="y">Top edge in screen pixels.</param>
    /// <param name="frame">Zero-based pose in the sheet.</param>
    /// <param name="palette">Sprite palette of this draw, from 0 to 7. Only the lowest three bits are kept.</param>
    /// <param name="flipX">Mirror horizontally.</param>
    /// <param name="flipY">Mirror vertically.</param>
    public bool TryDraw(SpriteImage image, int x, int y, int frame, int palette, bool flipX = false, bool flipY = false)
    {
        if (used >= capacity || x >= 256 || y >= 224 || x <= -image.Size || y <= -image.Size ||
            frame < 0 || frame >= image.FrameCount) return false;
        image.Draw(first + used, x, y, frame, palette, flipX, flipY);
        used++;
        return true;
    }

    /// <summary>Draws a pose of several sprites from the next free slots of the range, with the sheet's Palette: SpriteCount
    /// slots, at the positions of the sprites in the pose. Returns true if drawn. Returns false, and leaves the range as it
    /// was, when the pose lies outside the screen, when the slots left in the range are fewer than SpriteCount, or for an
    /// invalid pose. A pose that crosses an edge of the screen draws the sprites that show and hides the others.</summary>
    /// <param name="sheet">Sheet loaded with Graphics.LoadPoses, Graphics.LoadPoseBlock, PoseSheet.Load or PoseSheet.LoadBlock.
    /// A LoadPoseBlock or LoadBlock sheet first sends the tiles of a new pose, as its Draw does.</param>
    /// <param name="x">Left edge of the pose in screen pixels.</param>
    /// <param name="y">Top edge of the pose in screen pixels.</param>
    /// <param name="pose">Pose number, from 0.</param>
    /// <param name="flipX">Mirrors the whole pose horizontally, within its width.</param>
    /// <param name="flipY">Mirrors the whole pose vertically, within its height.</param>
    public bool TryDraw(PoseSheet sheet, int x, int y, int pose, bool flipX = false, bool flipY = false)
    {
        int count = sheet.spriteCount, width = sheet.poseWidth, height = sheet.poseHeight;
        if (pose < 0 || pose >= sheet.poseCount || count > capacity - used ||
            x >= 256 || y >= 224 || x <= -width || y <= -height) return false;
        int slot = first + used;
        used += count;
        if (x >= 0 && y >= 0 && x <= 256 - width && y <= 224 - height) sheet.Draw(slot, x, y, pose, flipX, flipY);
        else sheet.DrawClipped(slot, x, y, pose, sheet.Palette, flipX, flipY);
        return true;
    }

    /// <summary>Draws a pose of several sprites as the other TryDraw does, with another sprite palette for this draw only.
    /// The sheet's Palette and its OBJ tiles stay the same.</summary>
    /// <param name="sheet">Sheet loaded with Graphics.LoadPoses, Graphics.LoadPoseBlock, PoseSheet.Load or PoseSheet.LoadBlock.</param>
    /// <param name="x">Left edge of the pose in screen pixels.</param>
    /// <param name="y">Top edge of the pose in screen pixels.</param>
    /// <param name="pose">Pose number, from 0.</param>
    /// <param name="palette">Sprite palette of this draw, from 0 to 7. Only the lowest three bits are kept.</param>
    /// <param name="flipX">Mirrors the whole pose horizontally, within its width.</param>
    /// <param name="flipY">Mirrors the whole pose vertically, within its height.</param>
    public bool TryDraw(PoseSheet sheet, int x, int y, int pose, int palette, bool flipX = false, bool flipY = false)
    {
        int count = sheet.spriteCount, width = sheet.poseWidth, height = sheet.poseHeight;
        if (pose < 0 || pose >= sheet.poseCount || count > capacity - used ||
            x >= 256 || y >= 224 || x <= -width || y <= -height) return false;
        int slot = first + used;
        used += count;
        if (x >= 0 && y >= 0 && x <= 256 - width && y <= 224 - height) sheet.Draw(slot, x, y, pose, palette, flipX, flipY);
        else sheet.DrawClipped(slot, x, y, pose, palette & 7, flipX, flipY);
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
