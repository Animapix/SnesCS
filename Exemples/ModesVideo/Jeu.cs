// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Jeu
{
    [RessourceRom("motif.bin")] static int Motif() => 0;
    [RessourceRom("mode7.bin")] static int FondMode7() => 0;
    [RessourceRom("bandes.bin")] static int Bandes() => 0;
    [Routine65816("activer_interruptions")] static void Interruptions() { }

    static void Afficher(int mode)
    {
        Video.Eteindre();
        Ppu.Mode(mode,0); Ppu.Ecrans(1,0);
        Ppu.Carte(0,0x4000,0);
        Bus.Ecrire8(0x210b,0);
        Video.ChargerVRAM(Motif()+64,0x4000,2048);
        Video.ChargerVRAM(Motif(),0,64);
        Ppu.Defilement(0,0,0);
        if(mode==7)
        {
            Video.ChargerVRAM(FondMode7(),0,32768);
            Ppu.MatriceMode7(256,0,0,256,0,0);
        }
        Palette.Couleur(0,1,1,2);
        Palette.Couleur(1,31,20,8);
        Video.Luminosite(15);
    }
    static void Main()
    {
        ConsoleSnes.Demarrer();
        int mode=0;
        Afficher(mode);
        Bus.Ecrire8(0x7f2000,0); Bus.Ecrire8(0x7f2001,0);
        Interruptions();
        Dma.ConfigurerHDMA(2,0,0,Bandes(),0);
        Dma.ActiverHDMA(4);
        int ancien=0;
        while(true)
        {
            ConsoleSnes.AttendreImage();
            int pad=ConsoleSnes.LireManette(0);
            if ((pad & Bouton.R)!=0 && (ancien & Bouton.R)==0)
            {
                mode=(mode+1)&7;
                Dma.ActiverHDMA(0);
                Afficher(mode);
                Dma.ActiverHDMA(4);
            }
            Bus.Ecrire8(0x7f2002,mode);
            ancien=pad;
        }
    }
}
