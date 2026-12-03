// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class Routine65816Attribute(string symbole) : System.Attribute
{
    public string Symbole { get; } = symbole;
}

public static class Bus
{
    public static int Lire8(int adresse) => throw new System.PlatformNotSupportedException();
    public static void Ecrire8(int adresse, int valeur) => throw new System.PlatformNotSupportedException();
}

public static class Palette
{
    // Appeler pendant le VBlank ou lorsque l'écran est en blanking forcé.
    public static void Couleur(int index, int rouge, int vert, int bleu)
    {
        Bus.Ecrire8(0x2121, index);
        Bus.Ecrire8(0x2122, (rouge & 31) | ((vert & 7) << 5));
        Bus.Ecrire8(0x2122, ((vert & 31) >> 3) | ((bleu & 31) << 2));
    }
}
