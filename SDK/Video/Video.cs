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
    public static void SetBrightness(int level)
    {
        display = (level & 15) ^ 0x80;
        Bus.Write8(0x2100, level & 15);
    }
    /// <summary>Temporarily blanks the display for video memory transfers. Call SetBrightness to show the image again.</summary>
    public static void ForceBlank()
    {
        display = 0;
        Bus.Write8(0x2100, 128);
    }

    // INIDISP as the game last set it, XOR $80: 0 after reset, in forced blank. SetBrightness, ForceBlank,
    // ScreenFade.Advance and SnesConsole.Initialize keep it. A streamed background that reloads most of its window
    // forces blank, then puts this value back (Compiler/Translation/SdkFastPaths/Translator.Tilemap.cs).
    internal static int display;
    // 1 when that reload ended after vertical blank: the next WaitForFrame writes display back to INIDISP.
    // No C# code writes it: reload_show in Native/display-reload.asm sets it to 1, and the WaitForFrame code that
    // Compiler/Program.cs emits restores INIDISP and clears it. Hence CS0649 is disabled for this field only.
#pragma warning disable CS0649
    internal static int pendingDisplay;
#pragma warning restore CS0649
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

    // Transfer queue: up to 16 copies, sent in order by WaitForFrame during vertical blank,
    // within a byte budget per frame. Uses DMA channel 1.

    /// <summary>Queues a copy to VRAM, sent by DMA during a coming vertical blank. Returns false when the queue is full or the copy is invalid.</summary>
    /// <param name="address">24-bit source bus address, in ROM or WRAM. The data must fit within one bank and stay unchanged until the copy is sent.</param>
    /// <param name="vramWordAddress">Destination address in VRAM, in 16-bit words, from 0 to 0x7FFF.</param>
    /// <param name="byteCount">Number of bytes, from 1 to the transfer budget of a frame.</param>
    public static bool QueueVram(int address, int vramWordAddress, int byteCount) =>
        Enqueue(address, vramWordAddress, byteCount, 0);

    /// <summary>Queues a copy to palette memory, sent by DMA during a coming vertical blank. Returns false when the queue is full or the copy is invalid.</summary>
    /// <param name="address">24-bit source bus address of the colors, two bytes each. The data must stay unchanged until the copy is sent.</param>
    /// <param name="index">First palette entry to overwrite, from 0 to 255.</param>
    /// <param name="byteCount">Number of bytes, two per color, without going past entry 255.</param>
    public static bool QueuePalette(int address, int index, int byteCount) =>
        Enqueue(address, index, byteCount, 1);

    /// <summary>Queues 8 × 8 tiles of a PNG for VRAM, for example the next frame of an animated tile. Tiles are numbered left to right, then top to bottom. Returns false when the queue is full or the range is invalid.</summary>
    /// <param name="fileName">Project-relative PNG path, converted to 4bpp tiles as for LoadBackground.</param>
    /// <param name="vramWordAddress">Destination address in VRAM, in 16-bit words.</param>
    /// <param name="firstTile">Number of the first 8 × 8 tile of the PNG to send.</param>
    /// <param name="tileCount">Number of consecutive tiles, 32 bytes each.</param>
    public static bool QueueTiles(string fileName, int vramWordAddress, int firstTile, int tileCount)
    {
        int p = GetDescriptor(fileName);
        if (Bus.Read8(p + 24) != 1 || firstTile < 0 || tileCount <= 0) return false;
        int size = Graphics.ReadInt32(p + 4);
        if (tileCount > size >> 5 || firstTile > (size >> 5) - tileCount) return false;
        return Enqueue(Graphics.ReadInt32(p) + (firstTile << 5), vramWordAddress, tileCount << 5, 0);
    }

    /// <summary>Returns the number of queued copies not yet sent.</summary>
    public static int PendingTransfers() => throw new System.PlatformNotSupportedException();

    /// <summary>Drops the queued copies not yet sent, for example before loading another scene.</summary>
    public static void ClearTransfers() => throw new System.PlatformNotSupportedException();

    /// <summary>Sets the bytes the queue may send during one vertical blank. Zero or less restores the default: 2,048 in NTSC and 4,096 in PAL. The maximum is 16,384.</summary>
    /// <param name="bytesPerFrame">Bytes sent per frame at most. A copy larger than this is sent alone at the start of a frame.</param>
    public static void SetTransferBudget(int bytesPerFrame) =>
        StoreTransferBudget(bytesPerFrame <= 0 ? 0 : bytesPerFrame > 16384 ? 16384 : bytesPerFrame);

    static bool Enqueue(int address, int destination, int byteCount, int kind) => throw new System.PlatformNotSupportedException();
    // Immediate copy of a square OBJ block, during forced blank.
    internal static void LoadVramBlock(int address, int vramWordAddress, int side, int strideTiles)
    {
        for (int row = 0; row < side; row++)
            LoadVram(address + ((row * strideTiles) << 5), vramWordAddress + (row << 8), side << 5);
    }
    // Square OBJ block of side × side tiles, rows 256 VRAM words apart, source rows strideTiles tiles apart.
    internal static bool EnqueueBlock(int address, int vramWordAddress, int side, int strideTiles) => throw new System.PlatformNotSupportedException();
    static void StoreTransferBudget(int bytesPerFrame) => throw new System.PlatformNotSupportedException();
}
