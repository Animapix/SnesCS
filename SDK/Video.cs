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
