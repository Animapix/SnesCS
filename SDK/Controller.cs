// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Tracks the button state of one SNES controller between reads.</summary>
public sealed class Controller
{
    readonly int port;
    int previous;
    int current;
    int[]? pressTimes;

    /// <summary>Creates a controller with all buttons initially up.</summary>
    /// <param name="port">Controller port, 0 for player one (default) or 1 for player two. With a Multitap, 2 to 4 for players three to five.</param>
    public Controller(int port = 0)
    {
        this.port = port;
    }

    /// <summary>Samples this controller. Call once per frame after SnesConsole.WaitForFrame, before querying any buttons.</summary>
    public void Read()
    {
        Sample();
        TrackPressTimes();
    }

    // The ROM compiler uses this body directly when repetition is unused.
    void Sample()
    {
        previous = current;
        current = port < 2 ? SnesConsole.ReadController(port) : Multitap.Buttons(port);
    }

    // The ROM compiler uses this body instead of Sample when the game never calls Multitap.Detect.
    void SampleTwoPorts()
    {
        previous = current;
        current = SnesConsole.ReadController(port);
    }

    /// <summary>Returns true while the button is held at the latest read.</summary>
    /// <param name="button">Button to check, such as Button.Left.</param>
    public bool IsButtonDown(int button) => (current & button) != 0;

    /// <summary>Returns true if the button went from up to down between the last two reads. Checking it does not consume the press.</summary>
    /// <param name="button">Button to check, such as Button.A.</param>
    public bool IsButtonPressed(int button) => (current & ~previous & button) != 0;

    // Slots 0..11 store press timestamps. Slot 12 is this controller's clock.
    void TrackPressTimes()
    {
        int changed = (current & ~previous & 0xfff0) >> 4;
        if (pressTimes == null)
        {
            if (changed == 0) return;
            pressTimes = new int[13];
        }
        int now = pressTimes[12] + 1;
        pressTimes[12] = now;
        int index = 0;
        while (changed != 0)
        {
            if ((changed & 1) != 0) pressTimes[index] = now;
            changed >>= 1;
            index++;
        }
    }

    /// <summary>Returns true on the first press and at the configured repeat times while held. Queries do not consume the result.</summary>
    /// <param name="button">One Button constant. An empty or combined mask returns false.</param>
    /// <param name="delay">Number of subsequent reads before the first repeat. Must be positive.</param>
    /// <param name="interval">Number of reads between later repeats. Must be positive. Invalid timing returns false even on the first press.</param>
    public bool IsButtonRepeated(int button, int delay = 15, int interval = 4)
    {
        if ((current & button) == 0 || delay < 1 || interval < 1 ||
            (button & 0xfff0) != button || (button & (button - 1)) != 0) return false;
        if ((previous & button) == 0) return true;
        int index = 0;
        int mask = button;
        while (mask > Button.R)
        {
            mask >>= 1;
            index++;
        }
        int age = unchecked(pressTimes![12] - pressTimes[index]) & int.MaxValue;
        if (age < delay) return false;
        int elapsed = age - delay;
        return elapsed == 0 || interval == 1 || elapsed % interval == 0;
    }
}
