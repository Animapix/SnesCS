// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

public static class Text
{
    internal static int DisplayAddress(int descriptor) =>
        Graphics.ReadInt32(descriptor + (Bus.Read8(descriptor + 24) == 3 ? 8 : 20));

    /// <summary>Returns the zero-based font tile for the first display character. Empty text, line breaks and missing characters use the question mark tile.</summary>
    /// <param name="text">Character or message in the project font repertoire.</param>
    public static int GetGlyphId(string text)
    {
        int code = Bus.Read8(DisplayAddress(GetDescriptor(text)));
        return code < 32 ? 31 : code - 32;
    }

    internal static string FromDescriptor(int address) => throw new System.PlatformNotSupportedException();
    internal static int GetDescriptor(string text) => throw new System.PlatformNotSupportedException();
    /// <summary>Writes ASCII text to a 32 by 32 tilemap starting at the given column and row (0 to 31). The VRAM base address is in words. Text stops at the right edge. Font tile 0 must represent a space.</summary>
    /// <param name="tilemap">Tilemap base address in VRAM, measured in 16-bit words.</param>
    /// <param name="column">Starting tile column, from 0 (left) to 31 (right).</param>
    /// <param name="row">Starting tile row, from 0 (top) to 31 (bottom).</param>
    /// <param name="text">Text using the project font repertoire to draw. Text stops at the right edge of the tilemap.</param>
    public static void Write(int tilemap,int column,int row,string text) => WriteTiles(tilemap,column,row,text,0,0);

    /// <summary>Formats a signed decimal number as ASCII into a caller-owned buffer.</summary>
    /// <param name="destination">Buffer to write into. No terminator is appended.</param>
    /// <param name="offset">Index of the first output byte.</param>
    /// <param name="value">Signed 32-bit value to format.</param>
    /// <param name="width">Fixed field width, including any minus sign.</param>
    /// <param name="zeroPad">Place zeros after the sign instead of spaces before it.</param>
    /// <returns>False for an invalid range or a value wider than the field. An overflowing value fills the field with hash characters.</returns>
    public static bool FormatNumber(byte[] destination, int offset, int value, int width, bool zeroPad = false)
    {
        if (width <= 0 || offset < 0 || offset > destination.Length || width > destination.Length - offset) return false;
        return WriteDecimal(destination, offset, value, width, zeroPad, 0, 0);
    }

    internal static bool WriteNumberTiles(int tilemap, int column, int row, int value, int width, bool zeroPad,
        int first, int attributes)
    {
        if (column < 0 || column >= 32 || row < 0 || row >= 32 || width <= 0 || width > 32 - column)
            return false;
        int address = tilemap + (row << 5) + column;
        Bus.Write8(Registers.VMAIN, 128);
        Bus.Write8(Registers.VMADDL, address);
        Bus.Write8(Registers.VMADDH, address >> 8);
        return WriteDecimal(null, 0, value, width, zeroPad, first, attributes);
    }

    // Work in the negative range so Int32.MinValue needs no special case.
    static bool WriteDecimal(byte[]? destination, int offset, int value, int width, bool zeroPad,
        int first, int attributes)
    {
        bool negative = value < 0;
        int remaining = negative ? value : -value;
        int place = -1;
        int digits = 1;
        while (digits < 10)
        {
            int nextPlace = place * 10;
            if (remaining > nextPlace) break;
            place = nextPlace;
            digits++;
        }

        int padding = width - digits - (negative ? 1 : 0);
        if (padding < 0)
        {
            for (int i = 0; i < width; i++) WriteNumberCharacter(destination, offset + i, 35, first, attributes);
            return false;
        }

        int cursor = offset;
        if (negative && zeroPad) WriteNumberCharacter(destination, cursor++, 45, first, attributes);
        int fill = zeroPad ? 48 : 32;
        for (int i = 0; i < padding; i++) WriteNumberCharacter(destination, cursor++, fill, first, attributes);
        if (negative && !zeroPad) WriteNumberCharacter(destination, cursor++, 45, first, attributes);
        while (digits > 0)
        {
            int digit = 0;
            while (remaining <= place)
            {
                remaining -= place;
                digit++;
            }
            WriteNumberCharacter(destination, cursor++, 48 + digit, first, attributes);
            place /= 10;
            digits--;
        }
        return true;
    }

    static void WriteNumberCharacter(byte[]? destination, int offset, int character, int first, int attributes)
    {
        if (destination != null) destination[offset] = (byte)character;
        else
        {
            Bus.Write8(Registers.VMDATAL, first + character - 32);
            Bus.Write8(Registers.VMDATAH, attributes);
        }
    }

    internal static void WriteTiles(int tilemap,int column,int row,string text,int first,int attributes)
    {
        if(column<0 || column>=32 || row<0 || row>=32) return;
        int address=tilemap+(row<<5)+column;
        Bus.Write8(Registers.VMAIN,128);
        Bus.Write8(Registers.VMADDL,address); Bus.Write8(Registers.VMADDH,address>>8);
        int p=DisplayAddress(GetDescriptor(text));
        for(int x=column;x<32;x++)
        {
            int c=Bus.Read8(p++);
            if(c==0) return;
            Bus.Write8(Registers.VMDATAL,first+c-32); Bus.Write8(Registers.VMDATAH,attributes);
        }
    }
}
