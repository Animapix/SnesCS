// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// Three PNG sheets that share one sprite palette, built by the ROM compiler from their exact colors.
// - slime.png and bat.png are ordinary RGBA PNGs: their colors take the free indexes of the palette.
// - spark.png is an indexed PNG that keeps its indexes: red at 1, white at 15, and yellow at 14, an index reserved
//   for a color the game changes itself. Here, the center of the spark pulses.
// The three sheets take a single sprite palette. A second slime is drawn with another palette, all white, as for a hit.
static class Game
{
    [PoseSheet("Resources/slime.png", 16, 16, SharedPalette = "creatures")]
    static int SlimePoses() => 0;

    [PoseSheet("Resources/bat.png", 16, 16, SharedPalette = "creatures")]
    static int BatPoses() => 0;

    [PoseSheet("Resources/spark.png", 16, 16, SharedPalette = "creatures", KeepColorIndexes = true, ReservedColorIndexes = "14")]
    static int SparkPoses() => 0;

    const int FlashPalette = 7;
    static readonly SpriteBatch sprites = new SpriteBatch(0, 7);

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
        PoseSheet slime = PoseSheet.Load(SlimePoses());
        PoseSheet bat = PoseSheet.Load(BatPoses());
        PoseSheet spark = PoseSheet.Load(SparkPoses());
        if (slime == null || bat == null || spark == null) return;
        int shared = slime.Palette;
        // The hit palette: every opaque index white. Index 0 stays transparent.
        for (int i = 1; i < 16; i++) Palette.SetColor(128 + FlashPalette * 16 + i, 31, 31, 31);
        Palette.SetColor(0, 4, 6, 12);
        Video.SetBrightness(15);

        int frame = 0;
        while (true)
        {
            SnesConsole.WaitForFrame();
            // Reserved index 14: the game writes its color, a yellow that pulses.
            int pulse = 16 + (frame >> 2) % 16;
            Palette.SetColor(128 + shared * 16 + 14, pulse, pulse, 0);
            for (int pose = 0; pose < 2; pose++)
            {
                slime.Write(sprites, pose, pose, 32 + pose * 32, 40);
                bat.Write(sprites, 2 + pose, pose, 96 + pose * 32, 40);
                spark.Write(sprites, 4 + pose, pose, 160 + pose * 32, 40);
            }
            // The same sheet, drawn with the hit palette.
            slime.Palette = FlashPalette;
            slime.Write(sprites, 6, 0, 32, 80);
            slime.Palette = shared;
            sprites.Apply();
            // For verify.lua: the palettes of the sheets, the frame and the pulse color.
            Bus.Write8(0x7f2000, slime.Palette);
            Bus.Write8(0x7f2001, bat.Palette);
            Bus.Write8(0x7f2002, spark.Palette);
            Bus.Write8(0x7f2003, frame);
            Bus.Write8(0x7f2004, pulse);
            frame++;
        }
    }
}
