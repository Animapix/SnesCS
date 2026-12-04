# SnesCS

**Ton premier jeu Super NES ?** Commence par [SnesCS.Templates](https://www.nuget.org/packages/SnesCS.Templates). Le modèle crée un projet jouable avec deux champignons et un guide pour le modifier.

## Installer .NET

Installe le **SDK .NET 10** pour ton système. Sur Mac, choisis **Arm64** pour un Mac Apple Silicon (M1, M2 ou ultérieur) ou **x64** pour un Mac Intel. Sur Linux x64 ou ARM64, suis les instructions de ta distribution. SnesCS fonctionne aussi sous Windows. [Télécharger le SDK](https://dotnet.microsoft.com/download/dotnet/10.0) · [Installer .NET sur Linux](https://learn.microsoft.com/fr-fr/dotnet/core/install/linux)

Ouvre l’application **Terminal** sur Mac ou un terminal sur Linux. Tape `dotnet --list-sdks` et vérifie qu’une ligne commence par `10.`.

## Ajouter SnesCS à ton projet

Dans le dossier de ton projet console .NET 10, lance :

```sh
dotnet add package SnesCS
```

Remplace le contenu de `Program.cs` par cet exemple. Le fond clignote en rouge.

```csharp
using SuperNes;

static class Game
{
    static void Main()
    {
        SnesConsole.Initialize();
        int frame = 0;
        while (true)
        {
            SnesConsole.WaitForFrame();
            Video.SetBrightness(15);
            Palette.SetColor(0, frame < 30 ? 31 : 0, 0, 0);
            frame++;
            if (frame == 60) frame = 0;
        }
    }
}
```

Lance `dotnet build`, puis ouvre la ROM du dossier `bin/Debug/net10.0` dans Mesen. Le compilateur Super NES accepte un sous-ensemble de C#. Utilise un point d’entrée explicite `static void Main()`. Range les PNG, WAV, MIDI et projets LDtk dans les dossiers de ton choix et référence-les par leur chemin relatif au projet.

## Niveaux et objets

Un calque de tuiles LDtk peut mesurer jusqu’à 8 192 × 256 pixels. Au-delà de 4 096 pixels de large, `LdtkLayer.Map.SetCamera(x)` charge les colonnes qui entrent à l’écran. `ActiveArea` sélectionne les objets présents dans une zone, `CollisionGroup` recherche les contacts entre rectangles et `FrameCadence` permet d’espacer certaines mises à jour. [Référence technique du SDK](https://github.com/Animapix/SnesCS/blob/main/docs/SDK.md)

## Licence et sources

[Sources du SDK et contributions](https://github.com/Animapix/SnesCS). Les fichiers Animapix sont sous MPL 2.0. Les notices d’Asar sont incluses sous `tools/Outils/Asar`.
