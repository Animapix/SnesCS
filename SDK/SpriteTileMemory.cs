// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

internal static class SpriteTileMemory
{
    static readonly int[] rows = new int[32];

    internal static void Reset()
    {
        for (int i = 0; i < rows.Length; i++) rows[i] = 0;
    }

    internal static int Reserve(int count, int alignment, int firstTile)
    {
        if (count < 1 || count > 512 || alignment < 1 || alignment > 512 ||
            (alignment & (alignment - 1)) != 0 || firstTile < -1 ||
            (firstTile >= 0 && (firstTile & (alignment - 1)) != 0)) return -1;

        int start = firstTile < 0 ? 0 : firstTile;
        while (start <= 512 - count)
        {
            int tile = start;
            while (tile < start + count && (rows[tile >> 4] & (1 << (tile & 15))) == 0) tile++;
            if (tile == start + count)
            {
                for (tile = start; tile < start + count; tile++) rows[tile >> 4] |= 1 << (tile & 15);
                return start;
            }
            if (firstTile >= 0) return -1;
            start = (tile + alignment) & -alignment;
        }
        return -1;
    }
}
