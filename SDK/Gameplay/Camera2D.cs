// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Camera calculations in whole pixels. Each operation works on either axis and has no stored state.</summary>
public static class Camera2D
{
    /// <summary>Limits the viewport origin to the world. Returns zero if the viewport covers the world or either size is nonpositive.</summary>
    /// <param name="origin">Requested world coordinate of the left or top of the viewport.</param>
    /// <param name="worldSize">Width or height of the world in pixels.</param>
    /// <param name="viewportSize">Visible width or height in pixels.</param>
    public static int Clamp(int origin, int worldSize, int viewportSize)
    {
        if (origin <= 0 || viewportSize <= 0 || worldSize <= viewportSize) return 0;
        int last = worldSize - viewportSize;
        return origin > last ? last : origin;
    }

    /// <summary>Returns the bounded origin that places a world point at the middle pixel of the viewport when possible.</summary>
    /// <param name="target">World coordinate to center on.</param>
    /// <param name="worldSize">Width or height of the world in pixels.</param>
    /// <param name="viewportSize">Visible width or height in pixels.</param>
    public static int CenterOn(int target, int worldSize, int viewportSize)
    {
        if (target <= 0 || viewportSize <= 0) return 0;
        return Clamp(target - (viewportSize >> 1), worldSize, viewportSize);
    }

    /// <summary>Returns the signed screen offset on one axis. Offscreen coordinates are preserved. The difference must fit in an Int32.</summary>
    /// <param name="worldPosition">Position of the object in world pixels.</param>
    /// <param name="cameraOrigin">World coordinate of the left or top of the viewport.</param>
    public static int ToScreen(int worldPosition, int cameraOrigin) => worldPosition - cameraOrigin;
}
