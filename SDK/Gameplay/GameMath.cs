// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Integer maths for games: square root, angle between two points, distance and speed toward a target.
/// Angles use the convention of Subpixel.Sin and Subpixel.Cos: 256 steps per turn, 0 points right, 64 down.</summary>
public static class GameMath
{
    /// <summary>Square root rounded down. A negative value gives 0.</summary>
    /// <param name="value">Value from 0 to int.MaxValue.</param>
    public static int Sqrt(int value) => throw new System.PlatformNotSupportedException();

    /// <summary>Angle of the direction from one point to another, from 0 to 255: 0 points right, 64 down,
    /// 128 left and 192 up. Within one step of the exact angle. A zero vector gives 0.</summary>
    /// <param name="dx">Horizontal distance to the target: target X minus start X.</param>
    /// <param name="dy">Vertical distance to the target, positive downward.</param>
    public static int Angle(int dx, int dy) => throw new System.PlatformNotSupportedException();

    /// <summary>Length of the vector (dx, dy), within 1 % and one unit of the exact value. Exact on the axes.</summary>
    /// <param name="dx">Horizontal distance, up to ±1,073,741,823.</param>
    /// <param name="dy">Vertical distance, up to ±1,073,741,823.</param>
    public static int Distance(int dx, int dy) => throw new System.PlatformNotSupportedException();

    /// <summary>Horizontal part of a speed in a direction: speed × Cos(angle) / 256, rounded toward zero.</summary>
    /// <param name="angle">Direction, 256 steps per turn, for example from Angle.</param>
    /// <param name="speed">Speed in any unit, for example subpixels per frame, up to ±8,388,607.</param>
    public static int VelocityX(int angle, int speed) => throw new System.PlatformNotSupportedException();

    /// <summary>Vertical part of a speed in a direction, positive downward: speed × Sin(angle) / 256, rounded toward zero.</summary>
    /// <param name="angle">Direction, 256 steps per turn, for example from Angle.</param>
    /// <param name="speed">Speed in any unit, for example subpixels per frame, up to ±8,388,607.</param>
    public static int VelocityY(int angle, int speed) => throw new System.PlatformNotSupportedException();
}
