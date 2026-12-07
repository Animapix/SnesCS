# Travailler depuis les sources

Installe le SDK .NET 10 et ouvre un terminal à la racine du dépôt `SnesCS`. [Installer .NET](../NuGet/README.md#installer-net)

## Compiler la démo

```sh
dotnet build Templates/Game/SnesGame.csproj
```

Ouvre `Templates/Game/bin/Debug/net10.0/SnesGame.sfc` dans ton émulateur Super NES. La démo utilise les sources du SDK de la branche courante.

## Créer un jeu avec les sources locales

1. Crée un dossier pour ton jeu. Par exemple, place `Mon jeu` à côté du dépôt `SnesCS`.
2. Dans ce dossier, crée `MonJeu.csproj` avec le contenu suivant. Si tu ranges ton jeu ailleurs, adapte le chemin dans `Import`.

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <Import Project="../SnesCS/SDK/SnesCS.targets" />
   </Project>
   ```

3. À côté du `.csproj`, crée `Game.cs` avec un point d’entrée `static void Main()`. Pour un premier essai, copie le bloc de code C# du [guide de démarrage](../NuGet/README.md#ajouter-snescs-à-ton-projet).
4. Depuis le dossier du jeu, lance `dotnet build`, puis ouvre `bin/Debug/net10.0/MonJeu.sfc`. Relance la compilation après chaque modification du jeu ou du SDK.

Pour choisir la région, le titre ou le type de cartouche, règle les propriétés dans le `.csproj`. [Options de compilation](SDK.md#compilation)

Si tu préfères partir de la démo à deux joueurs avec le paquet NuGet, suis le [guide du modèle](../Templates/README.md).

## Essayer La Traversée

Depuis la racine du dépôt, compile l’exemple.

```sh
dotnet build Examples/TheCrossing/TheCrossing.csproj
```

Ouvre `Examples/TheCrossing/bin/Debug/net10.0/TheCrossing.sfc`. Appuie sur **Start**, puis utilise la croix pour atteindre le bord droit en évitant les obstacles.

Pour essayer **TheCrossing** ou **VideoModes** en dehors du dépôt, copie le dossier complet de l’exemple avec ses ressources. Ouvre un terminal dans ce dossier et lance `dotnet build`. Le projet utilise les sources du SDK dans le dépôt et restaure le paquet NuGet SnesCS quand il est copié seul.

![La Traversée en émulation](images/TheCrossing.png)

## Lancer un jeu dans Mesen sous Windows

Depuis la racine du dépôt, choisis la commande qui correspond au jeu. Chacune compile le projet puis ouvre la ROM dans Mesen 2.

| Jeu | Commande PowerShell |
|---|---|
| Démo à deux joueurs | `.\Scripts\Run.cmd` |
| Projet voisin du dépôt | `.\Scripts\Run.cmd project "..\Mon jeu"` |
| La Traversée | `.\Examples\TheCrossing\Run.cmd` |

Si le lanceur ne trouve pas Mesen, indique le chemin complet de `Mesen.exe` dans la variable d’environnement `MESEN_EXE`.

## Consulter la référence du SDK

- Afficher et déplacer un sprite à la manette. [Graphismes](SDK.md#graphics) · [Manettes](SDK.md#controller)
- Construire le décor ou charger un niveau. [Tilemap](SDK.md#tilemap) · [Import LDtk](SDK.md#import-ldtk)
- Préparer les fichiers du jeu et jouer des sons. [Formats des ressources](SDK.md#ressources) · [Bruitages](SDK.md#audio) · [Musique](SDK.md#music)
- Accéder aux registres, appeler une routine assembleur ou gérer la RAM. [Registres](SDK.md#registers) · [Attributs](SDK.md#attributs) · [Mémoire](SDK.md#mémoire)

## Diagnostiquer les sprites dans Mesen

1. Ouvrir la ROM dans Mesen 2.
2. Dans la fenêtre de scripts du débogueur, ouvrir et exécuter `Tools/Mesen/SpriteLoad.lua` depuis le dépôt. Dans un paquet construit avec V5, le fichier se trouve sous `tools/Mesen/SpriteLoad.lua`.
3. Rejouer le passage concerné. Surveiller `Range` et `Time` pour les limites de la PPU, et l’évolution de `No SDK update` pour la cadence des transferts de sprites. [Lecture des indicateurs](SDK.md#moniteur-de-charge-des-sprites)

## Reproduire les tests

Sous Windows, avec Mesen 2 installé, lance ces commandes depuis la racine du dépôt.

```powershell
.\Scripts\Run.cmd test
.\Scripts\Run.cmd suite
```

`test` vérifie le SDK et les diagnostics du compilateur. `suite` vérifie l’encodage des 256 opcodes du 65816, puis exécute les exemples et les tests de cartouches. Pour inclure les essais Snes9x, installe Python 64 bits, rends la commande `python` accessible et règle `SNESCS_SNES9X` sur le chemin du cœur libretro Snes9x 64 bits avant de lancer `suite`. [Résultats et portée des essais](HARDWARE-COVERAGE.md)

## Construire les paquets NuGet

```sh
dotnet pack NuGet/SnesCS.csproj -c Release -o dist
dotnet pack Templates/SnesCS.Templates.csproj -c Release -o dist
```

Tu trouveras les deux fichiers `.nupkg` dans `dist/`, l’un pour le SDK et l’autre pour le modèle. Le SDK inclut l’assembleur Asar. [Sources et licences d’Asar](../Tools/Asar)
