#nullable enable
// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Plays a range of sprite sheet frames forward or backward and stops at either end, such as a door that
/// opens and closes or a plant that comes out of a pipe and goes back. Each direction has its own speed, and the
/// transition can turn back from the pose it shows.</summary>
public sealed class AnimationTransition
{
    readonly int first, last, forwardDuration, backwardDuration;
    int frame, remaining, direction, speed;

    /// <summary>Current absolute frame index, ready to pass to SpriteImage.Draw.</summary>
    public int Frame => frame;

    /// <summary>True on the first pose, unless the transition is playing forward.</summary>
    public bool IsAtStart => frame == first && direction != 1;

    /// <summary>True on the last pose, unless the transition is playing backward.</summary>
    public bool IsAtEnd => frame == last && direction != -1;

    /// <summary>True while the transition moves toward one of its ends.</summary>
    public bool IsPlaying => direction != 0;

    /// <summary>Creates a transition stopped on its first pose.</summary>
    /// <param name="firstFrame">Zero-based index in the sprite sheet of the first pose, the start.</param>
    /// <param name="frameCount">Number of consecutive poses. Values below one give a single pose.</param>
    /// <param name="forwardUnitsPerFrame">Ticks or pixels per pose when playing forward. Values below one use one unit.</param>
    /// <param name="backwardUnitsPerFrame">Ticks or pixels per pose when playing backward. Values below one use one unit.</param>
    public AnimationTransition(int firstFrame, int frameCount, int forwardUnitsPerFrame, int backwardUnitsPerFrame)
    {
        first = firstFrame < 0 ? 0 : firstFrame;
        int span = frameCount > 0 ? frameCount - 1 : 0;
        last = span > int.MaxValue - first ? int.MaxValue : first + span;
        forwardDuration = forwardUnitsPerFrame > 0 ? forwardUnitsPerFrame : 1;
        backwardDuration = backwardUnitsPerFrame > 0 ? backwardUnitsPerFrame : 1;
        frame = first;
    }

    /// <summary>Plays toward the last pose at the forward speed. Calling it again while it plays forward keeps its
    /// progress, so the game can call it at every frame while the condition holds.</summary>
    public void PlayForward()
    {
        // Already playing forward at that speed: the usual case of a call at every frame.
        if (direction == 1 && speed == forwardDuration) return;
        Play(1, forwardDuration);
    }

    /// <summary>Plays toward the last pose at another speed, such as a faster opening on an event.</summary>
    /// <param name="unitsPerFrame">Ticks or pixels per pose. Values below one use one unit.</param>
    public void PlayForward(int unitsPerFrame) => Play(1, unitsPerFrame > 0 ? unitsPerFrame : 1);

    /// <summary>Plays toward the first pose at the backward speed. Calling it again while it plays backward keeps
    /// its progress.</summary>
    public void PlayBackward()
    {
        if (direction == -1 && speed == backwardDuration) return;
        Play(-1, backwardDuration);
    }

    /// <summary>Plays toward the first pose at another speed, such as a faster retreat when the player is hit.</summary>
    /// <param name="unitsPerFrame">Ticks or pixels per pose. Values below one use one unit.</param>
    public void PlayBackward(int unitsPerFrame) => Play(-1, unitsPerFrame > 0 ? unitsPerFrame : 1);

    // A new direction starts from the pose on screen, which lasts the full duration of the new speed. In the same
    // direction, a new speed applies at once: the pose lasts at most that long.
    void Play(int toward, int duration)
    {
        if (frame == (toward > 0 ? last : first))
        {
            direction = 0;
            remaining = 0;
            return;
        }
        if (direction != toward)
        {
            direction = toward;
            remaining = duration;
        }
        else if (remaining > duration) remaining = duration;
        speed = duration;
    }

    /// <summary>Stops on the first pose.</summary>
    public void Reset()
    {
        frame = first;
        direction = 0;
        remaining = 0;
    }

    /// <summary>Consumes one tick or pixel and returns the resulting frame.</summary>
    public int Advance()
    {
        if (direction == 0 || --remaining > 0) return frame;
        frame += direction;
        if (frame == (direction > 0 ? last : first))
        {
            direction = 0;
            remaining = 0;
        }
        else remaining = speed;
        return frame;
    }

    /// <summary>Consumes progress and returns the resulting frame. The transition stops as soon as it shows the pose
    /// at the end it plays toward.</summary>
    /// <param name="units">Elapsed ticks or absolute distance travelled. Zero or negative values leave the pose unchanged.</param>
    public int Advance(int units)
    {
        if (direction == 0 || units <= 0) return frame;
        int end = direction > 0 ? last : first, left = units;
        while (left >= remaining)
        {
            left -= remaining;
            frame += direction;
            if (frame == end)
            {
                direction = 0;
                remaining = 0;
                return frame;
            }
            remaining = speed;
        }
        remaining -= left;
        return frame;
    }
}
