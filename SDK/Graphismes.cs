// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Graphismes
{
    static int Descripteur(string fichier) => throw new System.PlatformNotSupportedException();
    internal static int Entier(int p) =>
        Bus.Lire8(p) | (Bus.Lire8(p+1)<<8) | (Bus.Lire8(p+2)<<16) | (Bus.Lire8(p+3)<<24);

    // Charger pendant un blanking forcé, ou dans un budget VBlank suffisant.
    public static bool ChargerFond(string fichier,int motVRAM,int indexCouleur)
    {
        int p=Descripteur(fichier);
        if(Bus.Lire8(p+24)!=1) return false;
        int taille=Entier(p+4);
        if(taille==0) return false;
        Video.ChargerVRAM(Entier(p),motVRAM,taille);
        Video.ChargerPalette(Entier(p+8),indexCouleur,32);
        return true;
    }
    public static bool ChargerSprite(string fichier)
    {
        int p=Descripteur(fichier);
        if(Bus.Lire8(p+24)!=1) return false;
        int taille=Entier(p+16);
        if(taille==0) return false;
        Video.ChargerVRAM(Entier(p+12),0,taille);
        Video.ChargerPalette(Entier(p+8),128,32);
        return true;
    }
    public static void AfficherSprite(int numero,int x,int y) =>
        Ppu.Sprite(numero,x,y,0,0,3,false,false,false);
}
