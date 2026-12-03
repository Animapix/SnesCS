// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Audio
{
    [Routine65816("installer_audio")]
    static void Installer() => throw new System.PlatformNotSupportedException();

    // Un appel au démarrage. La boîte aux lettres est partagée avec le SPC700.
    public static void Initialiser()
    {
        Installer();
        Registre(0x6c,0x20); Registre(0x2c,0); Registre(0x3c,0);
        Registre(0x4d,0); Registre(0x2d,0); Registre(0x3d,0);
        Registre(0x5d,3); Registre(0x0c,96); Registre(0x1c,96); Registre(0x5c,0);
    }
    public static void Registre(int registre,int valeur)
    {
        int jeton=(Bus.Lire8(0x2140)+1)&255;
        Bus.Ecrire8(0x2141,registre); Bus.Ecrire8(0x2142,valeur);
        Bus.Ecrire8(0x2140,jeton);
        while(Bus.Lire8(0x2140)!=jeton) { }
    }
    public static void Jouer(int voix,int instrument,int hauteur,int volume)
    {
        int v=(voix&7)<<4;
        Registre(v,volume); Registre(v+1,volume);
        Registre(v+2,hauteur); Registre(v+3,hauteur>>8);
        Registre(v+4,instrument); Registre(v+5,0); Registre(v+7,127);
        Registre(0x5c,0); Registre(0x4c,1<<(voix&7));
    }
    public static void Couper(int masqueVoix) => Registre(0x5c,masqueVoix);
}
