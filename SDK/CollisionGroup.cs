// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>A fixed set of axis-aligned rectangles with stable, zero-based IDs.</summary>
public sealed class CollisionGroup
{
    // Each row contains x, y, width and height.
    // A zero-width row is empty, including all rows in a newly allocated array.
    readonly int[,] bounds;

    /// <summary>Reserves the rectangles in work RAM. All slots start empty.</summary>
    /// <param name="capacity">Number of IDs to reserve, starting at zero.</param>
    public CollisionGroup(int capacity) => bounds = new int[capacity, 4];

    /// <summary>Adds or moves a rectangle. A nonpositive dimension removes it. IDs outside the group are ignored.</summary>
    /// <param name="id">Stable slot from zero to capacity minus one.</param>
    /// <param name="x">Left edge in pixels.</param>
    /// <param name="y">Top edge in pixels.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    public void Set(int id, int x, int y, int width, int height)
    {
        if (id < 0 || id >= bounds.GetLength(0)) return;
        bounds[id, 0] = x;
        bounds[id, 1] = y;
        bounds[id, 2] = width > 0 && height > 0 ? width : 0;
        bounds[id, 3] = height;
    }

    /// <summary>Empties a slot. The ID can be reused immediately. IDs outside the group are ignored.</summary>
    /// <param name="id">Slot to remove.</param>
    public void Remove(int id)
    {
        if (id >= 0 && id < bounds.GetLength(0)) bounds[id, 2] = 0;
    }

    /// <summary>Returns the first overlapping ID at or after start, or -1. Touching edges alone do not overlap.</summary>
    /// <param name="x">Left edge of the query, in the same coordinates as the group.</param>
    /// <param name="y">Top edge of the query.</param>
    /// <param name="width">Query width in pixels. Nonpositive values give no hits.</param>
    /// <param name="height">Query height in pixels. Nonpositive values give no hits.</param>
    /// <param name="start">First ID to test. Pass the previous hit plus one to continue. An out-of-range start gives no hits.</param>
    /// <returns>The lowest matching ID, or -1 when none matches.</returns>
    public int Find(int x, int y, int width, int height, int start = 0)
    {
        if (start < 0 || width <= 0 || height <= 0) return -1;
        int capacity = bounds.GetLength(0);
        for (int id = start; id < capacity; id++)
        {
            int storedWidth = bounds[id, 2];
            if (storedWidth > 0 && SharesAxis(x, width, bounds[id, 0], storedWidth) &&
                SharesAxis(y, height, bounds[id, 1], bounds[id, 3])) return id;
        }
        return -1;
    }

    // Unsigned distance between ordered signed origins is exact, even when
    // the two positions straddle zero or an exclusive end exceeds int.MaxValue.
    static bool SharesAxis(int a, int sizeA, int b, int sizeB) =>
        a < b ? unchecked((uint)(b - a)) < (uint)sizeA : unchecked((uint)(a - b)) < (uint)sizeB;
}
