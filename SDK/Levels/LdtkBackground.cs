// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A Mode 1 background composed at build time from LDtk tile layers.</summary>
public sealed class LdtkBackground
{
    readonly int descriptor, index, mapBase;
    readonly TilemapStream? stream;
    bool drawn;
    /// <summary>Width of the level in pixels.</summary>
    public readonly int Width;
    /// <summary>Height of the level in pixels.</summary>
    public readonly int Height;

    /// <summary>Opens a visual group. LDtk stack order determines the result at overlapping pixels.</summary>
    /// <param name="resource">Literal path and selection, for example "Levels/World.ldtk#Level_0/BG1:Terrain,Decor".</param>
    public LdtkBackground(string resource)
    {
        descriptor = Graphics.GetDescriptor(resource);
        if (Bus.Read8(descriptor + 24) == 10)
        {
            Width = Graphics.ReadInt32(descriptor + 12);
            Height = Graphics.ReadInt32(descriptor + 16);
            index = Graphics.ReadInt32(descriptor + 20) - 1;
            mapBase = index == 0 ? 0x4000 : index == 1 ? 0x6800 : 0x7000;
            stream = new TilemapStream(Graphics.ReadInt32(descriptor + 28), Graphics.ReadInt32(descriptor + 32),
                Graphics.ReadInt32(descriptor + 36), Graphics.ReadInt32(descriptor + 40), 8, mapBase);
        }
    }

    /// <summary>Uploads the group during forced blank. Initialize BG1 first, followed by any auxiliary backgrounds.</summary>
    public bool Draw()
    {
        if (VideoScene.BlocksSdkBackgrounds || stream == null) return false;
        int layer = 1 << index;
        int tileBase = index == 0 ? 0x2000 : index == 1 ? 0x6000 : 0x7800;
        if (index == 0)
        {
            Tilemap.ActiveMapEnd = mapBase + 2048;
            Tilemap.FontLayers = 0;
            Tilemap.BackdropLayers = 0;
            Ppu.SetMode(1, 0);
            Bus.Write8(Registers.BG12NBA, 2);
        }
        else
        {
            int reservedStart = index == 1 ? 0x6000 : mapBase;
            if (Tilemap.ActiveMapEnd > reservedStart || (Tilemap.FontLayers & layer) != 0) return false;
            if (Tilemap.ActiveMapEnd == 0) Ppu.SetMode(1, 0);
            if (index == 1) Bus.Write8(Registers.BG12NBA, 0x62);
            else Bus.Write8(Registers.BG34NBA, 7);
            Tilemap.BackdropLayers |= layer;
        }
        Video.LoadVram(Graphics.ReadInt32(descriptor), tileBase, Graphics.ReadInt32(descriptor + 4));
        int colors = Graphics.ReadInt32(descriptor + 8) + 2;
        if (index == 0)
        {
            int count = Graphics.ReadInt32(descriptor + 44);
            for (int i = 0; i < count; i++)
            {
                int slot = i == 0 ? 1 : i + 2;
                Video.LoadPalette(colors + i * 32, slot * 16 + 1, 30);
            }
        }
        else Video.LoadPalette(colors, index == 1 ? 33 : 9, index == 2 ? 6 : 30);
        Ppu.SetTilemap(index, mapBase, 1);
        stream.Reset();
        drawn = true;
        SetCamera(0, 0);
        return true;
    }

    /// <summary>Streams the visible tiles and scrolls this background independently. Call during VBlank or forced blank.</summary>
    /// <param name="x">Horizontal camera offset in world pixels.</param>
    /// <param name="y">Vertical camera offset in world pixels.</param>
    public void SetCamera(int x, int y = 0)
    {
        if (!drawn || stream == null) return;
        int cx = x > Width - 256 ? Width - 256 : x;
        int cy = y > Height - 224 ? Height - 224 : y;
        if (cx < 0) cx = 0;
        if (cy < 0) cy = 0;
        stream.MoveWindow(cx, cy);
        Ppu.SetScroll(index, cx & 511, cy - 1);
    }
}
