// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Texte
{
    static int Descripteur(string texte) => throw new System.PlatformNotSupportedException();
    // Police ASCII dont la tuile 0 est l'espace. Carte 32 × 32, adresse VRAM en mots.
    public static void Ecrire(int carte,int colonne,int ligne,string texte)
    {
        if(colonne<0 || colonne>=32 || ligne<0 || ligne>=32) return;
        int adresse=carte+(ligne<<5)+colonne;
        Bus.Ecrire8(Registres.VMAIN,128);
        Bus.Ecrire8(Registres.VMADDL,adresse); Bus.Ecrire8(Registres.VMADDH,adresse>>8);
        int p=Graphismes.Entier(Descripteur(texte)+20);
        for(int x=colonne;x<32;x++)
        {
            int c=Bus.Lire8(p++);
            if(c==0) return;
            Bus.Ecrire8(Registres.VMDATAL,c-32); Bus.Ecrire8(Registres.VMDATAH,0);
        }
    }
}

public static class Collision
{
    public static bool Rectangles(int ax,int ay,int largeurA,int hauteurA,int bx,int by,int largeurB,int hauteurB) =>
        largeurA>0 && hauteurA>0 && largeurB>0 && hauteurB>0 &&
        ax+largeurA>bx && ax<bx+largeurB && ay+hauteurA>by && ay<by+hauteurB;
}
