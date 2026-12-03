// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Game
{
    [Routine65816("demarrer_puce")]
    static void StartChip() => throw new System.PlatformNotSupportedException();

    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!Graphics.LoadSprite("champignon.png")) return;
        Video.SetBrightness(15);
        StartChip();
        while (true)
        {
            SnesConsole.WaitForFrame();
            int resultat = Bus.Read8(0x2300) & 15;
            if (resultat == 7) Palette.SetColor(0, 0, 22, 8);
            else Palette.SetColor(0, 24, 0, 0);
            Graphics.DrawSprite(0, resultat + 64, 96);
        }
    }
}
