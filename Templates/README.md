## Mon premier jeu Super NES

Installe le **SDK .NET 10** pour ton système. Sur Mac, choisis **Arm64** pour un Mac Apple Silicon (M1, M2 ou ultérieur) ou **x64** pour un Mac Intel. Sur Linux x64 ou ARM64, suis les instructions de ta distribution. Le même modèle fonctionne aussi sous Windows. [Télécharger le SDK](https://dotnet.microsoft.com/download/dotnet/10.0) · [Installer .NET sur Linux](https://learn.microsoft.com/fr-fr/dotnet/core/install/linux)

Ouvre l’application **Terminal** sur Mac ou un terminal sur Linux. Tape `dotnet --list-sdks` et vérifie qu’une ligne commence par `10.`. Installe ensuite le modèle une fois sur ton ordinateur :

```sh
dotnet new install SnesCS.Templates
```

Place-toi dans le dossier où tu ranges tes jeux. Les commandes suivantes créent le dossier `MyGame`, téléchargent SnesCS depuis NuGet à la première compilation et génèrent la ROM :

```sh
dotnet new snes -n MyGame
cd MyGame
dotnet build
```

La ROM se trouve dans `bin/Debug/net10.0/MyGame.sfc`, à partir du dossier `MyGame`. Pour jouer, ouvre ce fichier dans un émulateur Super NES compatible avec ton système, par exemple [Mesen 2](https://github.com/SourMesen/Mesen2/releases). La croix déplace le premier champignon. Maintiens **B** pour déplacer le second.

**Ton premier changement.** Dans `Player.cs`, passe `Speed` de `2` à `4`. Enregistre, relance `dotnet build` et rouvre la ROM dans ton émulateur. Tu peux ensuite remplacer `Resources/mushroom.png` par ton dessin de 32 × 32 pixels, avec un fond transparent et jusqu’à 15 couleurs opaques.
