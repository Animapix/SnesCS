// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Bouton
{
    public const int R = 16, L = 32, X = 64, A = 128, Start = 4096, Select = 8192, Y = 16384;
    public const int Droite = 256, Gauche = 512, Bas = 1024, Haut = 2048, B = 32768;
}

public static class ConsoleSnes
{
    // Ces quatre appels sont remplacés par leurs routines 65816.
    public static void Demarrer() => throw new System.PlatformNotSupportedException();
    public static void AttendreImage() => throw new System.PlatformNotSupportedException();
    public static int LireManette(int port) => throw new System.PlatformNotSupportedException();
    public static void PlacerSprite(int numero, int x, int y) => throw new System.PlatformNotSupportedException();
}

