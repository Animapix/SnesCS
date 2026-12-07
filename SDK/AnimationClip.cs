// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Plays a looping range of sprite sheet frames. Each instance has its own playback position.</summary>
public sealed class AnimationClip
{
    readonly int first, last, duration;
    int remaining;

    /// <summary>Current absolute frame index, ready to pass to SpriteImage.Draw.</summary>
    public int Frame { get; private set; }

    /// <summary>Creates a loop positioned at its first frame.</summary>
    /// <param name="firstFrame">Zero-based index in the sprite sheet.</param>
    /// <param name="frameCount">Number of consecutive poses. Values below one give a single pose.</param>
    /// <param name="unitsPerFrame">Ticks or pixels per pose. Values below one use one unit.</param>
    public AnimationClip(int firstFrame, int frameCount, int unitsPerFrame)
    {
        first = firstFrame < 0 ? 0 : firstFrame;
        int span = frameCount > 0 ? frameCount - 1 : 0;
        last = span > int.MaxValue - first ? int.MaxValue : first + span;
        duration = unitsPerFrame > 0 ? unitsPerFrame : 1;
        Reset();
    }

    /// <summary>Returns to the first pose and clears the accumulated progress.</summary>
    public void Reset()
    {
        Frame = first;
        remaining = duration;
    }

    /// <summary>Consumes one tick or pixel and returns the resulting frame.</summary>
    public int Advance()
    {
        if (--remaining == 0)
        {
            remaining = duration;
            Frame = Frame == last ? first : Frame + 1;
        }
        return Frame;
    }

    /// <summary>Consumes progress and returns the resulting frame. A full pose duration advances to the next pose.</summary>
    /// <param name="units">Elapsed ticks or absolute distance travelled. Zero or negative values leave the pose unchanged.</param>
    public int Advance(int units)
    {
        if (units <= 0) return Frame;
        if (units < remaining)
        {
            remaining -= units;
            return Frame;
        }
        int extra = units - remaining;
        Frame = Frame == last ? first : Frame + 1;
        remaining = duration;
        if (extra == 0) return Frame;
        if (extra >= duration)
        {
            int steps = (extra / duration) % (last - first + 1);
            int untilLast = last - Frame;
            Frame = steps > untilLast ? first + (steps - untilLast - 1) : Frame + steps;
            extra %= duration;
        }
        remaining -= extra;
        return Frame;
    }
}
