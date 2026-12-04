// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Button
{
    public const int R = 16, L = 32, X = 64, A = 128, Start = 4096, Select = 8192, Y = 16384;
    public const int Right = 256, Left = 512, Down = 1024, Up = 2048, B = 32768;
}

public static class SnesConsole
{
    /// <summary>Sets up video and automatic controller polling, hides all sprites, and turns on the display. Call once at startup.</summary>
    public static void Initialize() => throw new System.PlatformNotSupportedException();
    /// <summary>Initializes video, hides all sprites, and enables controller polling. Keeps the display blank. Load your graphics, call WaitForFrame to upload sprite positions, then call Video.SetBrightness to show the scene.</summary>
    public static void InitializeBlank() => throw new System.PlatformNotSupportedException();
    /// <summary>Waits for vertical blank and controller polling to finish, then copies the sprite table to the console. Call once per frame in the game loop.</summary>
    public static void WaitForFrame() => throw new System.PlatformNotSupportedException();
    /// <summary>Returns the pressed-button mask for the first controller (port 0) or the second (port 1). Test individual buttons with the Button constants.</summary>
    /// <param name="port">Controller port: 0 for player one or 1 for player two.</param>
    public static int ReadController(int port) => throw new System.PlatformNotSupportedException();
    /// <summary>Places sprite tile 4 from the game's graphics at pixel coordinates x and y in sprite slot 0 to 127. Use Graphics.DrawSprite for sprites loaded from PNG files.</summary>
    /// <param name="slot">Sprite slot to update, from 0 to 127.</param>
    /// <param name="x">Horizontal position in pixels.</param>
    /// <param name="y">Vertical position in pixels.</param>
    public static void SetSpritePosition(int slot, int x, int y) => throw new System.PlatformNotSupportedException();
}
