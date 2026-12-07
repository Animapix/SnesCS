#nullable enable
// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Plays a looping or one-shot range of sprite sheet frames. Each instance has its own playback position.</summary>
public sealed class AnimationClip
{
    readonly int first, last, duration;
    int remaining;
    bool once;
    AnimationFinishedHandler? handler;

    /// <summary>True after the final pose of a one-shot clip has lasted its full duration.</summary>
    public bool IsFinished => remaining == 0;

    /// <summary>Creates a clip that stops on the last pose until Reset is called.</summary>
    /// <param name="firstFrame">Zero-based first pose in the sheet.</param>
    /// <param name="frameCount">Number of consecutive poses.</param>
    /// <param name="unitsPerFrame">Ticks or pixels per pose.</param>
    /// <param name="onFinished">Optional receiver called once when playback finishes, before Advance returns.</param>
    public static AnimationClip Once(int firstFrame, int frameCount, int unitsPerFrame,
        AnimationFinishedHandler? onFinished = null)
    {
        var clip = new AnimationClip(firstFrame, frameCount, unitsPerFrame);
        clip.once = true;
        clip.handler = onFinished;
        return clip;
    }

    int Finish()
    {
        Frame = last;
        remaining = 0;
        if (handler != null) handler.OnFinished();
        return Frame;
    }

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
        if (--remaining <= 0)
        {
            if (remaining < 0)
            {
                remaining = 0;
                return Frame;
            }
            if (Frame == last && once) return Finish();
            remaining = duration;
            Frame = Frame == last ? first : Frame + 1;
        }
        return Frame;
    }

    /// <summary>Consumes progress and returns the resulting frame. A full pose duration advances to the next pose.</summary>
    /// <param name="units">Elapsed ticks or absolute distance travelled. Zero or negative values leave the pose unchanged.</param>
    public int Advance(int units)
    {
        if (units <= 0 || remaining == 0) return Frame;
        if (units < remaining)
        {
            remaining -= units;
            return Frame;
        }
        int extra = units - remaining;
        if (Frame == last && once) return Finish();
        Frame = Frame == last ? first : Frame + 1;
        remaining = duration;
        if (extra == 0) return Frame;
        if (extra >= duration)
        {
            int steps = extra / duration;
            int untilLast = last - Frame;
            if (once && steps > untilLast) return Finish();
            steps %= last - first + 1;
            Frame = steps > untilLast ? first + (steps - untilLast - 1) : Frame + steps;
            extra %= duration;
        }
        remaining -= extra;
        return Frame;
    }
}

/// <summary>Receives one synchronous notification per completed one-shot playback.</summary>
public abstract class AnimationFinishedHandler
{
    /// <summary>Runs after the final pose expires. Keep this method short.</summary>
    public abstract void OnFinished();
}
