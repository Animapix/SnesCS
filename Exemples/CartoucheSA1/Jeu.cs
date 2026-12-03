// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Jeu
{
    [Routine65816("demarrer_puce")]
    static void DemarrerPuce() => throw new System.PlatformNotSupportedException();

    static void Main()
    {
        ConsoleSnes.Demarrer();
        DemarrerPuce();
        while (true)
        {
            ConsoleSnes.AttendreImage();
            int resultat = Bus.Lire8(0x2300) & 15;
            if (resultat == 7) Palette.Couleur(0, 0, 22, 8);
            else Palette.Couleur(0, 24, 0, 0);
            ConsoleSnes.PlacerSprite(0, resultat + 64, 96);
        }
    }
}
