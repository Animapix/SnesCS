// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A bounded window on the console bus: a start address, a length and whether it may be written.
/// Reads and writes outside the window are refused instead of reaching other memory.</summary>
public sealed class MemoryView
{
    readonly int start;
    readonly int length;
    readonly bool writable;

    /// <summary>Opens a window. Work RAM ($7E0000 to $7FFFFF) may be writable. Any other window is read-only, must stay
    /// in one bank and, in banks $00-$3F and $80-$BF, in the ROM half $8000-$FFFF. An invalid window has a length of 0.</summary>
    /// <param name="address">24-bit bus address of the first byte, for example from [RomResource].</param>
    /// <param name="length">Bytes in the window, from 0.</param>
    /// <param name="writable">Allows Write8 and copies into the window; only honored in work RAM.</param>
    public MemoryView(int address, int length, bool writable = false)
    {
        if (!Valid(address, length)) return;
        start = address;
        this.length = length;
        this.writable = writable && address >= 0x7e0000 && address <= 0x7fffff;
    }

    static bool Valid(int address, int length)
    {
        if (address < 0 || length < 0 || address > 0xffffff || length > 0x1000000 - address) return false;
        if (length == 0) return true;
        int last = address + length - 1;
        if (address >= 0x7e0000 && last <= 0x7fffff) return true;
        if ((address >> 16) != (last >> 16)) return false;
        int bank = address >> 16;
        if (bank >= 0x7e && bank <= 0x7f) return false;
        if ((bank & 0x40) == 0 && (address & 0xffff) < 0x8000) return false;
        return true;
    }

    /// <summary>A writable window on the elements of a byte array.</summary>
    /// <param name="array">Array on the WRAM heap.</param>
    public static MemoryView Of(byte[] array) => new MemoryView(AddressOf(array), array.Length, true);

    // Native/memory-view.asm: $7E0000 + reference + 4, the first element after the array header.
    static int AddressOf(byte[] array) => throw new System.PlatformNotSupportedException();

    /// <summary>24-bit bus address of the first byte, or 0 for an invalid or empty window.</summary>
    public int Address => start;

    /// <summary>Bytes in the window.</summary>
    public int Length => length;

    /// <summary>True when Write8 and copies into the window are allowed.</summary>
    public bool IsWritable => writable;

    /// <summary>Byte at index, from 0 to 255, or -1 outside the window.</summary>
    public int Read8(int index) => index >= 0 && index < length ? Bus.Read8(start + index) : -1;

    /// <summary>Little-endian 16-bit value at index and index + 1, or -1 when either byte is outside the window.</summary>
    public int Read16(int index) =>
        index >= 0 && index < length - 1 ? Bus.Read8(start + index) | (Bus.Read8(start + index + 1) << 8) : -1;

    /// <summary>Writes the low byte of value at index. Returns false outside the window or on a read-only window.</summary>
    public bool Write8(int index, int value)
    {
        if (!writable || index < 0 || index >= length) return false;
        Bus.Write8(start + index, value);
        return true;
    }

    /// <summary>Copies count bytes from this window to another, or to another place of the same window. Overlapping
    /// ranges are copied as if through a buffer. Returns false, without copying, when a range leaves its window or
    /// the target is read-only.</summary>
    public bool CopyTo(int index, MemoryView target, int targetIndex, int count)
    {
        if (count < 0 || index < 0 || targetIndex < 0 || !target.writable) return false;
        if (count > length - index || count > target.length - targetIndex) return false;
        if (count != 0) Copy(start + index, target.start + targetIndex, count);
        return true;
    }

    // Native/memory-view.asm: byte copy upward, or downward when the target overlaps the end of the source.
    static void Copy(int source, int target, int count) => throw new System.PlatformNotSupportedException();
}
