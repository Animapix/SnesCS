// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Kinds of hardware resource whose ownership the SDK checks.</summary>
public static class HardwareResource
{
    /// <summary>No conflict.</summary>
    public const int None = 0;
    /// <summary>DMA or HDMA channel, from 0 to 7.</summary>
    public const int DmaChannel = 1;
    /// <summary>OAM sprite slot, from 0 to 127.</summary>
    public const int SpriteSlot = 2;
    /// <summary>VRAM word address, from 0 to 0x7FFF.</summary>
    public const int VramWord = 3;
    /// <summary>OBJ tile, from 0 to 511.</summary>
    public const int SpriteTile = 4;
    /// <summary>CGRAM color, from 0 to 255.</summary>
    public const int Color = 5;
}

/// <summary>Holders of a DMA channel.</summary>
public static class HardwareOwner
{
    /// <summary>Free channel, or a memory range whose holder the SDK does not record.</summary>
    public const int None = 0;
    /// <summary>The SDK: channel 0 for the sprite table, channel 1 for the video loads and the transfer queue.</summary>
    public const int Sdk = 1;
    /// <summary>S-DD1 decompression, on channel 3.</summary>
    public const int Sdd1 = 2;
    /// <summary>A RasterEffect.</summary>
    public const int RasterEffect = 3;
    /// <summary>The game, through Dma.Reserve or Dma.ConfigureHdma.</summary>
    public const int Game = 4;
}

/// <summary>Records the overlaps between declared hardware resources. A claim that overlaps another one is refused
/// or reported here; with the SnesDiagnostics build property set to true, it also stops the ROM on a red screen.</summary>
public static class Ownership
{
    static int count;
    static int resource;
    static int index;
    static int holder;

    /// <summary>Number of overlaps reported since the start or the last ClearConflicts.</summary>
    public static int ConflictCount => count;
    /// <summary>Kind of resource of the last overlap: a HardwareResource constant.</summary>
    public static int ConflictResource => resource;
    /// <summary>First channel, slot, word, tile or color of the last overlap.</summary>
    public static int ConflictIndex => index;
    /// <summary>Holder of the channel of the last overlap: a HardwareOwner constant, None for memory ranges.</summary>
    public static int ConflictHolder => holder;

    /// <summary>Forgets the overlaps reported so far.</summary>
    public static void ClearConflicts()
    {
        count = 0;
        resource = HardwareResource.None;
        index = 0;
        holder = HardwareOwner.None;
    }

    internal static void Report(int kind, int at, int owner)
    {
        count++;
        resource = kind;
        index = at;
        holder = owner;
#if SNES_DIAGNOSTICS
        Stop();
#endif
    }

    // Native: the SDK's safety stop, black screen with a red backdrop.
    static void Stop() => throw new System.PlatformNotSupportedException();
}
