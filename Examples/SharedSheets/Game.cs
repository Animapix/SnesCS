// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// Two PNG sheets of different sizes that share one sprite palette, with no [PoseSheet]: hero.png has two 32 x 32
// frames, spark.png two 16 x 16 frames. The ROM compiler builds the palette "actors" from the exact colors of both
// PNGs and rewrites their tiles for it. At run time, the second sheet reuses the sprite palette of the first one.
static class Game
{
    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
        var hero = Graphics.LoadSheet("Resources/hero.png", 32, sharedPalette: "actors");
        var spark = Graphics.LoadSheet("Resources/spark.png", 16, sharedPalette: "actors");
        if (hero == null || spark == null) return;
        Palette.SetColor(0, 4, 6, 12);
        Video.SetBrightness(15);

        while (true)
        {
            SnesConsole.WaitForFrame();
            hero.Draw(0, 32, 40, 0);
            hero.Draw(1, 80, 40, 1);
            spark.Draw(2, 136, 48, 0);
            spark.Draw(3, 168, 48, 1);
        }
    }
}
