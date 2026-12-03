// SPDX-License-Identifier: MPL-2.0
using SuperNes;

sealed class Obstacle
{
    readonly int x, origineY;
    int y;
    public Obstacle(int colonne, int ligne) { x = colonne; origineY = ligne; }
    public void Dessiner(int numero, int temps)
    {
        int phase = temps & 31;
        if (phase > 15) phase = 31 - phase;
        y = origineY + phase;
        Ppu.Sprite(numero, x, y, 4, 1, 3, phase > 7, false, false);
    }
    public bool Touche(int px, int py) =>
        Collision.Rectangles(px, py, 23, 23, x, y, 23, 23);
}

static class Jeu
{
    const int Vitesse = 2;
    [RessourceRom("obstacles.bin")] static int PaletteObstacles() => 0;
    [RessourceRom("titre.map")] static int Titre() => 0;
    [RessourceRom("niveau.map")] static int Niveau() => 0;
    [RessourceRom("perdu.map")] static int Perdu() => 0;
    [RessourceRom("gagne.map")] static int Gagne() => 0;

    static void Ecran(int carte)
    {
        Video.Eteindre();
        Video.ChargerVRAM(carte, 0x4000, 2048);
        for (int i = 0; i < 4; i++) ConsoleSnes.PlacerSprite(i, 0, 224);
        if (carte == Titre()) Texte.Ecrire(0x4000, 7, 23, "GAMECODEUR - SNESCS");
        Video.Luminosite(15);
    }
    static void Main()
    {
        ConsoleSnes.Demarrer();
        Audio.Initialiser();
        Video.Eteindre();
        Graphismes.ChargerFond("lettres.png", 0x2000, 0);
        Bus.Ecrire8(0x2107, 0x40); // Carte BG1 en VRAM au mot $4000.
        Bus.Ecrire8(0x210b, 2);    // Tuiles BG1 au mot $2000.
        Bus.Ecrire8(0x212c, 0x11); // BG1 et sprites.
        Video.DefilementBG1(0, 0);
        Video.ChargerPalette(PaletteObstacles(), 144, 32);
        Palette.Couleur(0, 3, 5, 11);
        Ecran(Titre());

        var obstacles = new Obstacle[3];
        obstacles[0] = new Obstacle(72, 96);
        obstacles[1] = new Obstacle(134, 128);
        obstacles[2] = new Obstacle(196, 160);
        int x = 8, y = 96, temps = 0, ancienPad = 0;
        bool enJeu = false;
        while (true)
        {
            ConsoleSnes.AttendreImage();
            int pad = ConsoleSnes.LireManette(0);
            if (!enJeu)
            {
                if ((pad & Bouton.Start) != 0 && (ancienPad & Bouton.Start) == 0)
                {
                    x = 8; y = 96; temps = 0; enJeu = true;
                    Ecran(Niveau());
                    Musique.Lancer("theme.mid", true);
                }
            }
            else
            {
                if ((pad & Bouton.Gauche) != 0 && x > 0) x -= Vitesse;
                if ((pad & Bouton.Droite) != 0 && x < 224) x += Vitesse;
                if ((pad & Bouton.Haut) != 0 && y > 32) y -= Vitesse;
                if ((pad & Bouton.Bas) != 0 && y < 192) y += Vitesse;
                ConsoleSnes.PlacerSprite(0, x, y);
                bool touche = false;
                for (int i = 0; i < obstacles.Length; i++)
                {
                    obstacles[i].Dessiner(i + 1, temps);
                    if (obstacles[i].Touche(x, y)) touche = true;
                }
                Musique.Avancer();
                temps++;
                if (touche || x >= 224)
                {
                    enJeu = false;
                    Musique.Arreter();
                    Audio.Jouer(7, 1, touche ? 4096 : 6144, 80);
                    Ecran(touche ? Perdu() : Gagne());
                }
            }
            ancienPad = pad;
        }
    }
}
