// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Samples a SNES Mouse connected directly to a controller port.</summary>
public sealed class SnesMouse
{
    readonly int port;
    int buttons, pressed;

    /// <summary>Horizontal displacement in the latest sample, positive to the right.</summary>
    public int DeltaX { get; private set; }
    /// <summary>Vertical displacement in the latest sample, positive downwards.</summary>
    public int DeltaY { get; private set; }
    /// <summary>Whether the latest sample contains a mouse signature.</summary>
    public bool IsConnected { get; private set; }

    /// <summary>Selects physical port 0 or 1. An invalid port remains disconnected.</summary>
    public SnesMouse(int port = 0)
    {
        this.port = port;
    }

    /// <summary>Samples the mouse once after WaitForFrame, when automatic polling has completed.</summary>
    public void Read()
    {
        int header = port == 0 || port == 1 ? Input.ReadAutoJoypad(port) : 0;
        IsConnected = (header & 0xff0f) == 1;
        // Automatic polling consumed the header. Continue the same packet.
        int motion = IsConnected ? Input.ReadSerial(port, 16) : 0;
        int previous = buttons;
        buttons = IsConnected ? header & 0xc0 : 0;
        pressed = buttons & ~previous;
        DeltaX = IsConnected ? Input.DecodeMouseMotion(motion & 0xff) : 0;
        DeltaY = IsConnected ? Input.DecodeMouseMotion((motion >> 8) & 0xff) : 0;
    }

    /// <summary>Reports whether the left button is held.</summary>
    public bool LeftDown => (buttons & 0x40) != 0;
    /// <summary>Reports whether the right button is held.</summary>
    public bool RightDown => (buttons & 0x80) != 0;
    /// <summary>Reports a new left press in the latest sample.</summary>
    public bool LeftPressed => (pressed & 0x40) != 0;
    /// <summary>Reports a new right press in the latest sample.</summary>
    public bool RightPressed => (pressed & 0x80) != 0;
}
