// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Jeu
{
    static void Main()
    {
        ConsoleSnes.Demarrer();
        Video.Eteindre();
        if (!Graphismes.ChargerSprite("champignon.png")) return;
        Video.Luminosite(15);
        var premier = new Joueur(0, 64, 96);
        var second = new Joueur(1, 160, 96);

        while (true)
        {
            ConsoleSnes.AttendreImage();
            int pad1 = ConsoleSnes.LireManette(0);
            int pad2 = ConsoleSnes.LireManette(1);
            if ((pad1 & Bouton.B) != 0)
            {
                pad2 |= pad1;
                pad1 = 0;
            }
            premier.Actualiser(pad1);
            second.Actualiser(pad2);
        }
    }
}


