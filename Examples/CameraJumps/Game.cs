// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// A level of 128 x 64 cells of 8 pixels, larger than the 64 x 32 cells of BG1 in VRAM. LdtkBackground.SetCamera
// streams the cells that enter the screen when the camera scrolls, and reloads the whole window when it jumps:
// the game only gives the new position. The third jump happens while the screen is dimmed by a fade.
static class Game
{
    static readonly LdtkBackground world = new LdtkBackground("Resources/world.ldtk#World/BG1:Ground");
    static readonly ScreenFade fade = new ScreenFade();
    static int frame;

    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!world.Draw()) return;
        Ppu.SetMainScreenLayers(Layer.BG1);
        Palette.SetColor(0, 6, 8, 14);
        Video.SetBrightness(15);

        // Scroll right, 2 pixels per frame.
        for (int x = 2; x <= 120; x += 2) Show(x, 0);
        // Jump to a window that shares nothing with the previous one, then scroll down.
        for (int y = 33; y <= 72; y++) Show(700, y);
        for (int y = 41; y <= 80; y++) Show(300, y);
        // Fade to brightness 6, jump down the level, fade back to 15 while scrolling.
        fade.Start(15, 6);
        for (int i = 0; i < 10; i++) { Next(); fade.Advance(); world.SetCamera(300, 80); }
        Show(300, 248);
        fade.Start(6, 15);
        for (int y = 249; y <= 287; y++) { Next(); fade.Advance(); world.SetCamera(300, y); }
        // Back to the start of the level.
        for (int x = 0; x <= 29; x++) Show(x, 0);
        while (true) SnesConsole.WaitForFrame();
    }

    static void Show(int x, int y)
    {
        Next();
        world.SetCamera(x, y);
    }

    // For verify.lua: the number of the frame being drawn.
    static void Next()
    {
        SnesConsole.WaitForFrame();
        frame++;
        Bus.Write8(0x7f2000, frame);
    }
}
