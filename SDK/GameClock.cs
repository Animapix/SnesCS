// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Modes of GameClock.</summary>
public static class ClockMode
{
    /// <summary>One logic step per video frame: the game runs at 60 steps per second in NTSC and 50 in PAL, like most games of the time.</summary>
    public const int Regional = 0;
    /// <summary>60 logic steps per second on both consoles: in PAL, one frame in five runs two steps.</summary>
    public const int RealTime = 1;
}

/// <summary>Frame waiting and durations that stay the same on PAL (50 Hz) and NTSC (60 Hz) consoles.</summary>
public static class GameClock
{
    static int region;
    static int frameUnits;
    static int mode;
    static int fraction;
    static int frames;
    static int lateFrames;

    /// <summary>True on a 50 Hz console, read from the PPU, whatever the region of the ROM.</summary>
    public static bool IsPal
    {
        get
        {
            if (region == 0) Detect();
            return region == 2;
        }
    }

    static void Detect()
    {
        region = (Bus.Read8(Registers.STAT78) & 0x10) != 0 ? 2 : 1;
        frameUnits = region == 2 ? 6 : 5;
    }

    /// <summary>Video frames per second of the console: 50 or 60.</summary>
    public static int FramesPerSecond => IsPal ? 50 : 60;

    /// <summary>Video frames elapsed since the first Wait, missed frames included.</summary>
    public static int Frames => frames;

    /// <summary>Frames missed because the game's work took longer than one frame.</summary>
    public static int LateFrames => lateFrames;

    /// <summary>ClockMode.Regional (default) or ClockMode.RealTime.</summary>
    public static int Mode => mode;

    /// <summary>Chooses how Wait counts logic steps.</summary>
    /// <param name="clockMode">ClockMode.Regional or ClockMode.RealTime.</param>
    public static void SetMode(int clockMode)
    {
        mode = clockMode == ClockMode.RealTime ? ClockMode.RealTime : ClockMode.Regional;
        fraction = 0;
    }

    /// <summary>Waits for the next frame like SnesConsole.WaitForFrame and returns the number of logic steps to run before drawing.
    /// Regional mode: 1, or 2 after a missed frame. RealTime mode: 1 in NTSC, 1 or 2 in PAL, one more after a missed frame.
    /// A missed frame is caught up once: a longer pause, such as a loading, does not advance the game.</summary>
    public static int Wait()
    {
        // TIMEUP is set when the beam reaches line 225, the start of the vertical blank, and stays set until
        // read. Set before waiting: the game was still working when the last vertical blank began.
        // RDNMI would not do: it is also cleared at the end of the vertical blank.
        bool late = (Bus.Read8(Registers.TIMEUP) & 0x80) != 0;
        SnesConsole.WaitForFrame();
        Bus.Read8(Registers.TIMEUP);
        // Vertical timer at line 225 with automatic controller reading. The CPU masks interrupts:
        // the timer only raises the flag.
        Bus.Write8(Registers.VTIMEL, 225);
        Bus.Write8(Registers.VTIMEH, 0);
        Bus.Write8(Registers.NMITIMEN, 0x21);
        int steps = 1;
        frames++;
        if (late)
        {
            steps = 2;
            frames++;
            lateFrames++;
        }
        if (mode == ClockMode.Regional) return steps;
        // Steps of 1/60 s counted in 1/300 s: a frame lasts 5 units in NTSC and 6 in PAL.
        if (region == 0) Detect();
        fraction += frameUnits;
        if (late) fraction += frameUnits;
        steps = 0;
        while (fraction >= 5)
        {
            fraction -= 5;
            steps++;
        }
        return steps;
    }

    /// <summary>Number of video frames that lasts the given time on this console, rounded to the nearest frame.</summary>
    /// <param name="milliseconds">Duration, from 0 to 20,000,000.</param>
    public static int FramesFor(int milliseconds) => (milliseconds * FramesPerSecond + 500) / 1000;

    /// <summary>Converts a speed set for 60 frames per second into a speed per frame of this console, so that a
    /// game moving once per frame covers the same distance per second in PAL and NTSC. Use subpixel speeds
    /// (256 per pixel) to keep the rounding below one pixel per second.</summary>
    /// <param name="perFrameAt60Hz">Speed per frame at 60 Hz, up to ±300,000,000.</param>
    public static int PerFrame(int perFrameAt60Hz)
    {
        if (!IsPal) return perFrameAt60Hz;
        int scaled = perFrameAt60Hz * 6;
        return scaled >= 0 ? (scaled + 2) / 5 : -((2 - scaled) / 5);
    }
}
