// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>How color math combines a layer with the subscreen or the fixed color. Each component goes from 0 to 31.</summary>
public static class BlendMode
{
    /// <summary>Adds the two colors, each component capped at 31: light, glow, flash.</summary>
    public const int Add = 0x00;
    /// <summary>Adds the two colors and halves the result: 50 % transparency.</summary>
    public const int Average = 0x40;
    /// <summary>Subtracts the second color, each component floored at 0: shadow, darkening.</summary>
    public const int Subtract = 0x80;
    /// <summary>Subtracts the second color and halves the result.</summary>
    public const int SubtractHalf = 0xC0;
}

/// <summary>Color math: transparency between the main screen and the subscreen, or a tint with a fixed color.
/// Call during forced blank or right after SnesConsole.WaitForFrame, so that the whole picture changes at once.</summary>
public static class ColorMath
{
    // CGWSEL is write-only: the SDK keeps its value to change one setting at a time.
    internal static int select;

    /// <summary>Blends the selected main screen layers with the subscreen: transparency for water, glass, ghosts or a light beam.</summary>
    /// <param name="layers">Main screen layers that are blended. Combine Layer.BG1 to Layer.BG4, Layer.Sprites (palettes 4 to 7 only) and Layer.Backdrop with |.</param>
    /// <param name="subScreenLayers">Layers drawn on the subscreen, behind the blend. Where none of them covers a pixel, the fixed color stands in, black after this call.</param>
    /// <param name="mode">A BlendMode constant. BlendMode.Average gives 50 % transparency.</param>
    public static void Blend(int layers, int subScreenLayers, int mode)
    {
        Bus.Write8(Registers.TS, subScreenLayers & 0x1F);
        Bus.Write8(Registers.COLDATA, 0xE0);
        select |= 0x02;
        Bus.Write8(Registers.CGWSEL, select);
        Bus.Write8(Registers.CGADSUB, (mode & 0xC0) | (layers & 0x3F));
    }

    /// <summary>Adds or subtracts a fixed color on the selected layers: a red flash when the player is hit, night, fog, a fade to white.</summary>
    /// <param name="layers">Main screen layers that receive the color. Combine Layer.BG1 to Layer.BG4, Layer.Sprites (palettes 4 to 7 only) and Layer.Backdrop with |.</param>
    /// <param name="mode">A BlendMode constant.</param>
    /// <param name="red">Red component, from 0 to 31.</param>
    /// <param name="green">Green component, from 0 to 31.</param>
    /// <param name="blue">Blue component, from 0 to 31.</param>
    public static void Tint(int layers, int mode, int red, int green, int blue)
    {
        SetColor(red, green, blue);
        select &= 0xFD;
        Bus.Write8(Registers.CGWSEL, select);
        Bus.Write8(Registers.CGADSUB, (mode & 0xC0) | (layers & 0x3F));
    }

    /// <summary>Changes the fixed color only, for example to fade a flash out over several frames. Values are clamped to 0 through 31.</summary>
    /// <param name="red">Red component, from 0 to 31.</param>
    /// <param name="green">Green component, from 0 to 31.</param>
    /// <param name="blue">Blue component, from 0 to 31.</param>
    public static void SetColor(int red, int green, int blue)
    {
        Bus.Write8(Registers.COLDATA, 0x20 | Level(red));
        Bus.Write8(Registers.COLDATA, 0x40 | Level(green));
        Bus.Write8(Registers.COLDATA, 0x80 | Level(blue));
    }

    /// <summary>Stops color math. The subscreen layers and the windows keep their settings.</summary>
    public static void Off() => Bus.Write8(Registers.CGADSUB, 0);

    static int Level(int value) => value < 0 ? 0 : value > 31 ? 31 : value;

}

/// <summary>The two hardware windows: vertical bands, from a left edge to a right edge, that hide layers,
/// limit color math or darken part of the screen. Call during forced blank or right after SnesConsole.WaitForFrame.</summary>
public static class Windows
{
    // The window registers are write-only: the SDK keeps their values.
    static int bg12, bg34, objColor, masked;

    /// <summary>Sets the edges of window 1 or 2. The band goes from left to right inclusive; a left edge greater than the right edge gives an empty window.</summary>
    /// <param name="window">1 or 2.</param>
    /// <param name="left">Left edge in pixels, from 0 to 255.</param>
    /// <param name="right">Right edge in pixels, from 0 to 255.</param>
    public static void Set(int window, int left, int right)
    {
        int register = window == 2 ? Registers.WH2 : Registers.WH0;
        Bus.Write8(register, Edge(left));
        Bus.Write8(register + 1, Edge(right));
    }

    /// <summary>Hides the selected layers inside a window, or outside it, on the main screen and the subscreen. A layer masked by both windows is hidden where either window covers it.</summary>
    /// <param name="layers">Combine Layer.BG1 to Layer.BG4 and Layer.Sprites with |.</param>
    /// <param name="window">1 or 2.</param>
    /// <param name="outside">true hides the layers outside the window instead of inside.</param>
    public static void Mask(int layers, int window, bool outside = false)
    {
        int bits = Bits(window, outside), clear = window == 2 ? 0x0C : 0x03;
        if ((layers & Layer.BG1) != 0) bg12 = (bg12 & ~clear) | bits;
        if ((layers & Layer.BG2) != 0) bg12 = (bg12 & ~(clear << 4)) | (bits << 4);
        if ((layers & Layer.BG3) != 0) bg34 = (bg34 & ~clear) | bits;
        if ((layers & Layer.BG4) != 0) bg34 = (bg34 & ~(clear << 4)) | (bits << 4);
        if ((layers & Layer.Sprites) != 0) objColor = (objColor & ~clear) | bits;
        masked |= layers & 0x1F;
        Write();
    }

    /// <summary>Shows the selected layers everywhere again.</summary>
    /// <param name="layers">Combine Layer.BG1 to Layer.BG4 and Layer.Sprites with |.</param>
    public static void Unmask(int layers)
    {
        if ((layers & Layer.BG1) != 0) bg12 &= 0xF0;
        if ((layers & Layer.BG2) != 0) bg12 &= 0x0F;
        if ((layers & Layer.BG3) != 0) bg34 &= 0xF0;
        if ((layers & Layer.BG4) != 0) bg34 &= 0x0F;
        if ((layers & Layer.Sprites) != 0) objColor &= 0xF0;
        masked &= ~layers;
        Write();
    }

    /// <summary>Applies color math only inside a window, or only outside it: a beam of light, a pane of glass. LimitColorMath and Darken share one window choice.</summary>
    /// <param name="window">1 or 2.</param>
    /// <param name="outside">true applies color math outside the window instead of inside.</param>
    public static void LimitColorMath(int window, bool outside = false)
    {
        UseColorWindow(window, outside);
        ColorMath.select = (ColorMath.select & 0xCF) | 0x10;
        Bus.Write8(Registers.CGWSEL, ColorMath.select);
    }

    /// <summary>Turns the main screen black inside a window, or outside it: letterbox bands, a spotlight. Color math still applies on top. LimitColorMath and Darken share one window choice.</summary>
    /// <param name="window">1 or 2.</param>
    /// <param name="outside">true darkens outside the window instead of inside.</param>
    public static void Darken(int window, bool outside = false)
    {
        UseColorWindow(window, outside);
        ColorMath.select = (ColorMath.select & 0x3F) | 0x80;
        Bus.Write8(Registers.CGWSEL, ColorMath.select);
    }

    /// <summary>Removes every mask, the color math limit and the darkening. The window edges stay.</summary>
    public static void Off()
    {
        bg12 = 0; bg34 = 0; objColor = 0; masked = 0;
        Write();
        ColorMath.select &= 0x03;
        Bus.Write8(Registers.CGWSEL, ColorMath.select);
    }

    static void UseColorWindow(int window, bool outside)
    {
        objColor = (objColor & 0x0F) | (Bits(window, outside) << 4);
        Bus.Write8(Registers.WOBJSEL, objColor);
    }

    // Per layer: bit 0 inverts window 1, bit 1 enables it, bit 2 inverts window 2, bit 3 enables it.
    static int Bits(int window, bool outside) => window == 2 ? (outside ? 0x0C : 0x08) : (outside ? 0x03 : 0x02);

    static int Edge(int value) => value < 0 ? 0 : value > 255 ? 255 : value;

    static void Write()
    {
        Bus.Write8(Registers.W12SEL, bg12);
        Bus.Write8(Registers.W34SEL, bg34);
        Bus.Write8(Registers.WOBJSEL, objColor);
        Bus.Write8(Registers.TMW, masked);
        Bus.Write8(Registers.TSW, masked);
    }
}
