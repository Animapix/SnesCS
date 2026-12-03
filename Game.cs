// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Game
{
    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!Graphics.LoadSprite("champignon.png")) return;
        Video.SetBrightness(15);
        var first = new Player(0, 64, 96);
        var second = new Player(1, 160, 96);

        while (true)
        {
            SnesConsole.WaitForFrame();
            int pad1 = SnesConsole.ReadController(0);
            int pad2 = SnesConsole.ReadController(1);
            if ((pad1 & Button.B) != 0)
            {
                pad2 |= pad1;
                pad1 = 0;
            }
            first.Update(pad1);
            second.Update(pad2);
        }
    }
}
