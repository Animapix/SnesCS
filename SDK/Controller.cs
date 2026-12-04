// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Tracks the button state of one SNES controller between reads.</summary>
public sealed class Controller
{
    readonly int port;
    int previous;
    int current;

    /// <summary>Creates a controller with all buttons initially up.</summary>
    /// <param name="port">Controller port, 0 for player one (default) or 1 for player two.</param>
    public Controller(int port = 0)
    {
        this.port = port;
    }

    /// <summary>Samples this controller. Call once per frame after SnesConsole.WaitForFrame, before querying any buttons.</summary>
    public void Read()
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
}
