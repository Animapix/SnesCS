// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>An effect that changes a video setting line by line while the picture is drawn: sky gradient,
/// parallax bands, waves, round or banded windows. Each effect uses one HDMA channel, from 2 to 7, and a
/// table on the WRAM heap that the console rereads every frame. Create effects at load time, then call
/// their methods right after SnesConsole.WaitForFrame.</summary>
public sealed class RasterEffect
{
    // DMA channels 0 and 1 serve the sprite table and the video loads; effects take 7 down to 2,
    // so that channel 3, used by S-DD1 cartridges, comes last.
    static int used;
    // HDMAEN is write-only: the SDK keeps its value.
    static int enabled;

    // Largest wave table: two entries above the wave, 224 lines of 4 bytes after two headers,
    // one entry below and the final 0.
    const int WaveBytes = 10 + 2 + 224 * 4 + 5 + 1;
    // Largest window table: two entries above the shape, 224 lines of 2 bytes after two headers,
    // one entry below and the final 0.
    const int WindowBytes = 6 + 2 + 224 * 2 + 3 + 1;

    readonly byte[] table;
    readonly int mode;
    readonly int port;
    // Waves and windows hold two copies: the console reads one while the game writes the other.
    readonly int copyBytes;
    int shown;
    // Scroll bands: offset of the first entry of each band and its number of entries.
    readonly int[]? bandEntries;
    // Half width of a disc at each distance from its center, for the radius kept below.
    readonly byte[]? widths;
    int widthsRadius = -1;
    // Wave shift for each of the 256 angles, as 16-bit words, for the amplitude kept below.
    byte[]? shifts;
    int shiftsAmplitude = -1;
    int wavePeriod, waveStep;
    int channel;
    int position;

    RasterEffect(int mode, int port, byte[] table, int copyBytes, int[]? bandEntries, byte[]? widths)
    {
        this.mode = mode;
        this.port = port;
        this.table = table;
        this.copyBytes = copyBytes;
        this.bandEntries = bandEntries;
        this.widths = widths;
        channel = -1;
        for (int c = 7; c >= 2; c--)
        {
            if ((used & (1 << c)) == 0)
            {
                channel = c;
                used |= 1 << c;
                break;
            }
        }
    }

    /// <summary>HDMA channel of the effect, from 7 down to 2 in the order of creation, or -1 when the six channels were already taken.</summary>
    public int Channel => channel;

    /// <summary>Plays your own HDMA table on a channel reserved by the SDK.</summary>
    /// <param name="mode">DMAP control byte: transfer pattern 0 to 4, plus 0x40 for an indirect table in bank $7E.</param>
    /// <param name="port">Low byte of the PPU register, for example 0x0D for BG1HOFS.</param>
    /// <param name="table">The table, in the hardware format and ending with a 0 byte. Keep it unchanged, or change it right after WaitForFrame.</param>
    public static RasterEffect Custom(int mode, int port, byte[] table) => new RasterEffect(mode, port, table, 0, null, null);

    /// <summary>Changes one palette color from the top color to the bottom color down the screen: a sky, a sunset, the depths of the sea.
    /// Above the gradient the color is the top color, below it the bottom color. Components go from 0 to 31.</summary>
    /// <param name="colorIndex">Palette color, from 0 to 255. Color 0 is the backdrop, behind every layer.</param>
    /// <param name="firstLine">First line of the gradient, from 0 to 223.</param>
    /// <param name="height">Height of the gradient in lines, from 1 to 224.</param>
    public static RasterEffect Gradient(int colorIndex, int firstLine, int height,
        int topRed, int topGreen, int topBlue, int bottomRed, int bottomGreen, int bottomBlue)
    {
        int first = Clamp(firstLine, 0, 223);
        int lines = Clamp(height, 1, 224 - first);
        int top = Color(topRed, topGreen, topBlue);
        // First pass: count the runs of lines that share a color.
        int runs = 0, previous = -1;
        BeginBlend(topRed, topGreen, topBlue, bottomRed, bottomGreen, bottomBlue, lines);
        for (int i = 0; i < lines; i++)
        {
            int color = NextBlend();
            if (color != previous) { runs++; previous = color; }
        }
        // Each entry: line count, the color index twice, then the color. A run of more than 127 lines takes
        // two entries; at most one run can be that long, plus the lines above the gradient.
        var effect = new RasterEffect(3, 0x21, new byte[(runs + 3) * 5 + 1], 0, null, null);
        if (first > 0) effect.PutColor(first, colorIndex, top);
        int start = 0;
        BeginBlend(topRed, topGreen, topBlue, bottomRed, bottomGreen, bottomBlue, lines);
        previous = NextBlend();
        for (int i = 1; i <= lines; i++)
        {
            int color = i < lines ? NextBlend() : -1;
            if (color == previous) continue;
            effect.PutColor(i - start, colorIndex, previous);
            start = i;
            previous = color;
        }
        // The bottom color stays to the bottom of the screen.
        effect.table[effect.position] = 0;
        return effect;
    }

    /// <summary>Splits a layer into horizontal bands that scroll separately: the parallax of a sky, mountains and a forest on a single layer.
    /// The last band reaches the bottom of the screen. Set each band with SetScroll.</summary>
    /// <param name="layer">Layer 0 to 3 (BG1 to BG4).</param>
    /// <param name="heights">Height of each band in lines, from the top of the screen.</param>
    public static RasterEffect ScrollBands(int layer, int[] heights)
    {
        int entries = 0;
        for (int i = 0; i < heights.Length; i++) entries += (Clamp(heights[i], 1, 224) + 126) / 127;
        var bands = new int[heights.Length * 2];
        var effect = new RasterEffect(3, 0x0D + 2 * (layer & 3), new byte[entries * 5 + 1], 0, bands, null);
        for (int i = 0; i < heights.Length; i++)
        {
            bands[i * 2] = effect.position;
            int height = Clamp(heights[i], 1, 224);
            while (height > 0)
            {
                int count = height > 127 ? 127 : height;
                effect.table[effect.position] = (byte)count;
                effect.position += 5;
                bands[i * 2 + 1]++;
                height -= count;
            }
        }
        effect.table[effect.position] = 0;
        return effect;
    }

    /// <summary>Makes a band of a layer wave from side to side: water, heat haze, a dream. Set the wave with SetWave,
    /// every frame to make it move. Until then, the layer keeps the scroll 0, 0.</summary>
    /// <param name="layer">Layer 0 to 3 (BG1 to BG4).</param>
    public static RasterEffect Wave(int layer)
    {
        var effect = new RasterEffect(3, 0x0D + 2 * (layer & 3), new byte[WaveBytes * 2], WaveBytes, null, null);
        effect.shifts = new byte[512];
        effect.SetWave(0, 0, 0, 0, 0, 2, 0);
        return effect;
    }

    /// <summary>Gives window 1 or 2 its own edges on every line, for a round spotlight or bands at the top and bottom of the screen.
    /// Combine it with Windows.Mask, Windows.Darken or Windows.LimitColorMath. The window starts empty.</summary>
    /// <param name="window">1 or 2.</param>
    public static RasterEffect WindowShape(int window)
    {
        var effect = new RasterEffect(1, window == 2 ? 0x28 : 0x26, new byte[WindowBytes * 2], WindowBytes, null, new byte[256]);
        effect.SetRectangle(1, 0, 0, -1);
        return effect;
    }

    /// <summary>Sets the scroll of one band of a ScrollBands effect, in pixels.</summary>
    public void SetScroll(int band, int x, int y)
    {
        if (bandEntries == null || band < 0 || band * 2 >= bandEntries.Length) return;
        int offset = bandEntries[band * 2];
        for (int i = bandEntries[band * 2 + 1]; i > 0; i--)
        {
            WriteScroll(Address(table) + offset + 1, x, y);
            offset += 5;
        }
    }

    /// <summary>Sets the wave of a Wave effect: the layer scrolls by x, y, and the lines of the wave move from side to side
    /// around x. Change phase every frame to make the wave move. Takes effect at the next frame.</summary>
    /// <param name="firstLine">First line of the wave.</param>
    /// <param name="lines">Number of lines of the wave.</param>
    /// <param name="amplitude">Largest shift in pixels, from 0 to 127.</param>
    /// <param name="period">Lines for one whole wave, from 2 to 256.</param>
    /// <param name="phase">Position in the wave, 256 steps per wave.</param>
    public void SetWave(int x, int y, int firstLine, int lines, int amplitude, int period, int phase)
    {
        if (copyBytes == 0 || widths != null) return;
        int copy = shown == 0 ? copyBytes : 0;
        int first = Clamp(firstLine, 0, 224);
        int size = Clamp(amplitude, 0, 127);
        // The 256 shifts are computed again only when the amplitude changes.
        if (size != shiftsAmplitude)
        {
            WriteShifts(Address(shifts!), size);
            shiftsAmplitude = size;
        }
        if (period != wavePeriod)
        {
            // Angle steps per line in 1/256: 256 steps per period.
            waveStep = 65536 / Clamp(period, 2, 256);
            wavePeriod = period;
        }
        WriteWave(Address(table) + copy, x, y, first, Clamp(first + lines, first, 224), Address(shifts!), waveStep, phase);
        Show(copy);
    }

    /// <summary>Makes the window of a WindowShape effect a rectangle: full lines from top to bottom with left 0 and right 255
    /// give bands, an empty rectangle hides nothing. Takes effect at the next frame.</summary>
    /// <param name="left">Left edge in pixels, from 0 to 255.</param>
    /// <param name="top">First line inside the window.</param>
    /// <param name="right">Right edge in pixels, from 0 to 255, included.</param>
    /// <param name="bottom">Last line inside the window, included.</param>
    public void SetRectangle(int left, int top, int right, int bottom)
    {
        if (widths == null) return;
        int copy = shown == 0 ? copyBytes : 0;
        int from = Clamp(left, 0, 255), to = Clamp(right, 0, 255);
        int first = Clamp(top, 0, 224), last = Clamp(bottom, -1, 223);
        // An empty rectangle: no line.
        if (from > to || last < first) { first = 224; last = 223; }
        WriteWindow(Address(table) + copy, from, first, to, last);
        Show(copy);
    }

    /// <summary>Makes the window of a WindowShape effect a disc. Takes effect at the next frame.</summary>
    /// <param name="centerX">Horizontal center in pixels; it may be off screen.</param>
    /// <param name="centerY">Vertical center in lines; it may be off screen.</param>
    /// <param name="radius">Radius in pixels, from 0 to 255.</param>
    public void SetCircle(int centerX, int centerY, int radius)
    {
        if (widths == null) return;
        int copy = shown == 0 ? copyBytes : 0;
        int r = Clamp(radius, 0, 255);
        // Half width of the disc on each line by the midpoint method, computed again only when the radius changes.
        WriteCircle(Address(table) + copy, Clamp(centerX, -512, 767), Clamp(centerY, -512, 767), r, Address(widths), r == widthsRadius ? 1 : 0);
        widthsRadius = r;
        Show(copy);
    }

    /// <summary>Starts the effect from the next frame. Returns false when the effect has no channel. Called during the picture, it waits for the vertical blank.</summary>
    public bool Start()
    {
        if (channel < 0) return false;
        // A channel enabled during the picture would run this frame from an uninitialized state and write
        // garbage, so wait for the vertical blank: no wait right after WaitForFrame.
        while ((Bus.Read8(0x4212) & 0x80) == 0) { }
        Dma.ConfigureHdma(channel, mode, port, Address(table) + shown, 0x7e);
        enabled |= 1 << channel;
        Bus.Write8(Registers.HDMAEN, enabled);
        return true;
    }

    /// <summary>Stops the effect. The settings it last wrote stay until the game changes them.</summary>
    public void Stop()
    {
        if (channel < 0) return;
        enabled &= ~(1 << channel);
        Bus.Write8(Registers.HDMAEN, enabled);
    }

    /// <summary>Stops the effect and gives its channel back for another effect. The effect cannot start again.</summary>
    public void Release()
    {
        if (channel < 0) return;
        Stop();
        used &= ~(1 << channel);
        channel = -1;
    }

    void PutColor(int lines, int colorIndex, int color)
    {
        for (int count = lines; count > 0; )
        {
            int part = count > 127 ? 127 : count;
            table[position] = (byte)part;
            table[position + 1] = (byte)colorIndex;
            table[position + 2] = (byte)colorIndex;
            table[position + 3] = (byte)color;
            table[position + 4] = (byte)(color >> 8);
            position += 5;
            count -= part;
        }
    }

    // The console reads the table address at the top of each frame, so the new copy shows from the next frame, whole.
    void Show(int copy)
    {
        shown = copy;
        if (channel < 0) return;
        int address = Address(table) + copy;
        int register = 0x4302 + (channel << 4);
        Bus.Write8(register, address);
        Bus.Write8(register + 1, address >> 8);
    }

    // Gradient components in 1/256, rounded: three divisions for the whole gradient instead of three per line.
    static int stepRed, stepGreen, stepBlue, red, green, blue;

    static void BeginBlend(int r1, int g1, int b1, int r2, int g2, int b2, int lines)
    {
        int last = lines > 1 ? lines - 1 : 1;
        int top = Color(r1, g1, b1), bottom = Color(r2, g2, b2);
        stepRed = (((bottom & 31) - (top & 31)) << 8) / last;
        stepGreen = ((((bottom >> 5) & 31) - ((top >> 5) & 31)) << 8) / last;
        stepBlue = (((bottom >> 10) - (top >> 10)) << 8) / last;
        red = ((top & 31) << 8) + 128;
        green = (((top >> 5) & 31) << 8) + 128;
        blue = ((top >> 10) << 8) + 128;
    }

    static int NextBlend()
    {
        int color = (red >> 8) | ((green >> 8) << 5) | ((blue >> 8) << 10);
        red += stepRed;
        green += stepGreen;
        blue += stepBlue;
        return color;
    }

    static int Color(int red, int green, int blue) => Clamp(red, 0, 31) | (Clamp(green, 0, 31) << 5) | (Clamp(blue, 0, 31) << 10);

    static int Clamp(int value, int low, int high) => value < low ? low : value > high ? high : value;

    // Bus address of the first element: arrays live on the WRAM heap in bank $7E, after a 4-byte header.
    static int Address(byte[] data) => throw new System.PlatformNotSupportedException();

    // Native/raster-effect.asm: the loops that may run every frame.
    static void WriteScroll(int address, int x, int y) => throw new System.PlatformNotSupportedException();
    static void WriteShifts(int address, int amplitude) => throw new System.PlatformNotSupportedException();
    static void WriteWave(int address, int x, int y, int first, int last, int shifts, int step, int phase) => throw new System.PlatformNotSupportedException();
    static void WriteWindow(int address, int left, int top, int right, int bottom) => throw new System.PlatformNotSupportedException();
    static void WriteCircle(int address, int centerX, int centerY, int radius, int widths, int sameRadius) => throw new System.PlatformNotSupportedException();
}
