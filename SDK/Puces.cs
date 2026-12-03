// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Sdd1
{
    // Canal 3 et fenêtre C0-CF. La source est une adresse de ressource LoROM du kit.
    public static void Decompresser(int source,int offsetWram,int longueur)
    {
        int position=(((source>>16)&127)<<15)|(source&32767);
        Bus.Ecrire8(0x4804,position>>20);
        Bus.Ecrire8(Registres.WMADDL,offsetWram);
        Bus.Ecrire8(Registres.WMADDM,offsetWram>>8);
        Bus.Ecrire8(Registres.WMADDH,offsetWram>>16);
        Dma.Configurer(3,8,0x80,0xc00000|(position&0xfffff),longueur);
        Bus.Ecrire8(0x4800,8); Bus.Ecrire8(0x4801,8);
        Dma.Transferer(8);
    }
}
public static class Spc7110
{
    public static void CommencerBloc(int repertoire,int index,int depart)
    {
        Bus.Ecrire8(0x4801,repertoire); Bus.Ecrire8(0x4802,repertoire>>8); Bus.Ecrire8(0x4803,repertoire>>16);
        Bus.Ecrire8(0x4804,index); Bus.Ecrire8(0x4805,depart); Bus.Ecrire8(0x4806,depart>>8);
        while ((Bus.Lire8(0x480c)&128)==0) { }
    }
    public static int LireOctet() => Bus.Lire8(0x4800);
}
