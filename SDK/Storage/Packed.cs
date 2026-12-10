// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Files stored compressed in the ROM and expanded into a byte array in WRAM.</summary>
public static class Packed
{
    /// <summary>Size in bytes of the file once expanded. Write the file name directly in the call.</summary>
    /// <param name="fileName">Path of the file in the project. A PNG gives its 4bpp tiles; any other file its bytes.</param>
    public static int Size(string fileName) => Graphics.ReadInt32(Graphics.GetDescriptor(fileName));

    /// <summary>Expands a file stored compressed in the ROM into an array. Returns the bytes written, or 0 when the
    /// file does not fit after offset. Write the file name directly in the call.</summary>
    /// <param name="fileName">Path of the file in the project. A PNG gives its 4bpp tiles; any other file its bytes.</param>
    /// <param name="destination">Array that receives the bytes.</param>
    /// <param name="offset">Index of the first byte written.</param>
    public static int Unpack(string fileName, byte[] destination, int offset = 0)
    {
        int resource = Graphics.GetDescriptor(fileName);
        int size = Graphics.ReadInt32(resource);
        if (offset < 0 || offset > destination.Length - size) return 0;
        Expand(resource, destination, offset);
        return size;
    }

    static void Expand(int resource, byte[] destination, int offset) => throw new System.PlatformNotSupportedException();
}
