// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>A Mode 1 background strip that repeats horizontally every 256 pixels.</summary>
public sealed class BackgroundLayer
{
    readonly int horizontalRegister;
    internal BackgroundLayer(int register) { horizontalRegister = register; }

    /// <summary>Sets the horizontal scroll position during vertical blank.</summary>
    /// <param name="pixels">Camera offset in pixels. Positive values move the artwork left.</param>
    public void SetScrollX(int pixels)
    {
        Bus.Write8(horizontalRegister, pixels);
        Bus.Write8(horizontalRegister, pixels >> 8);
    }
}
