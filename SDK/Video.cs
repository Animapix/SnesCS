// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <param name="fileName">Name of the ROM resource whose bus address the method returns.</param>
[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class RomResourceAttribute(string fileName) : System.Attribute
{
    public string FileName { get; } = fileName;
}

public static class Video
{
    /// <summary>Enables the display and sets brightness from 0 (black) to 15 (full brightness). Call after ForceBlank to show the image again.</summary>
    /// <param name="level">Screen brightness, from 0 (black) to 15 (full brightness).</param>
    public static void SetBrightness(int level) => Bus.Write8(0x2100,level & 15);
    /// <summary>Temporarily blanks the display for video memory transfers. Call SetBrightness to show the image again.</summary>
    public static void ForceBlank() => Bus.Write8(0x2100,128);
    /// <summary>Sets the horizontal and vertical scroll offsets of background layer BG1 in pixels.</summary>
    /// <param name="x">Horizontal scroll offset of BG1 in pixels.</param>
    /// <param name="y">Vertical scroll offset of BG1 in pixels.</param>
    public static void SetBg1Scroll(int x,int y)
    {
        Bus.Write8(0x210d,x); Bus.Write8(0x210d,x>>8);
        Bus.Write8(0x210e,y); Bus.Write8(0x210e,y>>8);
    }
    internal static int GetDescriptor(string fileName) => throw new System.PlatformNotSupportedException();

    /// <summary>Copies a file into VRAM from a compressed copy in the ROM. The compiler compresses the file in 256-byte blocks. Call during forced blank.</summary>
    /// <param name="fileName">Project-relative path to a PNG (4bpp tiles, as LoadBackground) or a .bin file of little-endian VRAM words. Write it directly in the call.</param>
    /// <param name="vramWordAddress">First destination word in VRAM.</param>
    /// <param name="firstBlock">Zero-based index of the first 256-byte block to load.</param>
    /// <param name="blockCount">Maximum number of consecutive blocks to load. Defaults to the rest of the file.</param>
    public static void LoadPackedVram(string fileName, int vramWordAddress, int firstBlock = 0, int blockCount = 256)
    {
        int resource = GetDescriptor(fileName);
        int blocks = Graphics.ReadInt32(resource);
        if (firstBlock < 0 || firstBlock >= blocks || blockCount <= 0) return;
        int remaining = blocks - firstBlock;
        int count = blockCount < remaining ? blockCount : remaining;
        Bus.Write8(0x2115, 128);
        Bus.Write8(0x2116, vramWordAddress);
        Bus.Write8(0x2117, vramWordAddress >> 8);
        WritePackedBlocks(resource + 4 + firstBlock * 6, count);
    }

    private static void WritePackedBlocks(int entries, int count) => throw new System.PlatformNotSupportedException();

    // Uses channel 1. The transfer must fit in the source bank.
    static void Transfer(int address,int size,int port,int mode)
    {
        Dma.Configure(1,mode,port,address,size);
        Dma.Transfer(2);
    }
    /// <summary>Copies byteCount bytes from the console bus to VRAM using DMA channel 1. The destination address is in two-byte words. The source block must fit in one bank.</summary>
    /// <param name="address">24-bit source bus address. The data must fit within one bank.</param>
    /// <param name="vramWordAddress">Destination address in VRAM, measured in 16-bit words.</param>
    /// <param name="byteCount">Number of bytes to copy. Use an even count for complete words.</param>
    public static void LoadVram(int address,int vramWordAddress,int byteCount)
    {
        Bus.Write8(0x2115,128); Bus.Write8(0x2116,vramWordAddress); Bus.Write8(0x2117,vramWordAddress>>8);
        Transfer(address,byteCount,0x18,1);
    }
    /// <summary>Copies byteCount bytes from the console bus to palette memory starting at color index 0 to 255, using DMA channel 1. Each color takes two bytes.</summary>
    /// <param name="address">24-bit source bus address of the packed color data.</param>
    /// <param name="index">First palette entry to overwrite, from 0 to 255.</param>
    /// <param name="byteCount">Number of bytes to copy, two per color.</param>
    public static void LoadPalette(int address,int index,int byteCount)
    {
        Bus.Write8(0x2121,index); Transfer(address,byteCount,0x22,0);
    }
}
