// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class RessourceRomAttribute(string fichier) : System.Attribute
{
    public string Fichier { get; } = fichier;
}

public static class Video
{
    public static void Luminosite(int niveau) => Bus.Ecrire8(0x2100,niveau & 15);
    public static void Eteindre() => Bus.Ecrire8(0x2100,128);
    public static void DefilementBG1(int x,int y)
    {
        Bus.Ecrire8(0x210d,x); Bus.Ecrire8(0x210d,x>>8);
        Bus.Ecrire8(0x210e,y); Bus.Ecrire8(0x210e,y>>8);
    }
    // Canal 1. La source et le transfert doivent tenir dans une banque.
    static void Transferer(int adresse,int taille,int port,int mode)
    {
        Dma.Configurer(1,mode,port,adresse,taille);
        Dma.Transferer(2);
    }
    public static void ChargerVRAM(int adresse,int motVRAM,int octets)
    {
        Bus.Ecrire8(0x2115,128); Bus.Ecrire8(0x2116,motVRAM); Bus.Ecrire8(0x2117,motVRAM>>8);
        Transferer(adresse,octets,0x18,1);
    }
    public static void ChargerPalette(int adresse,int index,int octets)
    {
        Bus.Ecrire8(0x2121,index); Transferer(adresse,octets,0x22,0);
    }
}
