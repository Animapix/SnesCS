// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// Two actors animated from one PNG of eight 32 x 32 poses: 0 and 1 idle, 2 to 5 walk, 6 jump, 7 landing.
// Graphics.LoadPoseBlock keeps one pose of each actor in OBJ memory, and Draw sends the tiles of a new pose through
// the transfer queue. The enemy flashes white when it is hit: the same tiles, drawn with an all-white palette.
static class Game
{
    const int FlashPalette = 7;

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
        var hero = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors");
        var enemy = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors");
        if (hero == null || enemy == null) return;
        Palette.FillSpritePalette(FlashPalette, 31, 31, 31);
        Palette.SetColor(0, 4, 6, 12);
        Video.SetBrightness(15);

        for (int frame = 0; ; frame++)
        {
            SnesConsole.WaitForFrame();
            hero.Draw(0, HeroX(frame), HeroY(frame), HeroPose(frame), flipX: HeroFacesLeft(frame));
            // Hit from frame 80 to 139: 4 frames white, 4 frames normal.
            bool white = frame >= 80 && frame < 140 && (frame & 4) == 0;
            enemy.Draw(1, 180, 120, 2 + (frame >> 3) % 4, palette: white ? FlashPalette : enemy.Palette);
            // For verify.lua: the number of the frame just drawn.
            Bus.Write8(0x7f2000, frame);
            Bus.Write8(0x7f2001, frame >> 8);
        }
    }

    // The hero idles, walks right, walks back left, jumps, lands, then idles facing right again.
    static int HeroPose(int frame)
    {
        if (frame < 40) return (frame >> 4) & 1;
        if (frame < 160) return 2 + (frame / 6) % 4;
        if (frame < 190) return 6;
        if (frame < 200) return 7;
        return (frame >> 4) & 1;
    }

    static int HeroX(int frame)
    {
        if (frame < 40) return 40;
        if (frame < 100) return frame;
        if (frame < 160) return 200 - frame;
        return 40;
    }

    static int HeroY(int frame)
    {
        if (frame < 160 || frame >= 190) return 120;
        int t = frame - 160;
        return 120 - t * (30 - t) / 6;
    }

    static bool HeroFacesLeft(int frame) => frame >= 100 && frame < 230;
}
