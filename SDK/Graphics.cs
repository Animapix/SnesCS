// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Graphics
{
    static int GetDescriptor(string fileName) => throw new System.PlatformNotSupportedException();
    internal static int ReadInt32(int p) =>
        Bus.Read8(p) | (Bus.Read8(p+1)<<8) | (Bus.Read8(p+2)<<16) | (Bus.Read8(p+3)<<24);

    /// <summary>Loads PNG tiles into VRAM at the given word address and loads their 16 colors starting at colorIndex. Returns true if the tiles were loaded. Call during vertical blank or forced blank.</summary>
    /// <param name="fileName">Name of the PNG resource included in the game.</param>
    /// <param name="vramWordAddress">Destination tile address in VRAM, measured in 16-bit words.</param>
    /// <param name="colorIndex">First palette entry for the 16 background colors.</param>
    public static bool LoadBackground(string fileName,int vramWordAddress,int colorIndex)
    {
        int p=GetDescriptor(fileName);
        if(Bus.Read8(p+24)!=1) return false;
        int size=ReadInt32(p+4);
        if(size==0) return false;
        Video.LoadVram(ReadInt32(p),vramWordAddress,size);
        Video.LoadPalette(ReadInt32(p+8),colorIndex,32);
        return true;
    }
    /// <summary>Loads PNG sprite tiles at the start of VRAM and their palette at color index 128. Returns false if the resource has no sprite tiles. Call during vertical blank or forced blank.</summary>
    /// <param name="fileName">Name of the PNG sprite resource included in the game.</param>
    public static bool LoadSprite(string fileName)
    {
        int p=GetDescriptor(fileName);
        if(Bus.Read8(p+24)!=1) return false;
        int size=ReadInt32(p+16);
        if(size==0) return false;
        Video.LoadVram(ReadInt32(p+12),0,size);
        Video.LoadPalette(ReadInt32(p+8),128,32);
        return true;
    }
    /// <summary>Places the first tile loaded by LoadSprite at pixel coordinates x and y. Reuse the same sprite slot (0 to 127) to move it.</summary>
    /// <param name="slot">Sprite slot to update, from 0 to 127. Reuse it to move the same sprite.</param>
    /// <param name="x">Horizontal position in pixels.</param>
    /// <param name="y">Vertical position in pixels.</param>
    public static void DrawSprite(int slot,int x,int y) =>
        Ppu.SetSprite(slot,x,y,0,0,3,false,false,false);
}
