// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Musique
{
    static int debut, position, image, voix;
    static bool boucle;
    static int Descripteur(string fichier) => throw new System.PlatformNotSupportedException();

    public static bool Lancer(string fichier,bool repeter)
    {
        int p=Descripteur(fichier);
        if(Bus.Lire8(p+24)!=2) return false;
        Arreter();
        debut=Graphismes.Entier(p); position=debut; image=0; boucle=repeter;
        return true;
    }
    public static void Arreter()
    {
        if(voix!=0) Audio.Couper(voix);
        voix=0;position=0;
    }
    // Une fois par rafraîchissement. Les voix 0 à 6 sont allouées aux notes.
    public static void Avancer()
    {
        if(position==0) return;
        while(Graphismes.Entier(position)<=image)
        {
            int cmd=Bus.Lire8(position+4);
            if(cmd==255)
            {
                Arreter();
                if(boucle){position=debut;image=0;}
                return;
            }
            if(cmd>=128)
            {
                int bit=1<<(cmd&7);
                Audio.Couper(bit);voix&=~bit;
            }
            else
            {
                int pitch=Bus.Lire8(position+5)|(Bus.Lire8(position+6)<<8);
                Audio.Jouer(cmd,0,pitch,Bus.Lire8(position+7));voix|=1<<cmd;
            }
            position+=8;
        }
        image++;
    }
}
