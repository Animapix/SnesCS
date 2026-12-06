// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>A deterministic, independent sequence of random integers for gameplay.</summary>
public sealed class GameRandom
{
    int state;
    int bytePool;

    /// <summary>Starts a sequence. Equal seeds and calls produce equal results.</summary>
    /// <param name="seed">Initial 32-bit state. The default is 1234. Zero and negative seeds are valid.</param>
    public GameRandom(int seed = 1234) => state = seed;

    /// <summary>Draws a value from zero up to the exclusive upper bound.</summary>
    /// <param name="maxExclusive">Upper bound. Values of zero or less return zero.</param>
    public int Next(int maxExclusive) => Next(0, maxExclusive);

    /// <summary>Draws a value from an inclusive lower bound up to an exclusive upper bound.</summary>
    /// <param name="minInclusive">Smallest possible result. Returned for an empty range.</param>
    /// <param name="maxExclusive">First value outside the range.</param>
    public int Next(int minInclusive, int maxExclusive)
    {
        if (minInclusive >= maxExclusive) return minInclusive;
        int last = unchecked(maxExclusive - minInclusive - 1);
        int mask = last;
        mask |= mask >>> 1;
        mask |= mask >>> 2;
        mask |= mask >>> 4;
        mask |= mask >>> 8;
        mask |= mask >>> 16;
        int value;
        do value = (last >= 0 && last <= 255 ? NextByte() : NextBits()) & mask;
        while ((value ^ int.MinValue) > (last ^ int.MinValue));
        return unchecked(minInclusive + value);
    }

    // A sentinel after the last remaining byte also preserves leading zero bytes.
    int NextByte()
    {
        int pool = bytePool;
        if (pool <= 1)
        {
            pool = NextBits();
            bytePool = (pool >>> 8) | 0x01000000;
        }
        else bytePool = pool >>> 8;
        return pool & 255;
    }

    int NextBits()
    {
        // Xorshift32 cycles through all nonzero words. Insert zero between 1
        // and its successor so every masked pattern has equal multiplicity.
        int x = state;
        if (x == 1) x = 0;
        else
        {
            if (x == 0) x = 1;
            x ^= x << 2;
            x ^= x >>> 15;
            x ^= x << 17;
        }
        state = x;
        return x;
    }
}
