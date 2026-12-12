// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// Two UniformActiveArea in grid mode. 60 coins sit on a grid of 16 pixels. 8 walkers pace and bob: their area
// works by cells of 32 x 16 pixels, so each one is registered by the cell it stands in, with an envelope that covers
// it anywhere in that cell, and their window is the screen widened by 16 pixels on each side. While the edges of a
// window stay in the same cells and no walker changes cell, SetActiveArea returns at once.
// The camera scrolls, then scrolls diagonally, then jumps every 10 frames.
static class Game
{
    [PoseSheet("Resources/coin.png", 16, 16)]
    static int CoinPoses() => 0;

    const int CoinCount = 60, WalkerCount = 8, Size = 16;
    const int ScreenWidth = 256, ScreenHeight = 224, Margin = 16;
    const int Column = 32, Row = 16;
    const int MaxSprites = 64;

    static readonly int[] coinX = new int[CoinCount];
    static readonly int[] coinY = new int[CoinCount];
    static readonly int[] walkerX = new int[WalkerCount];
    static readonly int[] walkerY = new int[WalkerCount];
    // Coins: 16 x 16 pixels on a grid of 16. Walkers: an envelope of 32 + 16 - 1 by 16 + 16 - 1 pixels from the
    // corner of their cell of 32 x 16.
    static readonly UniformActiveArea coins = new UniformActiveArea(CoinCount, Size, Size, Size, Size);
    static readonly UniformActiveArea walkers = new UniformActiveArea(WalkerCount, Column + Size - 1, Row + Size - 1, Column, Row);
    static readonly SpriteBatch sprites = new SpriteBatch(0, MaxSprites);

    static int CameraX(int frame)
    {
        if (frame < 150) return frame * 2;
        if (frame < 250) return 300 + (frame - 150) * 2;
        return frame / 10 * 173 % 700;
    }

    static int CameraY(int frame)
    {
        if (frame < 150) return 40;
        if (frame < 250) return 40 + frame - 150;
        return frame / 10 * 67 % 280;
    }

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
        PoseSheet coin = PoseSheet.Load(CoinPoses());
        if (coin == null) return;
        for (int i = 0; i < CoinCount; i++)
        {
            coinX[i] = 16 * (i * 7 % 64);
            coinY[i] = 16 * (i * 5 % 32);
            coins.Set(i, coinX[i], coinY[i]);
        }
        Palette.SetColor(0, 2, 4, 8);
        Video.SetBrightness(15);

        int frame = 0;
        while (true)
        {
            // Each walker paces 96 pixels and bobs inside its row. Set takes its real position: the area only
            // sees a change when the walker enters another cell.
            for (int i = 0; i < WalkerCount; i++)
            {
                int t = (frame + 13 * i) % 192;
                walkerX[i] = 100 + 120 * i + (t < 96 ? t : 191 - t);
                walkerY[i] = 48 + 64 * (i % 4) + ((frame + i) >> 2 & 7);
                walkers.Set(i, walkerX[i], walkerY[i]);
            }
            int cameraX = CameraX(frame), cameraY = CameraY(frame);
            coins.SetActiveArea(cameraX, cameraY, ScreenWidth, ScreenHeight);
            walkers.SetActiveArea(cameraX - Margin, cameraY - Margin, ScreenWidth + 2 * Margin, ScreenHeight + 2 * Margin);

            // The visible coins and the active walkers that are on screen become sprites.
            int shown = 0;
            for (int k = 0; k < coins.ActiveCount && shown < MaxSprites; k++)
            {
                int id = coins.GetActiveId(k);
                coin.Write(sprites, shown++, 0, coinX[id] - cameraX, coinY[id] - cameraY);
            }
            for (int k = 0; k < walkers.ActiveCount && shown < MaxSprites; k++)
            {
                int id = walkers.GetActiveId(k);
                int x = walkerX[id] - cameraX, y = walkerY[id] - cameraY;
                if (x > -Size && x < ScreenWidth && y > -Size && y < ScreenHeight) coin.Write(sprites, shown++, 0, x, y);
            }
            sprites.Hide(shown, MaxSprites - shown);

            // For verify.lua: the active and exited IDs of both areas, between two copies of the frame number.
            Bus.Write16(0x7f2000, frame);
            Bus.Write8(0x7f2002, coins.ActiveCount);
            Bus.Write8(0x7f2003, coins.ExitedCount);
            Bus.Write8(0x7f2008, walkers.ActiveCount);
            Bus.Write8(0x7f2009, walkers.ExitedCount);
            for (int k = 0; k < coins.ActiveCount && k < 64; k++) Bus.Write8(0x7f2010 + k, coins.GetActiveId(k));
            for (int k = 0; k < coins.ExitedCount && k < 64; k++) Bus.Write8(0x7f2050 + k, coins.GetExitedId(k));
            for (int k = 0; k < walkers.ActiveCount; k++) Bus.Write8(0x7f2090 + k, walkers.GetActiveId(k));
            for (int k = 0; k < walkers.ExitedCount; k++) Bus.Write8(0x7f20a0 + k, walkers.GetExitedId(k));
            Bus.Write16(0x7f2006, frame);
            Bus.Write8(0x7f2004, 0x5a);
            SnesConsole.WaitForFrame();
            sprites.Apply();
            frame++;
        }
    }
}
