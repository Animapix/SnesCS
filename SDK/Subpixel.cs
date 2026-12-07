// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Signed fixed-point coordinates with eight fractional bits. One pixel is 256 units.</summary>
public static class Subpixel
{
    /// <summary>Number of fixed-point units in one pixel.</summary>
    public const int One = 256;

    /// <summary>Converts whole pixels to fixed-point units, saturating at the limits of Int32.</summary>
    /// <param name="pixels">Signed whole-pixel coordinate or distance.</param>
    public static int FromPixels(int pixels)
    {
        if (pixels > (int.MaxValue >> 8)) return int.MaxValue;
        if (pixels < (int.MinValue >> 8)) return int.MinValue;
        return pixels << 8;
    }

    /// <summary>Returns the pixel containing the position, rounding toward negative infinity.</summary>
    /// <param name="position">Signed coordinate in fixed-point units.</param>
    public static int ToPixels(int position) => position >> 8;

    /// <summary>Adds a signed displacement, saturating at the limits of Int32.</summary>
    /// <param name="position">Current coordinate in fixed-point units.</param>
    /// <param name="delta">Displacement in the same units. Half a pixel is One / 2.</param>
    public static int Add(int position, int delta)
    {
        int sum = unchecked(position + delta);
        if (((position ^ sum) & (delta ^ sum)) < 0)
            return position < 0 ? int.MinValue : int.MaxValue;
        return sum;
    }

    /// <summary>Vertical component of a unit direction in fixed-point units. Positive points down the screen.</summary>
    /// <param name="angle">Clockwise angle, with 256 steps per turn and zero pointing right.</param>
    public static int Sin(int angle)
    {
        int phase = angle & 255;
        int index = phase & 63;
        if ((phase & 64) != 0) index = 64 - index;
        int value = Angles.QuarterWave[index];
        return phase < 128 ? value : -value;
    }

    /// <summary>Horizontal component of a unit direction in fixed-point units.</summary>
    /// <param name="angle">Clockwise angle, with 256 steps per turn and zero pointing right.</param>
    public static int Cos(int angle) => Sin((angle & 255) + 64);

    // Keep the lookup table independent of the coordinate-only path.
    static class Angles
    {
        internal static readonly ushort[] QuarterWave = {
            0, 6, 13, 19, 25, 31, 38, 44, 50, 56, 62, 68, 74, 80, 86, 92,
            98, 104, 109, 115, 121, 126, 132, 137, 142, 147, 152, 157, 162, 167, 172, 177,
            181, 185, 190, 194, 198, 202, 206, 209, 213, 216, 220, 223, 226, 229, 231, 234,
            237, 239, 241, 243, 245, 247, 248, 250, 251, 252, 253, 254, 255, 255, 256, 256,
            256
        };
    }
}
