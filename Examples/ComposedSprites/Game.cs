// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// A robot of 48 x 32 pixels in three poses, each made of six sprites of 16 x 16, and 40 coins.
// Graphics.LoadPoses keeps the three poses in OBJ memory, so changing pose sends nothing to VRAM. SpriteRange.TryDraw
// gives each robot and each coin the next free sprite slots, and EndFrame hides the slots left over from the last frame.
// The second robot flashes white when it is hit: the same tiles, drawn with an all-white palette.
static class Game
{
    const int FlashPalette = 7;

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size8x8And16x16);
        var robot = Graphics.LoadPoses("Resources/robot.png", 48, 32, 16);
        var coins = Graphics.LoadSheet("Resources/coin.png", 16);
        if (robot == null || coins == null) return;
        // The fourth pose of the coin, ready to draw many times.
        var coin = coins.Frame(3);
        Palette.FillSpritePalette(FlashPalette, 31, 31, 31);
        Palette.SetColor(0, 4, 6, 12);
        var sprites = new SpriteRange(0, 64);
        Video.SetBrightness(15);

        for (int frame = 0; ; frame++)
        {
            SnesConsole.WaitForFrame();
            Bus.Write8(0x7f2010, 1);   // For verify.lua: the robots start.
            sprites.BeginFrame();
            // The robot walks right then left, changing pose every 8 frames.
            bool facesLeft = frame / 80 % 2 == 1;
            int x = facesLeft ? 180 - frame % 80 * 2 : 20 + frame % 80 * 2;
            sprites.TryDraw(robot, x, 120, frame / 8 % 3, flipX: facesLeft);
            // Hit from frame 80 to 139: 4 frames white, 4 frames normal.
            bool white = frame >= 80 && frame < 140 && (frame & 4) == 0;
            sprites.TryDraw(robot, 150, 40, frame / 16 % 3, palette: white ? FlashPalette : robot.Palette);
            Bus.Write8(0x7f2010, 2);   // For verify.lua: the coins start.
            for (int coinY = 160; coinY < 208; coinY += 12)
                for (int coinX = 8; coinX < 248; coinX += 24)
                    sprites.TryDraw(coin, coinX, coinY);
            sprites.EndFrame();
            Bus.Write8(0x7f2010, 3);   // For verify.lua: the end of the drawing.
            // For verify.lua: the number of the frame just drawn.
            Bus.Write8(0x7f2000, frame);
            Bus.Write8(0x7f2001, frame >> 8);
        }
    }
}
