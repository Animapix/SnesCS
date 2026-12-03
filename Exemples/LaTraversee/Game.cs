// SPDX-License-Identifier: MPL-2.0
using SuperNes;

sealed class Obstacle
{
    readonly int x, originY;
    int y;
    public Obstacle(int column, int row) { x = column; originY = row; }
    public void Draw(int slot, int time)
    {
        int phase = time & 31;
        if (phase > 15) phase = 31 - phase;
        y = originY + phase;
        Ppu.SetSprite(slot, x, y, 0, 1, 3, phase > 7, false, false);
    }
    public bool Hits(int px, int py) =>
        Collision.RectanglesOverlap(px, py, 23, 23, x, y, 23, 23);
}

static class Game
{
    const int Speed = 2;
    [RomResource("obstacles.bin")] static int ObstaclePalette() => 0;
    [RomResource("titre.map")] static int Title() => 0;
    [RomResource("niveau.map")] static int Level() => 0;
    [RomResource("perdu.map")] static int Defeat() => 0;
    [RomResource("gagne.map")] static int Victory() => 0;

    static void ShowScreen(int tilemap)
    {
        Video.ForceBlank();
        Video.LoadVram(tilemap, 0x4000, 2048);
        for (int i = 0; i < 4; i++) Graphics.DrawSprite(i, 0, 224);
        if (tilemap == Title()) Text.Write(0x4000, 7, 23, "GAMECODEUR - SNESCS");
        Video.SetBrightness(15);
    }
    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!Graphics.LoadSprite("champignon.png")) return;
        Audio.Initialize();
        Graphics.LoadBackground("lettres.png", 0x2000, 0);
        Bus.Write8(0x2107, 0x40); // Carte BG1 en VRAM au mot $4000.
        Bus.Write8(0x210b, 2);    // Tuiles BG1 au mot $2000.
        Ppu.SetMainScreenLayers(Layer.BG1 | Layer.Sprites);
        Video.SetBg1Scroll(0, 0);
        Video.LoadPalette(ObstaclePalette(), 144, 32);
        Palette.SetColor(0, 3, 5, 11);
        ShowScreen(Title());

        var obstacles = new Obstacle[3];
        obstacles[0] = new Obstacle(72, 96);
        obstacles[1] = new Obstacle(134, 128);
        obstacles[2] = new Obstacle(196, 160);
        int x = 8, y = 96, time = 0, previousPad = 0;
        bool playing = false;
        while (true)
        {
            SnesConsole.WaitForFrame();
            int pad = SnesConsole.ReadController(0);
            if (!playing)
            {
                if ((pad & Button.Start) != 0 && (previousPad & Button.Start) == 0)
                {
                    x = 8; y = 96; time = 0; playing = true;
                    ShowScreen(Level());
                    Music.Play("theme.mid", true);
                }
            }
            else
            {
                if ((pad & Button.Left) != 0 && x > 0) x -= Speed;
                if ((pad & Button.Right) != 0 && x < 224) x += Speed;
                if ((pad & Button.Up) != 0 && y > 32) y -= Speed;
                if ((pad & Button.Down) != 0 && y < 192) y += Speed;
                Graphics.DrawSprite(0, x, y);
                bool hit = false;
                for (int i = 0; i < obstacles.Length; i++)
                {
                    obstacles[i].Draw(i + 1, time);
                    if (obstacles[i].Hits(x, y)) hit = true;
                }
                Music.Update();
                time++;
                if (hit || x >= 224)
                {
                    playing = false;
                    Music.Stop();
                    Audio.Play(7, 1, hit ? 4096 : 6144, 80);
                    ShowScreen(hit ? Defeat() : Victory());
                }
            }
            previousPad = pad;
        }
    }
}
