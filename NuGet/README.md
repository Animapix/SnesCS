# SnesCS

Sur Windows, macOS (Intel ou Apple Silicon) ou Linux (x64 ou ARM64) avec le SDK .NET 10, créez un projet console et exécutez `dotnet add package SnesCS` dans le dossier du projet. Remplacez le contenu de Program.cs par cet exemple. Le fond clignote en rouge.

```csharp
using SuperNes;

static class Jeu
{
    static void Main()
    {
        ConsoleSnes.Demarrer();
        int image = 0;
        while (true)
        {
            ConsoleSnes.AttendreImage();
            Video.Luminosite(15);
            Palette.Couleur(0, image < 30 ? 31 : 0, 0, 0);
            image++;
            if (image == 60) image = 0;
        }
    }
}
```

Lancez `dotnet build`, puis ouvrez la ROM du dossier `bin/Debug/net10.0` dans Mesen. Le compilateur Super NES accepte un sous-ensemble de C#. Utilisez un point d’entrée explicite `static void Main()`. Les images du jeu vont dans `Ressources` et les sons dans `Audio`.

## Licence et sources

[Sources du SDK et contributions](https://github.com/Animapix/SnesCS). Les fichiers Animapix sont sous MPL 2.0. Les notices d’Asar sont incluses sous `tools/Outils/Asar`.
