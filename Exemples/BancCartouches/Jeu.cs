// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Jeu
{
    [RessourceRom("flux.bin")] static int Flux() => 0;
    static void Mot(int port,int valeur)
    {
        Bus.Ecrire8(port,valeur);
        Bus.Ecrire8(port,valeur>>8);
    }
    static int Mot32(int p) => Bus.Lire8(p) | (Bus.Lire8(p+1)<<8) | (Bus.Lire8(p+2)<<16) | (Bus.Lire8(p+3)<<24);
    static bool FluxAttendu(int a,int b,int c,int d) =>
        Mot32(0x7f2100)==a && Mot32(0x7f2104)==b && Mot32(0x7f2108)==c && Mot32(0x7f210c)==d;
    static int Mesurer()
    {
#if OBC1
        Bus.Ecrire8(0x7ff5,1);
        Bus.Ecrire8(0x7ff6,7);
        Bus.Ecrire8(0x7ff0,42);
        return Bus.Lire8(0x781c); // Base $7800 + 4 * objet 7.
#elif CX4
        Bus.Ecrire8(0x7f80,42);
        Bus.Ecrire8(0x7f81,12);
        return Bus.Lire8(0x7fc0); // Miroir du premier registre du Cx4.
#elif SDD1
        Sdd1.Decompresser(Flux(),0x12100,16);
        if(!FluxAttendu(-1016899324,243049766,2044923432,-600104839)) return 1;
        Bus.Ecrire8(0x4804,2);
        Bus.Ecrire8(0x4805,1);
        return Bus.Lire8(0x4804)+40;
#elif SPC7110 || SPC7110_RTC
        Spc7110.CommencerBloc(0,0,0);
        for(int i=0;i<16;i++) Bus.Ecrire8(0x7f2100+i,Spc7110.LireOctet());
        if(!FluxAttendu(1881153038,1897930302,823861055,1079729973)) return 1;
        Bus.Ecrire8(0x482e,0);
        Bus.Ecrire8(0x4820,6); Bus.Ecrire8(0x4821,0);
        Bus.Ecrire8(0x4824,7); Bus.Ecrire8(0x4825,0);
        while ((Bus.Lire8(0x482f)&128)!=0) { }
        return Bus.Lire8(0x4828); // Multiplication dans la puce.
#elif DSP1
        Bus.Ecrire8(0x208000,0);
        Mot(0x208000,84); Mot(0x208000,0x4000);
        return Bus.Lire8(0x208000);
#elif DSP2
        Bus.Ecrire8(0x208000,9);
        Mot(0x208000,6); Mot(0x208000,7);
        return Bus.Lire8(0x208000);
#elif DSP3
        Bus.Ecrire8(0x208000,6); Mot(0x208000,0x0a0a);
        Bus.Ecrire8(0x208000,3); Mot(0x208000,0x0402);
        return Bus.Lire8(0x208000);
#elif DSP4
        Mot(0x308000,0); Mot(0x308000,6); Mot(0x308000,7);
        return Bus.Lire8(0x308000);
#elif ST010
        Bus.Ecrire8(0x600000,0);
        Bus.Ecrire8(0x680000,3); Bus.Ecrire8(0x680001,0);
        Bus.Ecrire8(0x680002,7); Bus.Ecrire8(0x680003,0);
        Bus.Ecrire8(0x680020,6); Bus.Ecrire8(0x680021,128);
        while ((Bus.Lire8(0x680021)&128)!=0) { }
        return Bus.Lire8(0x680010);
#elif ST011
        Bus.Ecrire8(0x68012c,0x55); Bus.Ecrire8(0x68012e,0xaa);
        Bus.Ecrire8(0x680000,4);
        return 42+Bus.Lire8(0x68012c)+Bus.Lire8(0x68012e);
#elif ST018
        Bus.Ecrire8(0x3804,0); Bus.Ecrire8(0x3804,1); Bus.Ecrire8(0x3804,0);
        return Bus.Lire8(0x3804)==0x81 ? 42 : 0;
#elif SRTC
        Bus.Ecrire8(0x2801,0x0d);
        int start=Bus.Lire8(0x2800)&15;
        int unites=Bus.Lire8(0x2800)&15;
        return start==15 && unites<10 ? 42 : 0;
#elif HiROM_SRAM
        Bus.Ecrire8(0x306123,42);
        return Bus.Lire8(0xb06123);
#elif LoROM_SRAM
        Bus.Ecrire8(0x700123,42);
        return Bus.Lire8(0xf00123);
#else
#error Profil sans mesure dans cet exemple.
#endif
    }
    static void Main()
    {
        ConsoleSnes.Demarrer();
        int mesure=Mesurer();
        Bus.Ecrire8(0x7f2004,mesure); Bus.Ecrire8(0x7f2005,0xa7);
        while(true)
        {
            ConsoleSnes.AttendreImage();
            ConsoleSnes.PlacerSprite(0,mesure+64,96);
        }
    }
}
