// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Collision
{
    /// <summary>Returns true if two rectangles share an area. Supply each rectangle's top-left corner, width, and height. Touching edges alone return false.</summary>
    /// <param name="ax">Left edge of rectangle A.</param>
    /// <param name="ay">Top edge of rectangle A.</param>
    /// <param name="widthA">Width of rectangle A.</param>
    /// <param name="heightA">Height of rectangle A.</param>
    /// <param name="bx">Left edge of rectangle B.</param>
    /// <param name="by">Top edge of rectangle B.</param>
    /// <param name="widthB">Width of rectangle B.</param>
    /// <param name="heightB">Height of rectangle B.</param>
    public static bool RectanglesOverlap(int ax,int ay,int widthA,int heightA,int bx,int by,int widthB,int heightB) =>
        widthA>0 && heightA>0 && widthB>0 && heightB>0 &&
        ax+widthA>bx && ax<bx+widthB && ay+heightA>by && ay<by+heightB;
}
