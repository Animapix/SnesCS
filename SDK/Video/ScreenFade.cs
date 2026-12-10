// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Moves between two SNES brightness levels by one level per update.</summary>
public sealed class ScreenFade
{
    int level;
    int target;

    /// <summary>Sets the starting brightness and target without writing to the PPU.</summary>
    /// <param name="from">Starting level, clamped to 0 through 15.</param>
    /// <param name="to">Target level, clamped to 0 through 15.</param>
    public void Start(int from, int to)
    {
        level = Clamp(from);
        target = Clamp(to);
    }

    /// <summary>Applies the current brightness during VBlank. Returns true at the target, including on subsequent calls.</summary>
    public bool Advance()
    {
        Video.SetBrightness(level);
        if (level == target) return true;
        if (level < target) level++;
        else level--;
        return false;
    }

    static int Clamp(int value) => value < 0 ? 0 : value > 15 ? 15 : value;
}
