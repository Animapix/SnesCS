// SPDX-License-Identifier: MPL-2.0
using SuperNes;

sealed class Joueur
{
    private readonly int numero;
    private int x;
    private int y;
    private const int Vitesse = 2;

    public Joueur(int numero, int x, int y)
    {
        this.numero = numero;
        this.x = x;
        this.y = y;
    }

    public void Actualiser(int pad)
    {
        if ((pad & Bouton.Gauche) != 0) x -= Vitesse;
        if ((pad & Bouton.Droite) != 0) x += Vitesse;
        if ((pad & Bouton.Haut) != 0) y -= Vitesse;
        if ((pad & Bouton.Bas) != 0) y += Vitesse;
        if (x < 0) x = 0;
        if (x > 224) x = 224;
        if (y < 0) y = 0;
        if (y > 192) y = 192;
        Graphismes.AfficherSprite(numero, x, y);
    }
}

