// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Repeats a schedule over a fixed number of game updates. A new cadence starts at phase zero.</summary>
public sealed class FrameCadence
{
    readonly int interval, phaseMask;
    int current;

    /// <summary>Creates a cadence. One runs every update. Zero or a negative interval disables it.</summary>
    /// <param name="interval">Number of game updates in one cycle.</param>
    public FrameCadence(int interval)
    {
        this.interval = interval;
        int mask = interval - 1;
        phaseMask = interval > 0 && (interval & mask) == 0 ? mask : -1;
    }

    /// <summary>Checks whether work is due on this update. Repeated calls leave the schedule unchanged.</summary>
    /// <param name="phase">Offset in the cycle. A nonnegative object ID is distributed across the interval. A negative phase is never due.</param>
    public bool IsDue(int phase = 0)
    {
        if (phase < 0 || interval <= 0) return false;
        if (phaseMask >= 0) return (phase & phaseMask) == current;
        return (phase < interval ? phase : phase % interval) == current;
    }

    /// <summary>Moves to the next phase. Call once at the end of each game update, after checking all objects.</summary>
    public void Advance()
    {
        if (interval <= 1) return;
        current++;
        if (current == interval) current = 0;
    }
}
