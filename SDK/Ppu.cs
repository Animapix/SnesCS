// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Layer masks for the main screen and subscreen. Combine layers with the bitwise OR operator (|).</summary>
public static class Layer
{
    /// <summary>Selects no layers.</summary>
    public const int None = 0;
    /// <summary>Selects background layer 1.</summary>
    public const int BG1 = 1;
    /// <summary>Selects background layer 2.</summary>
    public const int BG2 = 2;
    /// <summary>Selects background layer 3.</summary>
    public const int BG3 = 4;
    /// <summary>Selects background layer 4.</summary>
    public const int BG4 = 8;
    /// <summary>Selects the sprite layer.</summary>
    public const int Sprites = 16;
    /// <summary>Selects the backdrop, the color behind every layer, for ColorMath only.</summary>
    public const int Backdrop = 32;
}

/// <summary>Hardware sprite dimensions in pixels, listed as small then large.</summary>
public static class SpriteSizePair
{
    /// <summary>8x8 small sprites and 16x16 large sprites.</summary>
    public const int Size8x8And16x16 = 0x00;
    /// <summary>8x8 small sprites and 32x32 large sprites.</summary>
    public const int Size8x8And32x32 = 0x20;
    /// <summary>8x8 small sprites and 64x64 large sprites.</summary>
    public const int Size8x8And64x64 = 0x40;
    /// <summary>16x16 small sprites and 32x32 large sprites.</summary>
    public const int Size16x16And32x32 = 0x60;
    /// <summary>16x16 small sprites and 64x64 large sprites.</summary>
    public const int Size16x16And64x64 = 0x80;
    /// <summary>32x32 small sprites and 64x64 large sprites.</summary>
    public const int Size32x32And64x64 = 0xA0;
    /// <summary>16x32 small sprites and 32x64 large sprites.</summary>
    public const int Size16x32And32x64 = 0xC0;
    /// <summary>16x32 small sprites and 32x32 large sprites.</summary>
    public const int Size16x32And32x32 = 0xE0;
}

public static class Ppu
{
    internal static int CurrentSpriteSizes = SpriteSizePair.Size32x32And64x64;

    /// <summary>Selects the global small and large sprite sizes using the SDK sprite tile layout in VRAM. Call during forced blank or vertical blank.</summary>
    /// <param name="sizes">One SpriteSizePair constant, shared by every sprite. SetSprite selects one size per slot with its large parameter.</param>
    public static void SetSpriteSizes(int sizes)
    {
        CurrentSpriteSizes = sizes;
        Bus.Write8(Registers.OBSEL, sizes);
    }

    /// <summary>Selects video mode 0 to 7. Bits 0 to 3 of largeTileMask enable large tiles for BG1 through BG4 in modes that support them.</summary>
    /// <param name="mode">Background mode, from 0 to 7.</param>
    /// <param name="largeTileMask">One bit per background that uses large tiles. Bits 0 to 3 select BG1 to BG4.</param>
    public static void SetMode(int mode,int largeTileMask) => Bus.Write8(0x2105,(mode & 7) | (largeTileMask << 4));
    /// <summary>Replaces the main screen layer selection and leaves the subscreen unchanged.</summary>
    /// <param name="layers">Combine Layer constants with |, for example Layer.BG1 | Layer.Sprites. Use Layer.None to hide all main screen layers.</param>
    public static void SetMainScreenLayers(int layers) => Bus.Write8(Registers.TM, layers);

    /// <summary>Selects the layers visible on the main screen and subscreen. In each mask, bits 0 to 3 enable BG1 through BG4 and bit 4 enables sprites.</summary>
    /// <param name="mainScreen">Layer mask for the main screen. Bits 0 to 3 select BG1 to BG4 and bit 4 selects sprites.</param>
    /// <param name="subScreen">Layer mask for the subscreen, using the same bit assignments as the main screen.</param>
    public static void SetScreens(int mainScreen,int subScreen)
    {
        SetMainScreenLayers(mainScreen);
        Bus.Write8(Registers.TS, subScreen);
    }
    /// <summary>Sets the tilemap for a background layer (0 for BG1 through 3 for BG4). Align the VRAM base to 0x400 words. Size values 0, 1, 2, and 3 select 32 by 32, 64 by 32, 32 by 64, and 64 by 64 tiles, respectively.</summary>
    /// <param name="layer">Background layer, from 0 (BG1) to 3 (BG4).</param>
    /// <param name="wordAddress">Tilemap base address in VRAM words, aligned to 0x400 words.</param>
    /// <param name="size">Tilemap dimensions in tiles: 0 for 32 by 32, 1 for 64 by 32, 2 for 32 by 64, or 3 for 64 by 64.</param>
    public static void SetTilemap(int layer,int wordAddress,int size) =>
        Bus.Write8(0x2107+(layer&3),((wordAddress>>8)&252)|(size&3));
    /// <summary>Sets the horizontal and vertical scroll offsets of a background layer in pixels. Layer 0 selects BG1 and layer 3 selects BG4.</summary>
    /// <param name="layer">Background layer, from 0 (BG1) to 3 (BG4).</param>
    /// <param name="x">Horizontal scroll offset in pixels.</param>
    /// <param name="y">Vertical scroll offset in pixels.</param>
    public static void SetScroll(int layer,int x,int y)
    {
        int register=0x210d+((layer&3)<<1);
        WriteTwice(register,x); WriteTwice(register+1,y);
    }
    static void WriteTwice(int register,int value)
    {
        Bus.Write8(register,value); Bus.Write8(register,value>>8);
    }
    /// <summary>Sets the Mode 7 background transformation and its center. The coefficients have eight fractional bits. Use 256, 0, 0, 256 for the identity matrix.</summary>
    /// <param name="a">Horizontal sampling step along a screen row, in units of 1/256. Use 256 for the identity matrix.</param>
    /// <param name="b">Horizontal sampling step down a screen column, in units of 1/256. Use 0 for the identity matrix.</param>
    /// <param name="c">Vertical sampling step along a screen row, in units of 1/256. Use 0 for the identity matrix.</param>
    /// <param name="d">Vertical sampling step down a screen column, in units of 1/256. Use 256 for the identity matrix.</param>
    /// <param name="centerX">Horizontal coordinate of the transformation center in pixels.</param>
    /// <param name="centerY">Vertical coordinate of the transformation center in pixels.</param>
    public static void SetMode7Matrix(int a,int b,int c,int d,int centerX,int centerY)
    {
        WriteTwice(0x211b,a); WriteTwice(0x211c,b);
        WriteTwice(0x211d,c); WriteTwice(0x211e,d);
        WriteTwice(0x211f,centerX); WriteTwice(0x2120,centerY);
    }
    /// <summary>Rotates and zooms a Mode 7 map about a map point centered in a 256 by 224 viewport. Call during blanking, with Mode 7 flipping disabled.</summary>
    /// <param name="centerX">Horizontal map coordinate in pixels.</param>
    /// <param name="centerY">Vertical map coordinate in pixels.</param>
    /// <param name="angle">Clockwise visual rotation, in 256 steps per turn.</param>
    /// <param name="zoom">Magnification in units of 1/256. 256 is actual size. Values are clamped to 64 through 1024.</param>
    public static void SetMode7Camera(int centerX, int centerY, int angle, int zoom)
    {
        int scale = zoom < 64 ? 64 : zoom > 1024 ? 1024 : zoom;
        int a = (Subpixel.Cos(angle) << 8) / scale;
        int b = (Subpixel.Sin(angle) << 8) / scale;
        SetScroll(0, centerX - 128, centerY - 112);
        SetMode7Matrix(a, b, -b, a, centerX, centerY);
    }

    /// <summary>Builds a direct mode-2 HDMA table for Mode 7 A and D in a 224-line viewport. Configure two channels with the same table and zero B and C. Build before enabling HDMA.</summary>
    /// <param name="address">Writable SNES bus address with 454 contiguous bytes in one bank.</param>
    /// <param name="horizon">Number of flat rows above the floor, clamped to 1 through 127.</param>
    /// <param name="depth">Projection scale, clamped to 1 through 127. Larger values show more map at the same distance.</param>
    public static void BuildMode7Perspective(int address, int horizon, int depth)
    {
        int rows = horizon, distance = depth, cursor = address;
        if (rows < 1) rows = 1;
        if (rows > 127) rows = 127;
        if (distance < 1) distance = 1;
        if (distance > 127) distance = 127;
        Bus.Write8(cursor, rows);
        Bus.Write8(cursor + 1, 0);
        Bus.Write8(cursor + 2, 0);
        cursor += 3;
        Bus.Write8(Registers.WRDIVL, 0);
        Bus.Write8(Registers.WRDIVH, distance);
        int row = rows;
        while (row < 224)
        {
            int count = 224 - row;
            if (count > 127) count = 127;
            Bus.Write8(cursor, 128 + count);
            cursor++;
            int end = row + count;
            while (row < end)
            {
                Bus.Write8(Registers.WRDIVB, 16 + row - rows);
                // Advance both counters while the hardware divider computes the quotient.
                row++;
                cursor += 2;
                Bus.Write8(cursor - 2, Bus.Read8(Registers.RDDIVL));
                Bus.Write8(cursor - 1, Bus.Read8(Registers.RDDIVH));
            }
        }
        Bus.Write8(cursor, 0);
    }
    /// <summary>Applies a mosaic effect to the selected backgrounds. Bit 0 selects BG1. The block size ranges from 1 to 16 pixels.</summary>
    /// <param name="size">Width and height of each mosaic block in pixels, from 1 to 16.</param>
    /// <param name="layerMask">Backgrounds to apply the effect to. Bits 0 to 3 select BG1 to BG4.</param>
    public static void SetMosaic(int size,int layerMask) => Bus.Write8(0x2106,(((size-1)&15)<<4)|(layerMask&15));
    /// <summary>Sets the left and right edges of both masking windows in pixels (0 to 255). Enable window masking separately for the desired layers.</summary>
    /// <param name="left1">Left edge of window 1 in pixels, from 0 to 255.</param>
    /// <param name="right1">Right edge of window 1 in pixels, from 0 to 255.</param>
    /// <param name="left2">Left edge of window 2 in pixels, from 0 to 255.</param>
    /// <param name="right2">Right edge of window 2 in pixels, from 0 to 255.</param>
    public static void SetWindows(int left1,int right1,int left2,int right2)
    {
        Bus.Write8(0x2126,left1); Bus.Write8(0x2127,right1);
        Bus.Write8(0x2128,left2); Bus.Write8(0x2129,right2);
    }
    /// <summary>Updates the position, tile (0 to 511), palette (0 to 7), priority (0 to 3), flip flags, and size of a sprite in slot 0 to 127. WaitForFrame uploads the changes.</summary>
    /// <param name="slot">Sprite slot to update, from 0 to 127.</param>
    /// <param name="x">Horizontal position in pixels, stored in nine bits.</param>
    /// <param name="y">Vertical position in pixels, stored in eight bits.</param>
    /// <param name="tile">Index of the first sprite tile, from 0 to 511.</param>
    /// <param name="palette">Sprite palette number, from 0 to 7.</param>
    /// <param name="priority">Sprite priority level, from 0 (lowest) to 3 (highest).</param>
    /// <param name="flipX">Set to true to mirror the sprite horizontally.</param>
    /// <param name="flipY">Set to true to mirror the sprite vertically.</param>
    /// <param name="large">Set to true for the larger of the two configured sprite sizes, or false for the smaller size.</param>
    public static void SetSprite(int slot,int x,int y,int tile,int palette,int priority,bool flipX,bool flipY,bool large)
        => throw new System.PlatformNotSupportedException();
}

public static class Dma
{
    /// <summary>Configures DMA channel 0 to 7 with its DMAP mode, B-bus port, 24-bit A-bus address, and byte count. A length of 0 means 65,536 bytes. Call Transfer to start.</summary>
    /// <param name="channel">DMA channel, from 0 to 7.</param>
    /// <param name="mode">DMAP control byte specifying transfer direction, address stepping, and transfer pattern.</param>
    /// <param name="portB">Low byte of the B-bus register address.</param>
    /// <param name="address">24-bit A-bus address where the transfer starts.</param>
    /// <param name="length">Transfer length in bytes. Use 0 for 65536 bytes.</param>
    public static void Configure(int channel,int mode,int portB,int address,int length)
    {
        int r=0x4300+((channel&7)<<4);
        Bus.Write8(r,mode); Bus.Write8(r+1,portB);
        Bus.Write8(r+2,address); Bus.Write8(r+3,address>>8); Bus.Write8(r+4,address>>16);
        Bus.Write8(r+5,length); Bus.Write8(r+6,length>>8);
    }
    /// <summary>Starts the selected DMA channels immediately. Each mask bit selects one channel. For example, 2 starts channel 1.</summary>
    /// <param name="mask">One bit per DMA channel to start. For example, 2 starts channel 1.</param>
    public static void Transfer(int mask) => Bus.Write8(0x420b,mask);
    /// <summary>Configures HDMA channel 0 to 7 for scanline transfers using the DMAP mode, B-bus port, and 24-bit table address. indirectBank selects the data bank in indirect mode.</summary>
    /// <param name="channel">HDMA channel, from 0 to 7.</param>
    /// <param name="mode">DMAP control byte specifying the transfer pattern and addressing mode.</param>
    /// <param name="portB">Low byte of the B-bus register address.</param>
    /// <param name="table">24-bit bus address of the HDMA table.</param>
    /// <param name="indirectBank">Bank containing the transfer data when indirect addressing is enabled.</param>
    public static void ConfigureHdma(int channel,int mode,int portB,int table,int indirectBank)
    {
        // A free channel becomes the game's. A channel held by the SDK, the S-DD1 or an effect is left alone.
        if (channel<0 || channel>7) return;
        int bit=1<<channel;
        if ((others&bit)!=0) { Ownership.Report(HardwareResource.DmaChannel,channel,OwnerOf(channel)); return; }
        game|=bit;
        Configure(channel,mode,portB,table,0);
        Bus.Write8(0x4307+(channel<<4),indirectBank);
    }
    /// <summary>Enables the game's HDMA channels selected by the mask and disables its other ones. The channels of
    /// RasterEffect and of the S-DD1 keep their state: asking for one of them reports an overlap.</summary>
    /// <param name="mask">One bit per HDMA channel to enable. Use 0 to disable all the game's channels.</param>
    public static void EnableHdma(int mask)
    {
        int refused=mask&others&255;
        if (refused!=0)
        {
            int c=0;
            while ((refused&(1<<c))==0) c++;
            Ownership.Report(HardwareResource.DmaChannel,c,OwnerOf(c));
        }
        hdma=(hdma&others)|(mask&~others&255);
        Bus.Write8(Registers.HDMAEN,hdma);
    }

    // Channels of each holder, one bit per channel. Channels 0 and 1 always belong to the SDK.
    const int Sdk=3;
    static int game, effects, sdd1;
    // Channels the game may not use.
    static int others => Sdk|effects|sdd1;
    // HDMAEN is write-only: the SDK keeps its value for every holder.
    static int hdma;

    /// <summary>Returns the holder of channel 0 to 7, a HardwareOwner constant. Channels 0 and 1 belong to the SDK.</summary>
    /// <param name="channel">DMA channel, from 0 to 7.</param>
    public static int OwnerOf(int channel)
    {
        if (channel<0 || channel>7) return HardwareOwner.None;
        int bit=1<<channel;
        if ((Sdk&bit)!=0) return HardwareOwner.Sdk;
        if ((effects&bit)!=0) return HardwareOwner.RasterEffect;
        if ((sdd1&bit)!=0) return HardwareOwner.Sdd1;
        if ((game&bit)!=0) return HardwareOwner.Game;
        return HardwareOwner.None;
    }
    /// <summary>Reserves a channel for the game's own DMA or HDMA. Returns the channel, or -1 when it is taken or when no channel is free.</summary>
    /// <param name="channel">Channel 2 to 7, or -1 for the first free one from 7 down to 2.</param>
    public static int Reserve(int channel=-1) => Claim(channel,HardwareOwner.Game);
    /// <summary>Stops a channel of the game and makes it free again. Channels held by the SDK, the S-DD1 or an effect are left alone.</summary>
    /// <param name="channel">Channel 2 to 7.</param>
    public static void Release(int channel)
    {
        if (channel>=2 && channel<=7 && (game&(1<<channel))!=0) Free(channel);
    }

    internal static int Claim(int channel,int owner)
    {
        int taken=others|game;
        if (channel==-1)
        {
            // From 7 down, so that channel 3, used by S-DD1 cartridges, comes last.
            for (int c=7; c>=2; c--)
                if ((taken&(1<<c))==0) { SetOwner(c,owner); return c; }
            return -1;
        }
        if (channel<0 || channel>7) return -1;
        if ((taken&(1<<channel))!=0)
        {
            Ownership.Report(HardwareResource.DmaChannel,channel,OwnerOf(channel));
            return -1;
        }
        SetOwner(channel,owner);
        return channel;
    }
    internal static void Free(int channel)
    {
        int keep=~(1<<channel);
        game&=keep; effects&=keep; sdd1&=keep;
        hdma&=keep;
        Bus.Write8(Registers.HDMAEN,hdma);
    }
    internal static void SetHdma(int channel,bool on)
    {
        if (on) hdma|=1<<channel; else hdma&=~(1<<channel);
        Bus.Write8(Registers.HDMAEN,hdma);
    }
    static void SetOwner(int channel,int owner)
    {
        int bit=1<<channel;
        if (owner==HardwareOwner.Game) game|=bit;
        else if (owner==HardwareOwner.RasterEffect) effects|=bit;
        else sdd1|=bit;
    }
}
