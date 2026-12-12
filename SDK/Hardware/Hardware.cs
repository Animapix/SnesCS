// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <param name="symbol">Assembly label of the 65816 routine to call.</param>
[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class Routine65816Attribute(string symbol) : System.Attribute
{
    public string Symbol { get; } = symbol;
}

public static class Bus
{
    /// <summary>Reads one byte from a 24-bit console bus address and returns its value from 0 to 255.</summary>
    /// <param name="address">24-bit console bus address to read.</param>
    public static int Read8(int address) => throw new System.PlatformNotSupportedException();
    /// <summary>Writes the low eight bits of value to a 24-bit console bus address. Use the Registers constants to address hardware registers by name.</summary>
    /// <param name="address">24-bit console bus address to write to.</param>
    /// <param name="value">Byte to write. Only the lowest eight bits are used.</param>
    public static void Write8(int address, int value) => throw new System.PlatformNotSupportedException();

    /// <summary>Writes the low byte of value, then its high byte, to the same port: the order of the PPU registers
    /// that latch two writes, such as the background scroll (10D-114) and the Mode 7 matrix (11B-120).</summary>
    /// <param name="port">24-bit address of the port.</param>
    /// <param name="value">16-bit value; bits above 15 are ignored.</param>
    public static void WriteTwice(int port, int value)
    {
        Write8(port, value);
        Write8(port, value >> 8);
    }

    /// <summary>Writes the low byte of value at address, then the high byte at address + 1, in that order.
    /// Fits register pairs whose second write completes the operation, such as VMADDL/VMADDH or VMDATAL/VMDATAH with
    /// VMAIN bit 7 set, and the DMA registers.</summary>
    /// <param name="address">24-bit address of the low byte.</param>
    /// <param name="value">16-bit value; bits above 15 are ignored.</param>
    public static void Write16(int address, int value)
    {
        Write8(address, value);
        Write8(address + 1, value >> 8);
    }

    /// <summary>Reads the byte at address, then the byte at address + 1, each once, and returns them as a little-endian
    /// value from 0 to 65,535. Fits pairs such as RDVRAML/RDVRAMH, the counters OPHCT/OPVCT excepted (one port read twice).</summary>
    /// <param name="address">24-bit address of the low byte.</param>
    public static int Read16(int address)
    {
        int low = Read8(address);
        return low | (Read8(address + 1) << 8);
    }

    /// <summary>Sets the VRAM address register (VMADDL then VMADDH) to a word address, from 0 to 32,767. VRAM holds
    /// 32,768 words of two bytes: byte address 0x4000 is word address 0x2000.</summary>
    /// <param name="wordAddress">Word address in VRAM.</param>
    public static void SetVramAddress(int wordAddress) => Write16(Registers.VMADDL, wordAddress & 0x7fff);
}

public static class Palette
{
    /// <summary>Sets a palette entry. The index ranges from 0 to 255, and each red, green, or blue component ranges from 0 to 31. Index 0 sets the backdrop color. Call during vertical blank or after Video.ForceBlank.</summary>
    /// <param name="index">Palette entry to change, from 0 to 255. Use 0 for the backdrop.</param>
    /// <param name="red">Red intensity, from 0 (none) to 31 (maximum).</param>
    /// <param name="green">Green intensity, from 0 (none) to 31 (maximum).</param>
    /// <param name="blue">Blue intensity, from 0 (none) to 31 (maximum).</param>
    public static void SetColor(int index, int red, int green, int blue)
    {
        Bus.Write8(0x2121, index);
        Bus.Write8(0x2122, (red & 31) | ((green & 7) << 5));
        Bus.Write8(0x2122, ((green & 31) >> 3) | ((blue & 31) << 2));
    }

    /// <summary>Sets a palette entry from 8-bit RGB values, rounding each component to the nearest SNES intensity. Call during vertical blank or after Video.ForceBlank.</summary>
    /// <param name="index">Palette entry to change, from 0 to 255. Use 0 for the backdrop.</param>
    /// <param name="red">Red intensity, from 0 (none) to 255 (maximum).</param>
    /// <param name="green">Green intensity, from 0 (none) to 255 (maximum).</param>
    /// <param name="blue">Blue intensity, from 0 (none) to 255 (maximum).</param>
    public static void SetColorRgb8(int index, int red, int green, int blue)
    {
        SetColor(index, ToIntensity5(red), ToIntensity5(green), ToIntensity5(blue));
    }

    /// <summary>Sets a palette entry from a hexadecimal color copied from a color picker. Returns true on success. An invalid color leaves the palette unchanged. Call during vertical blank or forced blank.</summary>
    /// <param name="index">Palette entry to change, from 0 to 255. Use 0 for the backdrop.</param>
    /// <param name="color">A color in #RRGGBB format, for example "#FF8000". Uppercase and lowercase digits are accepted.</param>
    public static bool SetColorHex(int index, string color)
    {
        if (color == null) return false;
        int descriptor = Text.GetDescriptor(color);
        if (Bus.Read8(descriptor + 24) != 3) return false;
        int encoded = Graphics.ReadInt32(descriptor);
        if (encoded == 0) return false;

        int rgb = encoded - 1;
        SetColorRgb8(index, rgb >> 16, (rgb >> 8) & 255, rgb & 255);
        return true;
    }

    /// <summary>Sets the 15 opaque colors of a sprite palette to one color, for a flash: a sheet drawn with this palette
    /// keeps its shape and its transparent pixels. Call during vertical blank or forced blank.</summary>
    /// <param name="palette">Sprite palette, from 0 to 7: colors 129 to 143 for palette 0.</param>
    /// <param name="red">Red intensity, from 0 (none) to 31 (maximum).</param>
    /// <param name="green">Green intensity, from 0 (none) to 31 (maximum).</param>
    /// <param name="blue">Blue intensity, from 0 (none) to 31 (maximum).</param>
    public static void FillSpritePalette(int palette, int red, int green, int blue)
    {
        for (int i = 1; i < 16; i++) SetColor(128 + (palette & 7) * 16 + i, red, green, blue);
    }

    private static int ToIntensity5(int value)
    {
        // Exactly (value * 31 + 127) / 255 for 8-bit inputs, using only shifts and additions/subtractions.
        int scaled = (value << 5) - value + 128;
        return (scaled + (scaled >> 8)) >> 8;
    }
}
