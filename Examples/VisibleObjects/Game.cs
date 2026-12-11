// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// 192 coins of 16 × 16 pixels in a world of about 1000 × 1000 pixels. A UniformActiveArea tracks which ones
// the camera sees: each frame, the game moves the camera window, then draws only the visible coins.
// The camera scrolls diagonally, jumps, scrolls horizontally and vertically, then jumps every 10 frames.
// Eight coins slide to the right and back; coin 40 is removed for a while.
static class Game
{
    [PoseSheet("Resources/coin.png", 16, 16)]
    static int CoinPoses() => 0;

    const int CoinCount = 192, Size = 16;
    const int ScreenWidth = 256, ScreenHeight = 224;
    const int MaxSprites = 64;

    static readonly int[] coinX = new int[CoinCount];
    static readonly int[] coinY = new int[CoinCount];
    static readonly UniformActiveArea area = new UniformActiveArea(CoinCount, Size, Size);
    static readonly SpriteBatch sprites = new SpriteBatch(0, MaxSprites);

    static int CameraX(int frame)
    {
        if (frame < 120) return frame * 3;
        if (frame < 200) return 600 - (frame - 120) * 4;
        if (frame < 280) return 100;
        return frame / 10 * 137 % 800;
    }

    static int CameraY(int frame)
    {
        if (frame < 120) return frame * 2;
        if (frame < 200) return 500;
        if (frame < 280) return 500 - (frame - 200) * 3;
        return frame / 10 * 91 % 700;
    }

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
        PoseSheet coin = PoseSheet.Load(CoinPoses());
        if (coin == null) return;
        // Rows of 16 coins, a little irregular.
        for (int i = 0; i < CoinCount; i++)
        {
            coinX[i] = i % 16 * 61 + i * 7 % 23;
            coinY[i] = i / 16 * 83 + i * 13 % 29;
            area.Set(i, coinX[i], coinY[i]);
        }
        Palette.SetColor(0, 2, 4, 8);
        Video.SetBrightness(15);

        int frame = 0;
        while (true)
        {
            // Moving coins call Set again; the others stay where they are.
            for (int i = 0; i < 8; i++) area.Set(i, coinX[i] + frame % 64, coinY[i]);
            if (frame == 150) area.Remove(40);
            if (frame == 250) area.Set(40, coinX[40], coinY[40]);
            int cameraX = CameraX(frame), cameraY = CameraY(frame);
            area.SetActiveArea(cameraX, cameraY, ScreenWidth, ScreenHeight);

            // Only the visible coins become sprites. A game would also start or stop their logic here,
            // with GetExitedId for the coins that just left the window.
            int shown = area.ActiveCount < MaxSprites ? area.ActiveCount : MaxSprites;
            for (int k = 0; k < shown; k++)
            {
                int id = area.GetActiveId(k);
                int x = id < 8 ? coinX[id] + frame % 64 : coinX[id];
                coin.Write(sprites, k, 0, x - cameraX, coinY[id] - cameraY);
            }
            sprites.Hide(shown, MaxSprites - shown);

            // For verify.lua: the visible and exited coins, between two copies of the frame number,
            // so that a list read while the game writes it is skipped.
            Bus.Write16(0x7f2000, frame);
            Bus.Write8(0x7f2002, area.ActiveCount);
            Bus.Write8(0x7f2003, area.ExitedCount);
            for (int k = 0; k < area.ActiveCount && k < 64; k++) Bus.Write8(0x7f2010 + k, area.GetActiveId(k));
            for (int k = 0; k < area.ExitedCount && k < 64; k++) Bus.Write8(0x7f2050 + k, area.GetExitedId(k));
            Bus.Write16(0x7f2006, frame);
            Bus.Write8(0x7f2004, 0x5a);
            SnesConsole.WaitForFrame();
            sprites.Apply();
            frame++;
        }
    }
}
