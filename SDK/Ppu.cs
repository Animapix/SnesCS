// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Ppu
{
    public static void Mode(int mode,int grandesTuiles) => Bus.Ecrire8(0x2105,(mode & 7) | (grandesTuiles << 4));
    public static void Ecrans(int principal,int secondaire)
    {
        Bus.Ecrire8(0x212c,principal); Bus.Ecrire8(0x212d,secondaire);
    }
    public static void Carte(int couche,int adresseMot,int taille) =>
        Bus.Ecrire8(0x2107+(couche&3),((adresseMot>>8)&252)|(taille&3));
    public static void Defilement(int couche,int x,int y)
    {
        int registre=0x210d+((couche&3)<<1);
        DoubleEcriture(registre,x); DoubleEcriture(registre+1,y);
    }
    static void DoubleEcriture(int registre,int valeur)
    {
        Bus.Ecrire8(registre,valeur); Bus.Ecrire8(registre,valeur>>8);
    }
    public static void MatriceMode7(int a,int b,int c,int d,int centreX,int centreY)
    {
        DoubleEcriture(0x211b,a); DoubleEcriture(0x211c,b);
        DoubleEcriture(0x211d,c); DoubleEcriture(0x211e,d);
        DoubleEcriture(0x211f,centreX); DoubleEcriture(0x2120,centreY);
    }
    public static void Mosaique(int taille,int couches) => Bus.Ecrire8(0x2106,(((taille-1)&15)<<4)|(couches&15));
    public static void Fenetres(int gauche1,int droite1,int gauche2,int droite2)
    {
        Bus.Ecrire8(0x2126,gauche1); Bus.Ecrire8(0x2127,droite1);
        Bus.Ecrire8(0x2128,gauche2); Bus.Ecrire8(0x2129,droite2);
    }
    public static void Sprite(int slot,int x,int y,int tuile,int palette,int priorite,bool miroirX,bool miroirY,bool grand)
    {
        if(slot<0 || slot>=128) return;
        int adresse=0x0200+(slot<<2);
        Bus.Ecrire8(adresse,x); Bus.Ecrire8(adresse+1,y); Bus.Ecrire8(adresse+2,tuile);
        int attribut=((tuile>>8)&1)|((palette&7)<<1)|((priorite&3)<<4);
        if(miroirX) attribut|=64;
        if(miroirY) attribut|=128;
        Bus.Ecrire8(adresse+3,attribut);
        int table=0x0400+(slot>>2), shift=(slot&3)<<1;
        int bits=(x>>8)&1;
        if(grand) bits|=2;
        Bus.Ecrire8(table,(Bus.Lire8(table)&~(3<<shift))|(bits<<shift));
    }
}

public static class Dma
{
    public static void Configurer(int canal,int mode,int portB,int adresse,int longueur)
    {
        int r=0x4300+((canal&7)<<4);
        Bus.Ecrire8(r,mode); Bus.Ecrire8(r+1,portB);
        Bus.Ecrire8(r+2,adresse); Bus.Ecrire8(r+3,adresse>>8); Bus.Ecrire8(r+4,adresse>>16);
        Bus.Ecrire8(r+5,longueur); Bus.Ecrire8(r+6,longueur>>8);
    }
    public static void Transferer(int masque) => Bus.Ecrire8(0x420b,masque);
    public static void ConfigurerHDMA(int canal,int mode,int portB,int table,int banqueIndirecte)
    {
        Configurer(canal,mode,portB,table,0);
        Bus.Ecrire8(0x4307+((canal&7)<<4),banqueIndirecte);
    }
    public static void ActiverHDMA(int masque) => Bus.Ecrire8(0x420c,masque);
}
