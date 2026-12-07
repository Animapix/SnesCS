// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Reserves reusable zero-based IDs. The caller owns the data associated with each ID.</summary>
public sealed class IndexPool
{
    // A link is the distance from id + 1 to the next free slot, modulo the
    // storage width. Thus zero-filled slots form the initial ascending chain.
    // All ones would point back to the slot itself: reserve it for "in use".
    readonly byte[]? small;
    readonly ushort[]? large;
    int head; // capacity marks the end of the chain.

    /// <summary>Allocates the ID table once. All slots are initially available.</summary>
    /// <param name="capacity">Number of slots to reserve. Zero or a negative value creates an empty pool.</param>
    public IndexPool(int capacity)
    {
        if (capacity <= byte.MaxValue) small = new byte[capacity > 0 ? capacity : 0];
        else large = new ushort[capacity];
    }

    /// <summary>Acquires the most recently released slot, or the next unused slot in ascending order.</summary>
    /// <returns>An ID from zero to capacity minus one, or -1 if the pool is full.</returns>
    public int Acquire()
    {
        int id = head;
        if (small != null)
        {
            if (id == small.Length) return -1;
            head = (id + 1 + small[id]) & byte.MaxValue;
            small[id] = byte.MaxValue;
        }
        else
        {
            if (id == large!.Length) return -1;
            head = (id + 1 + large[id]) & ushort.MaxValue;
            large[id] = ushort.MaxValue;
        }
        return id;
    }

    /// <summary>Makes an acquired slot available for reuse. Its associated data is owned by the caller.</summary>
    /// <param name="id">A currently acquired ID from this pool. Out-of-range and inactive IDs are ignored.</param>
    public void Release(int id)
    {
        if (small != null)
        {
            if ((uint)id >= (uint)small.Length || small[id] != byte.MaxValue) return;
            small[id] = unchecked((byte)(head - id - 1));
        }
        else
        {
            if ((uint)id >= (uint)large!.Length || large[id] != ushort.MaxValue) return;
            large[id] = unchecked((ushort)(head - id - 1));
        }
        head = id;
    }
}
