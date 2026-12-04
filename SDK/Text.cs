// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Text
{
    internal static string FromDescriptor(int address) => throw new System.PlatformNotSupportedException();
    internal static int GetDescriptor(string text) => throw new System.PlatformNotSupportedException();
    /// <summary>Writes ASCII text to a 32 by 32 tilemap starting at the given column and row (0 to 31). The VRAM base address is in words. Text stops at the right edge. Font tile 0 must represent a space.</summary>
    /// <param name="tilemap">Tilemap base address in VRAM, measured in 16-bit words.</param>
    /// <param name="column">Starting tile column, from 0 (left) to 31 (right).</param>
    /// <param name="row">Starting tile row, from 0 (top) to 31 (bottom).</param>
    /// <param name="text">Printable ASCII text to draw. Text stops at the right edge of the tilemap.</param>
    public static void Write(int tilemap,int column,int row,string text) => WriteTiles(tilemap,column,row,text,0,0);

    internal static void WriteTiles(int tilemap,int column,int row,string text,int first,int attributes)
    {
        if(column<0 || column>=32 || row<0 || row>=32) return;
        int address=tilemap+(row<<5)+column;
        Bus.Write8(Registers.VMAIN,128);
        Bus.Write8(Registers.VMADDL,address); Bus.Write8(Registers.VMADDH,address>>8);
        int p=Graphics.ReadInt32(GetDescriptor(text)+20);
        for(int x=column;x<32;x++)
        {
            int c=Bus.Read8(p++);
            if(c==0) return;
            Bus.Write8(Registers.VMDATAL,first+c-32); Bus.Write8(Registers.VMDATAH,attributes);
        }
    }
}
