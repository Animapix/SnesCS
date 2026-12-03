// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Entrees
{
    // Instantané des quatre registres de lecture automatique. Appeler après AttendreImage.
    public static int Automatique(int index)
    {
        int r=Registres.JOY1L+((index&3)<<1);
        return Bus.Lire8(r)|(Bus.Lire8(r+1)<<8);
    }
    public static void Verrouiller()
    {
        Bus.Ecrire8(Registres.JOYSER0,1); Bus.Ecrire8(Registres.JOYSER0,0);
    }
    // Une lecture fait avancer les deux lignes du port. Conserver les deux bits pour un multitap.
    public static int LireLignes(int port) => Bus.Lire8(Registres.JOYSER0+(port&1))&3;
    public static int LireSerie(int port,int nombreBits)
    {
        int valeur=0;
        for(int i=0;i<nombreBits;i++) valeur=(valeur<<1)|(LireLignes(port)&1);
        return valeur;
    }
    public static int MouvementSouris(int octet) =>
        (octet&128)!=0 ? -(octet&127) : octet&127;
}
