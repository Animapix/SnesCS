// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

internal static class SpriteTileMemory
{
    static readonly int[] rows = new int[32];

    internal static void Reset()
    {
        for (int i = 0; i < rows.Length; i++) rows[i] = 0;
    }

    // A square block of side × side tiles for one large sprite: side columns in side rows of
    // 16 tiles, aligned on side columns and within one of the two OBJ pages of 256 tiles.
    internal static int ReserveBlock(int side)
    {
        if (side < 1 || side > 8) return -1;
        int mask = (1 << side) - 1;
        for (int row = 0; row <= 32 - side; row++)
        {
            if ((row & 15) > 16 - side) continue;
            for (int column = 0; column <= 16 - side; column += side)
            {
                int bits = mask << column;
                int used = 0;
                for (int r = row; r < row + side; r++) used |= rows[r] & bits;
                if (used != 0) continue;
                for (int r = row; r < row + side; r++) rows[r] |= bits;
                return row * 16 + column;
            }
        }
        return -1;
    }

    // Gives back a block that ReserveBlock returned.
    internal static void ReleaseBlock(int tile, int side)
    {
        int bits = ~(((1 << side) - 1) << (tile & 15));
        for (int r = tile >> 4; r < (tile >> 4) + side; r++) rows[r] &= bits;
    }

    // A rectangle of width × height tiles: width columns in height rows of 16 tiles. Columns step
    // by side and rows start on a multiple of side, so sprites of side × side tiles never wrap.
    internal static int ReserveRect(int width, int height, int side)
    {
        if (width < 1 || width > 16 || height < 1 || height > 16 || side < 1 || side > 8) return -1;
        int mask = (1 << width) - 1;
        for (int row = 0; row <= 32 - height; row += side)
        {
            if ((row & 15) > 16 - height) continue;
            for (int column = 0; column <= 16 - width; column += side)
            {
                int bits = mask << column;
                int used = 0;
                for (int r = row; r < row + height; r++) used |= rows[r] & bits;
                if (used != 0) continue;
                for (int r = row; r < row + height; r++) rows[r] |= bits;
                return row * 16 + column;
            }
        }
        return -1;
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
            if (firstTile >= 0)
            {
                Ownership.Report(HardwareResource.SpriteTile, tile, HardwareOwner.None);
                return -1;
            }
            start = (tile + alignment) & -alignment;
        }
        return -1;
    }
}
