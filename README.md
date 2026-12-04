# SnesCS

Ce SDK permet de créer un jeu Super NES en C# avec .NET 10. À partir du code du jeu et de ses ressources, il produit une ROM au format `.sfc`. Le compilateur prend en charge un sous-ensemble de C#. La [couverture matérielle](COUVERTURE.md) indique ce qui a été testé en émulation.

Pour retrouver une fonction, ses paramètres et sa valeur de retour, consulte la [documentation du SDK et la référence des fonctions](docs/SDK.md).

## Mon premier jeu Super NES

Installe le **SDK .NET 10** pour ton système. Sur Mac, choisis **Arm64** pour un Mac Apple Silicon (M1, M2 ou ultérieur) ou **x64** pour un Mac Intel. Sur Linux x64 ou ARM64, suis les instructions de ta distribution. Le même modèle fonctionne aussi sous Windows. [Télécharger le SDK](https://dotnet.microsoft.com/download/dotnet/10.0) · [Installer .NET sur Linux](https://learn.microsoft.com/fr-fr/dotnet/core/install/linux)

Ouvre l’application **Terminal** sur Mac ou un terminal sur Linux. Tape `dotnet --list-sdks` et vérifie qu’une ligne commence par `10.`. Installe ensuite le modèle une fois sur ton ordinateur :

```sh
dotnet new install SnesCS.Templates
```

Place-toi dans le dossier où tu ranges tes jeux. Les commandes suivantes créent le dossier `MonJeu`, téléchargent SnesCS depuis NuGet à la première compilation et génèrent la ROM :

```sh
dotnet new snes -n MonJeu
cd MonJeu
dotnet build
```

La ROM se trouve dans `bin/Debug/net10.0/MonJeu.sfc`, à partir du dossier `MonJeu`. Pour jouer, ouvre ce fichier dans un émulateur Super NES compatible avec ton système, par exemple [Mesen 2](https://github.com/SourMesen/Mesen2/releases). La croix déplace le premier champignon. Maintiens **B** pour déplacer le second.

**Ton premier changement.** Dans `Player.cs`, passe `Speed` de `2` à `4`. Enregistre, relance `dotnet build` et rouvre la ROM dans Mesen. Tu peux ensuite remplacer `Ressources/champignon.png` par ton dessin de 32 × 32 pixels, avec un fond transparent et jusqu’à 15 couleurs opaques.

## Ajouter SnesCS à un projet existant

Dans le dossier de ton projet console .NET 10, lance `dotnet add package SnesCS`. Remplace le contenu de **Program.cs** par [le premier exemple](NuGet/README.md), puis lance **dotnet build**.

## Jouer à La Traversée

Si tu as téléchargé le dépôt, ouvre un terminal à sa racine et lance :

```sh
dotnet build Exemples/LaTraversee/LaTraversee.csproj
```

Ouvre ensuite `Exemples/LaTraversee/bin/Debug/net10.0/LaTraversee.sfc` dans ton émulateur. La musique et les bruitages sont compilés avec la ROM. Sous Windows, tu peux aussi ouvrir le dossier de l’exemple et double-cliquer sur **Tester.cmd**, ou ouvrir ce dossier dans VS Code et appuyer sur **F5**. Appuie sur **Start**, déplace le champignon avec la croix et atteins le bord droit. Les trois obstacles bougent. Après une collision ou une victoire, **Start** relance le niveau. Pour changer la vitesse, modifie `Speed` dans le fichier `Game.cs` de cet exemple.

Pour compiler uniquement, exécute `dotnet build` dans le dossier du jeu. La cartouche se trouve sous `bin/Debug/net10.0`. L'émulateur est facultatif. Pour jouer, le lanceur accepte le chemin de Mesen 2 dans `MESEN_EXE`, dans `Outils/Mesen/Mesen.exe` ou dans le PATH.

![La Traversée en émulation](Apercus/LaTraversee.png)

## Créer un jeu depuis le dépôt sous Windows

1. Depuis la racine du dépôt, double-clique sur **CreerJeu.cmd** et donne un nom au jeu. En PowerShell, tu peux aussi lancer `.\CreerJeu.cmd "Mon first jeu"`.
2. Ouvre le dossier créé sous **Mes jeux** dans VS Code et appuie sur **F5**. La croix déplace le premier champignon. Maintiens **B** pour déplacer le second.
3. Dans **Player.cs**, change `Speed` de 2 à 4 et relance. Le PNG modifiable se trouve sous **Ressources**. Le modèle partage le compilateur du kit via son fichier de projet.

Le jeu désigne ses images par leur nom. Voici le chargement du champignon de 32 × 32 pixels du modèle.

```csharp
SnesConsole.InitializeBlank();
Graphics.LoadSprite("champignon.png");
Video.SetBrightness(15);
```

Pour lire la manette, crée un `Controller` avant la boucle. À chaque image, appelle `SnesConsole.WaitForFrame()`, puis `controller.Read()`. Utilise `controller.IsButtonDown(Button.Left)` pour le déplacement et `controller.IsButtonPressed(Button.A)` pour détecter un nouvel appui. Place le sprite avec `Graphics.DrawSprite(0, x, y)`.

Pour une animation de 32 × 32 pixels, charge la planche avec `Graphics.LoadSprite("Graphics/marche.png", 32)` et choisis la pose avec `Graphics.DrawSpriteFrame(0, x, y, pose)`. Ajoute `flipX: true` pour la retourner horizontalement. Pour régler directement la tuile, la palette, la priorité et la taille, utilise `Ppu.SetSprite`.

### Images, cartes et audio

- Indique le chemin du PNG depuis le dossier du jeu. Pour les PNG à la racine ou directement sous **Ressources**, le nom seul suffit. Le convertisseur accepte les PNG RGB, RGBA et indexés, non entrelacés. Utilise des dimensions multiples de huit, une transparence binaire et jusqu'à quinze couleurs opaques après conversion en BGR555. Une faute dans un nom de PNG littéral fait échouer la compilation.
- `Graphics.LoadBackground("decor.png", motVRAM, indexCouleur)` envoie tuiles 4 bpp et palette par DMA. Pour les sprites, le kit réorganise les tuiles sur des lignes de 16 tuiles. `LoadSprite(fileName)` charge une image jusqu'à 128 × 128 dans la première page OBJ et la première palette sprite. Sa valeur de retour vaut faux si la planche dépasse ce format. Pour les mises à jour volumineuses, éteins l'affichage pendant le transfert.
- Pour dessiner un niveau défini dans le jeu, utilise une `Tilemap` avec un PNG et un tableau C# `byte[,]`. Elle gère les tuiles matérielles de 8 × 8 et 16 × 16 pixels en mode 1. [Référence de Tilemap](docs/SDK.md#tilemap).
- Pour peindre un niveau dans LDtk, utilise un calque Tiles et son tileset PNG. Le SDK accepte jusqu’à 32 écrans de large. Au-delà de 16 écrans, `Map.SetCamera(x)` charge en VRAM les colonnes qui entrent dans la vue. Les collisions et les tags restent accessibles sur toute la carte. [Référence de l’import LDtk](docs/SDK.md#import-ldtk)
- Un fichier texte sous **Ressources** produit une carte de 32 × 32 tuiles. L'index de caractère suit l'ASCII à partir de l'espace. Les cartes de *La Traversée* donnent des exemples de titre, niveau, victoire et défaite. Un fichier **.bin** peut contenir un niveau, une table HDMA ou des graphismes préparés dans un autre format. `RomResource` permet d'en obtenir l'adresse sur le bus.
- Pour les sprites en coordonnées écran, `Graphics.CullSprite` vérifie la visibilité dans la fenêtre de 256 × 224 pixels. `Graphics.HideSprite` masque explicitement un slot. [Référence Graphics](docs/SDK.md#graphics)
- Les WAV et MIDI peuvent être placés à la racine ou dans tout sous-dossier du projet et référencés par chemin relatif, sans déclaration dans le fichier projet. Exporte en PCM mono 16 bits à 22 050, 32 000 ou 44 100 Hz. Le compilateur adapte la fréquence à 32 000 Hz si nécessaire. Le compilateur encode les blocs BRR et construit le répertoire du DSP. L'instrument 0 est une onde bouclée. Les WAV directement sous `Audio/` conservent leur numérotation historique. `Audio.Play(path)` joue un WAV par chemin. Les paramètres facultatifs `voice`, `pitch` et `volume` valent respectivement 7, 4096 et 80 par défaut. `Audio.Initialize()` charge le pilote SPC700 une fois au démarrage. `Audio.Play(voice, instrument, pitch, volume)` utilise l'une des huit voix. La hauteur 4096 correspond à la fréquence de l'échantillon. Pour la musique, utilise un fichier MIDI de type 0 ou 1. Utilise des notes et du tempo, le programme 0 et jusqu'à sept notes simultanées. Le kit convertit les durées pour la région choisie. Appelle `Music.Play("theme.mid", true)` puis `Music.Update()` à chaque image. La voix 7 reste libre pour les effets. Le fichier facultatif `theme.bank.json`, placé à côté du MIDI, associe à chaque canal son WAV et sa note de référence. StudioSNES est facultatif. Les fichiers MIDI et WAV compatibles peuvent provenir de tout éditeur. [Banques MIDI et boucles WAV](docs/SDK.md#banque-dinstruments-midi)

## Choisir une cartouche

Un projet de jeu importe **SDK/SnesCS.targets**. Les propriétés **SnesCartridge**, **SnesRegion** et **SnesTitle** sélectionnent le profil, PAL ou NTSC et le titre ASCII. Le titre accepte jusqu'à 21 caractères. Le choix du profil change le placement de la ROM, l'en-tête et, selon la puce, la mémoire de cartouche. La liste des profils et les mesures réalisées se trouvent dans [la couverture matérielle](COUVERTURE.md).

Le compilateur range les ressources en banques. Un binaire individuel peut occuper jusqu'à 32 Kio. Les données audio sont transférées par blocs. Le code C# passe automatiquement aux appels longs si le programme dépasse la première banque. **SnesCode** réglé sur **MultiBanque** force ce mode. Une méthode individuelle doit tenir dans 32 Kio. Le démarrage, les routines natives proches et les graphismes de démarrage doivent tenir sous l'en-tête de la banque initiale.

### Accès expert

- `Bus.Read8(address)` et `Bus.Write8(address, value)` effectuent un accès de huit bits sur le bus 24 bits. **Registers.cs** nomme les registres de la console. **Ppu**, **Dma** et **Entrees** couvrent notamment les écritures doubles, les transferts, les tables HDMA et la lecture série. Un accès brut conserve les effets de lecture et les contraintes de timing du matériel.
- Le runtime utilise le canal DMA 0 pour l'OAM et le canal 1 pour les helpers vidéo. L'image OAM occupe $0200 à $041F en WRAM basse. Les routines bas niveau peuvent gérer leurs propres canaux et réserver leur WRAM en banque $7F. Le jeu doit coordonner l'usage des canaux s'il reprogramme le matériel.
- Les fichiers `Assembleur/*.asm` sont liés avec le C#. L'assembleur intégré connaît les 256 opcodes du 65816. Les littéraux hexadécimaux ont 2, 4 ou 6 chiffres selon leur largeur. Une méthode statique `void` sans paramètre marquée `[Routine65816("symbol")]` appelle une routine qui entre et sort avec A/X/Y sur 16 bits, DBR et page directe à zéro, et retourne par RTS.
- Les symboles `vecteur_nmi`, `vecteur_irq`, `vecteur_cop`, `vecteur_brk`, `vecteur_abort` remplacent les vecteurs natifs. Les variantes d'émulation de NMI, IRQ/BRK, COP et ABORT utilisent le suffixe `_emulation`. Les gestionnaires sauvent leurs registres, acquittent la source et reviennent par RTI. **ModesVideo** fournit des gestionnaires qui fonctionnent en présence de code C#.
- Les fichiers `Programmes/*.asm` sont assemblés séparément par Asar et liés sous le symbole portant leur nom. Utilise `norom`, `org $000000` et l'architecture voulue. Les branches relatives conviennent aux blocs relogeables. Indique une base connue pour les références internes absolues. **CartoucheSuperFX** fournit un exemple. Le pilote audio en assembleur SPC700 se trouve dans **Natif/pilote.spc**. Un projet peut le remplacer par **ProgrammeAudio.spc** dans la fenêtre $0200 à $02FF en conservant le protocole de son API.
- Les images SPC7110 acceptent un fichier **DonneesPuce.bin** à la racine du jeu pour la zone de données de la cartouche. Les données déjà compressées doivent être au format de la puce.

## Profil C# et mémoire

Le kit prend en charge les classes, les constructeurs, les champs d'instance et statiques, les propriétés simples, les tableaux à une dimension et les tableaux rectangulaires de `byte`, `ushort` et `int`, la composition, l'héritage simple et la répartition des appels virtuels dans les classes du jeu. Les tableaux vérifient les bornes. Le profil de calcul accepte les booléens et les entiers de 32 bits, les comparaisons, décalages, opérations binaires et les quatre opérations arithmétiques ordinaires. Les littéraux de chaîne résident en ROM. Les noms PNG sont résolus à la compilation. Text.Write permet aussi de placer une ligne ASCII dynamique dans une carte vidéo.

Les références et les valeurs des champs occupent quatre octets. Un tableau de `byte`, `ushort` ou `int` utilise respectivement un, deux ou quatre octets par case. Son en-tête occupe quatre octets en 1D et huit en 2D. Un octet de bourrage termine les données si leur taille est impaire. Les classes participant au dispatch virtuel utilisent un identifiant de type. Les instances sont allouées en WRAM à partir de $7E2000. Alloue au début d'une scène et réutilise les objets. *La Traversée* garde ses trois obstacles pendant toute la partie. Le test vérifie que le tas reste à 52 octets utilisés pendant 1 800 images, redémarrages compris.

La récursion, les interfaces, le ramasse-miettes, les chaînes générales, les génériques, les flottants, les exceptions et les bibliothèques générales .NET restent hors profil. Une instruction IL non reconnue dans une méthode atteignable donne un diagnostic avec la méthode, l'instruction et sa position. Une référence nulle, un indice invalide, une division impossible ou un tas épuisé déclenche l'arrêt sur fond rouge.

## Reproduire les tests

- **Tester.cmd test** recompile les deux vitesses de la démo historique dans une copie propre, exerce les objets, tableaux, méthodes virtuelles et entiers signés, puis vérifie un diagnostic de compilation.
- **Tester.cmd suite** compare les encodages des 256 opcodes à des vecteurs de référence, compile les exemples et les teste dans Mesen. Le banc couvre aussi les puces accessibles dans cette configuration.
- Pour la suite complémentaire, fixe **SNESCS_SNES9X** au chemin absolu d'un cœur Snes9x libretro 64 bits et relance **Tester.cmd suite** avec Python 64 bits dans le PATH. La série mesure aussi les échantillons PCM du jeu. Ce cœur et Python servent aux vérifications facultatives.

## Distribution

Le kit livre ses sources et les ROM. Le SDK .NET, VS Code et les émulateurs sont installés séparément. Asar **1.91**, développé par Alcaro et ses contributeurs, est livré en exécutables séparés et remplaçables pour Windows, macOS et Linux. Les sources de la même version et les textes de licence figurent dans **Outils/Asar**. L'inspection de l'exécutable Windows a trouvé **KERNEL32.dll** dans sa table d'import et aucune table d'import différé. SHA-256 de cet exécutable : `ECB04BCE4A9A5A3B4DAB4C9FAFDC7875F30763FEC15DEC640B9CAC11E11496E8`. [Version d'origine et licences d'Asar](https://github.com/RPGHacker/asar/releases/tag/v1.91)




## Licence et contributions

Le SDK, ses exemples et les fichiers créés par Animapix sont disponibles sous [Mozilla Public License 2.0](LICENSE). Asar et ses sources sont distribués avec [leurs propres notices](Outils/Asar/LICENSE).

Tu as corrigé un problème qui pourrait toucher un autre jeu ? Une petite pull request avec un exemple qui reproduit le problème suffit pour commencer la discussion. Tu peux aussi [ouvrir un ticket](https://github.com/Animapix/SnesCS/issues) si tu as identifié le problème et que tu cherches de l’aide pour le résoudre. [Comment contribuer](CONTRIBUTING.md)
