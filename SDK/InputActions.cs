// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Maps game-defined action IDs to buttons on one sampled controller.</summary>
public sealed class InputActions
{
    readonly Controller controller;
    readonly ushort[] buttons;

    /// <summary>Creates an initially unbound action table. Sample its controller once per update.</summary>
    /// <param name="controller">Controller that supplies the current and previous button states.</param>
    /// <param name="count">Number of action IDs, starting at zero. Nonpositive counts create an empty table.</param>
    public InputActions(Controller controller, int count)
    {
        this.controller = controller;
        buttons = new ushort[count > 0 ? count : 0];
    }

    /// <summary>Replaces an action binding. Returns false for an invalid ID or button and preserves the existing binding.</summary>
    /// <param name="action">Zero-based action ID defined by the game.</param>
    /// <param name="button">One Button constant, or zero to clear the binding.</param>
    public bool Bind(int action, int button)
    {
        if (action < 0 || action >= buttons.Length ||
            (button & 0xfff0) != button || (button & (button - 1)) != 0) return false;
        buttons[action] = (ushort)button;
        return true;
    }

    int ButtonFor(int action)
    {
        if (action < 0 || action >= buttons.Length) return 0;
        return buttons[action];
    }

    /// <summary>Returns true while the bound button is down. An unbound or invalid action returns false.</summary>
    /// <param name="action">Zero-based action ID to query.</param>
    public bool IsDown(int action) => controller.IsButtonDown(ButtonFor(action));

    /// <summary>Returns true on the sampled press of the bound button. Queries do not consume the press.</summary>
    /// <param name="action">Zero-based action ID to query.</param>
    public bool IsPressed(int action) => controller.IsButtonPressed(ButtonFor(action));

    /// <summary>Returns the bound button's repeat state, using the same timing as Controller.IsButtonRepeated.</summary>
    /// <param name="action">Zero-based action ID to query.</param>
    /// <param name="delay">Positive number of subsequent reads before the first repeat.</param>
    /// <param name="interval">Positive number of reads between later repeats.</param>
    public bool IsRepeated(int action, int delay = 15, int interval = 4) =>
        controller.IsButtonRepeated(ButtonFor(action), delay, interval);
}
