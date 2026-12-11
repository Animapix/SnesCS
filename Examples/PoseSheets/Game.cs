// SPDX-License-Identifier: MPL-2.0
using SuperNes;

// Two PNG sheets of poses, converted by the ROM compiler: no .bin file, no script.
// - The portal keeps one pose in VRAM. Its six 64 × 64 poses are cut into four 32 × 32 sprites
//   and numbered down each column of the PNG. When the pose changes, only the tiles that
//   differ from the previous pose are sent, as listed by Transitions.
// - The sparkle keeps its eight 16 × 16 poses in VRAM; each star picks its own.
static class Game
{
    [PoseSheet("Resources/portal.png", 64, 64, SpriteSize = 32, Columns = true, Transitions = "0-5, 0")]
    static int PortalPoses() => 0;

    [PoseSheet("Resources/sparkle.png", 16, 16)]
    static int SparklePoses() => 0;

    const int StarCount = 12;
    const int PortalX = 96, PortalY = 80;
    // Star positions on a circle around the portal, every 30 degrees.
    static readonly int[] starX = { 56, 48, 28, 0, -28, -48, -56, -48, -28, 0, 28, 48 };
    static readonly int[] starY = { 0, 28, 48, 56, 48, 28, 0, -28, -48, -56, -48, -28 };

    // Commands 0 to 3: the portal. Commands 4 to 15: the stars.
    static readonly SpriteBatch sprites = new SpriteBatch(0, 4 + StarCount);

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Ppu.SetSpriteSizes(SpriteSizePair.Size16x16And32x32);
        PoseSheet portal = PoseSheet.LoadBlock(PortalPoses());
        PoseSheet sparkle = PoseSheet.Load(SparklePoses());
        if (portal == null || sparkle == null) return;
        Palette.SetColor(0, 2, 2, 6);
        Video.SetBrightness(15);

        int frame = 0;
        while (true)
        {
            SnesConsole.WaitForFrame();
            // The portal turns every 5 frames. Write sends the changed tiles, then places the four sprites.
            if (frame % 5 == 0)
                portal.Write(sprites, 0, frame / 5 % portal.PoseCount, PortalX, PortalY);
            // Each star twinkles with its own delay.
            if (frame % 4 == 0)
                for (int i = 0; i < StarCount; i++)
                    sparkle.Write(sprites, 4 + i, (frame / 4 + i) % sparkle.PoseCount,
                        PortalX + 24 + starX[i], PortalY + 24 + starY[i]);
            sprites.Apply();
            // Pose shown and frame count, for verify.lua.
            Bus.Write8(0x7f2000, portal.Pose);
            Bus.Write8(0x7f2001, frame);
            frame++;
        }
    }
}
