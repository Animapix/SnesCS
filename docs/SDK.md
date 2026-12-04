# Programmer avec SnesCS

Ce guide décrit les sources du SDK sur la branche `dev`. Pour suivre les exemples avec cette version, importe le fichier `SDK/SnesCS.targets` du dépôt local dans ton projet. Les types du SDK appartiennent à l’espace de noms `SuperNes`. Dans un fichier C# de ton jeu, ajoute `using SuperNes;`.

## Du projet à l’écran

Si tu préfères travailler avec un paquet local, utilise un paquet construit à partir des mêmes sources. Avec le SDK .NET 10 installé, ouvre PowerShell dans le dossier où tu ranges tes jeux. Indique le dossier contenant `SnesCS.0.3.0.nupkg`, crée un projet console, puis ajoute le paquet local.

```powershell
$paquets = 'C:\chemin\vers\SnesCS\NuGet\paquets'
dotnet new console -n MonJeu -f net10.0 --no-restore
cd MonJeu
dotnet add package SnesCS --version 0.3.0 --source "$paquets"
```

Remplace le contenu de `Program.cs` par ce premier programme, qui affiche un fond vert.

```csharp
using SuperNes;

static class Game
{
    static void Main()
    {
        SnesConsole.InitializeBlank();
        Palette.SetColor(0, 0, 31, 0);
        Video.SetBrightness(15);

        while (true)
            SnesConsole.WaitForFrame();
    }
}
```

Compile avec `dotnet build --no-restore -p:SnesRegion=PAL`, puis ouvre `bin/Debug/net10.0/MonJeu.sfc` dans Mesen.

### Déplacer un sprite

Crée un dossier `Ressources` à côté du fichier projet et copie-y le [sprite champignon](../Ressources/champignon.png). Remplace le contenu de `Program.cs` par ce code. Tu verras un seul champignon, que tu pourras déplacer à droite ou à gauche.

```csharp
using SuperNes;

static class Game
{
    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!Graphics.LoadSprite("champignon.png")) return;
        var controller = new Controller();
        int x = 64;
        Graphics.DrawSprite(0, x, 96);
        SnesConsole.WaitForFrame();
        Video.SetBrightness(15);

        while (true)
        {
            SnesConsole.WaitForFrame();
            controller.Read();
            if (controller.IsButtonDown(Button.Left) && x > 0) x--;
            if (controller.IsButtonDown(Button.Right) && x < 224) x++;
            Graphics.DrawSprite(0, x, 96);
        }
    }
}
```

Le chargement copie le dessin en mémoire vidéo une fois. Dans la boucle, le numéro `0` désigne le même sprite à chaque image. Sa position change en pixels, depuis le coin supérieur gauche. Pour un dessin de 32 pixels sur un écran large de 256 pixels, la dernière position entièrement visible est 224. Le SDK prépare les positions en mémoire et les transmet à la console au prochain `WaitForFrame()`.

## Trouver une fonction

| Je veux… | Consulter |
|---|---|
| Démarrer le jeu, lire les boutons ou détecter un appui | [SnesConsole](#snesconsole), [Controller](#controller), [Button](#button), [Input](#input) |
| Charger un PNG, placer un sprite ou régler ses attributs | [Graphics](#graphics), [Ppu](#ppu) |
| Dessiner un fond, changer une couleur ou écrire du texte | [Video](#video), [Palette](#palette), [Text](#text) |
| Tester si deux objets se touchent | [Collision](#collision) |
| Jouer un bruitage ou une musique | [Audio](#audio), [Music](#music) |
| Accéder à la mémoire, transférer des données ou utiliser une puce | [Bus](#bus), [Dma](#dma), [Sdd1](#sdd1), [Spc7110](#spc7110), [Registers](#registers) |
| Ajouter des fichiers au jeu ou appeler une routine assembleur | [Ressources](#ressources), [Attributs](#attributs) |
| Choisir une cartouche, comprendre une erreur ou les limites du C# | [Compilation](#compilation) |

Les signatures ci-dessous se lisent avec le nom de la classe devant la méthode, par exemple `Video.SetBrightness(15)`. `void` indique une action sans valeur de retour. `bool` indique un résultat vrai ou faux. Un masque rassemble plusieurs choix dans un entier, à raison d’un bit par choix.


## SnesConsole

- `void Initialize()` — À appeler une fois au démarrage. Initialise la vidéo, la mémoire des sprites et la lecture automatique des manettes, puis active l’affichage.
- `void InitializeBlank()` prépare la vidéo, les sprites et les manettes en gardant l’écran éteint. Charge tes graphismes avec `Graphics.LoadSprite`, place ton sprite avec `Graphics.DrawSprite`, puis appelle `WaitForFrame()` et `Video.SetBrightness(15)` pour révéler la scène.
- `void WaitForFrame()` — Attend le prochain intervalle de retour vertical (VBlank), la fin de la lecture des manettes et transfère la copie des sprites vers l’OAM par DMA. Appelle cette méthode une fois par tour de boucle.
- `int ReadController(int port)` — Renvoie le masque des boutons actuellement enfoncés. Port 0 pour la première manette, 1 pour la seconde. Un autre numéro déclenche l’arrêt de la ROM.
- `void SetSpritePosition(int slot, int x, int y)` — Place un sprite de la planche du jeu dans un emplacement de 0 à 127. Cette routine historique impose la tuile 4 et retourne horizontalement les emplacements impairs. Pour un PNG chargé avec LoadSprite, utilise Graphics.DrawSprite.

## Controller

Crée une instance par joueur avant la boucle de jeu. L’objet mémorise deux lectures successives pour distinguer un bouton maintenu d’un nouvel appui.

- `Controller(int port = 0)` sélectionne la première manette par défaut. Utilise `new Controller(1)` pour le deuxième joueur.
- `void Read()` prend un nouvel échantillon. Appelle cette méthode une fois par image, après `SnesConsole.WaitForFrame()`.
- `bool IsButtonDown(int button)` vaut vrai tant que le bouton est enfoncé, par exemple pour déplacer le personnage.
- `bool IsButtonPressed(int button)` vaut vrai à la première lecture où le bouton est enfoncé après avoir été relâché. Les boutons commencent relâchés. Plusieurs appels entre deux lectures donnent le même résultat.

## Button

Les constantes suivantes peuvent se combiner avec `|`. Pour tester un bouton maintenu, utilise `(pad & Button.A) != 0`. Pour détecter le premier appui, teste aussi `(previousPad & Button.A) == 0`, puis conserve `previousPad = pad` pour la prochaine image.

| Bouton | Masque hexadécimal |
|---|---|
| `Button.R` | `0x0010` |
| `Button.L` | `0x0020` |
| `Button.X` | `0x0040` |
| `Button.A` | `0x0080` |
| `Button.Start` | `0x1000` |
| `Button.Select` | `0x2000` |
| `Button.Y` | `0x4000` |
| `Button.Right` | `0x0100` |
| `Button.Left` | `0x0200` |
| `Button.Down` | `0x0400` |
| `Button.Up` | `0x0800` |
| `Button.B` | `0x8000` |

## Input

- `int ReadAutoJoypad(int index)` — Lit un des quatre résultats 16 bits de la lecture automatique (index 0 à 3). Appelle cette méthode après WaitForFrame. Le nombre de joueurs utilisables dépend des périphériques branchés.
- `void Latch()` — Envoie une impulsion sur le registre de commande pour mémoriser l’état des périphériques avant les lectures série.
- `int ReadLines(int port)` — Lit les deux bits de données du port 0 ou 1. Chaque lecture fait avancer le périphérique. Conserve les deux bits si ton protocole les utilise.
- `int ReadSerial(int port, int bitCount)` — Effectue nombreBits lectures sur la première ligne du port, en décalant le résultat vers la gauche. Pour une lecture manuelle, commence par Latch. Le résultat tient dans un int de 32 bits.
- `int DecodeMouseMotion(int dataByte)` — Décode un octet de déplacement de souris au format signe et amplitude. Le bit 7 indique le sens et les sept autres bits la distance. Renvoie un déplacement de −127 à 127.

## Graphics

- `bool LoadBackground(string fileName, int vramWordAddress, int colorIndex)` — Transfère les tuiles 4 bpp du PNG à l’adresse VRAM indiquée en mots et ses 16 couleurs à partir de indexCouleur en CGRAM. Renvoie true après le transfert, false pour un descripteur incompatible ou vide. Configure ensuite la carte et la base des tuiles du fond.
- `bool LoadSprite(string fileName)` — Charge le PNG à l’adresse VRAM 0 et sa palette à l’index CGRAM 128. Renvoie true en cas de succès, false si la ressource ne fournit pas de planche OBJ (par exemple au-delà de 128 × 128). Un second chargement réutilise ces destinations.
- `bool LoadSprite(string fileName, int frameSize)` charge une planche pendant le blanking. Passe son chemin et le côté d’une pose en pixels, par exemple `Graphics.LoadSprite("Graphics/marche.png", 32)`. Le PNG peut être horizontal ou réparti sur plusieurs lignes. Ses dimensions doivent être des multiples de la taille de pose. Une page accepte jusqu’à 16 poses de 32 × 32 ou 4 poses de 64 × 64, avec une palette commune. La méthode renvoie `false` si la taille ou la disposition demandée est incompatible.
- `int FrameCount` donne le nombre de poses de la dernière planche chargée avec succès, ou zéro pour un sprite ordinaire.
- `void DrawSpriteFrame(int slot, int x, int y, int frame, bool flipX = false, bool flipY = false)` affiche une pose, numérotée de gauche à droite puis de haut en bas à partir de zéro. Un index hors plage est ignoré. Le SDK choisit la taille de sprite d’après la taille de pose. Pour retourner le personnage, écris par exemple `Graphics.DrawSpriteFrame(0, x, y, pose, flipX: true)`.
- `void DrawSprite(int slot, int x, int y, bool flipX = false, bool flipY = false)` — Place la tuile 0 de la planche dans l’emplacement numero (0 à 127), aux coordonnées x et y en pixels. Utilise la palette OBJ 0, la priorité 3, la petite taille configurée et les symétries demandées. Pour les deux méthodes, `flipX` inverse gauche et droite, et `flipY` inverse haut et bas.

## Video

- `void SetBrightness(int level)` — Active l’affichage au niveau indiqué, de 0 (noir) à 15 (maximum). Met fin au blanking forcé.
- `void ForceBlank()` — Force le blanking. Utilise-le avant de gros transferts vidéo, puis appelle SetBrightness pour rétablir l’image.
- `void SetBg1Scroll(int x, int y)` — Règle le décalage horizontal et vertical du premier plan de fond, en pixels.
- `void LoadVram(int address, int vramWordAddress, int byteCount)` — Copie le nombre d’octets demandé depuis une adresse du bus vers motVRAM, par le canal DMA 1. Une adresse VRAM compte des mots de deux octets. Utilise une longueur positive paire pour transférer des mots complets. La source doit tenir dans la banque.
- `void LoadPalette(int address, int index, int byteCount)` — Copie le nombre d’octets demandé depuis une adresse du bus vers la CGRAM en partant de l’index de couleur indiqué (0 à 255). Compte deux octets par couleur. Utilise le canal DMA 1.

## Palette

- `void SetColor(int index, int red, int green, int blue)` — Modifie une couleur de la CGRAM à l’index 0 à 255. Chaque composante rouge, vert, bleu se donne de 0 à 31. Écris pendant le VBlank ou écran éteint. Palette.SetColor(0, 31, 0, 0) donne un fond rouge si le pixel affiche la couleur de fond.
- `void SetColorRgb8(int index, int red, int green, int blue)` accepte les couleurs d’un sélecteur RGB, avec des composantes de 0 à 255. Le SDK arrondit chaque composante au niveau SNES le plus proche. Pour l’orange `#FF8000`, écris `Palette.SetColorRgb8(0, 255, 128, 0)`.

- `Palette.SetColorHex(0, "#FF8000")` utilise directement une couleur de sélecteur au format `#RRGGBB`. Les lettres majuscules et minuscules sont acceptées. La méthode renvoie `true` si la couleur a été appliquée et `false` si le format est invalide.

## Ppu

- `void SetMode(int mode, int largeTileMask)` — Sélectionne le mode de fond de 0 à 7. grandesTuiles est un masque des couches BG1 à BG4 (bits 0 à 3) pour sélectionner leurs grandes tuiles dans les modes concernés.
- `Ppu.SetMainScreenLayers(Layer.BG1 | Layer.Sprites)` affiche le premier décor et les sprites sur l’écran principal. Combine les constantes `Layer.BG1` à `Layer.BG4` et `Layer.Sprites` avec `|`. Chaque appel remplace la sélection précédente. Utilise `Layer.None` pour masquer toutes ces couches. L’écran secondaire conserve son réglage.
- `void SetScreens(int mainScreen, int subScreen)` — Affecte les couches aux écrans principal et secondaire. Dans chaque masque, les bits 0 à 3 activent BG1 à BG4, le bit 4 active les sprites. Le masque 0x11 active BG1 et les sprites.
- `void SetTilemap(int layer, int wordAddress, int size)` — Définit la carte de la couche 0 à 3 (BG1 à BG4). adresseMot est une base VRAM alignée sur 0x400 mots. taille vaut 0 pour 32 × 32 tuiles, 1 pour 64 × 32, 2 pour 32 × 64 et 3 pour 64 × 64.
- `void SetScroll(int layer, int x, int y)` — Règle le défilement en pixels de la couche 0 à 3. La routine effectue les doubles écritures des registres horizontal et vertical.
- `void SetMode7Matrix(int a, int b, int c, int d, int centerX, int centerY)` — Écrit les quatre coefficients de la transformation Mode 7 et les deux coordonnées du centre. Les coefficients sont en virgule fixe avec 8 bits fractionnaires. Pour la matrice identité, utilise 256, 0, 0, 256.
- `void SetMosaic(int size, int layerMask)` — Applique un effet de mosaïque de taille 1 à 16 sur les couches choisies par le masque (bit 0 pour BG1). La taille 1 conserve le détail pixel par pixel.
- `void SetWindows(int left1, int right1, int left2, int right2)` — Règle les bords gauche et droit des deux fenêtres, en pixels de 0 à 255. Configure aussi les registres de sélection et les masques de fenêtre pour obtenir un effet visible.
- `void SetSprite(int slot, int x, int y, int tile, int palette, int priority, bool flipX, bool flipY, bool large)` — Écrit les attributs du slot 0 à 127 dans la copie OAM. x utilise 9 bits et y 8 bits. tuile sélectionne l’index 0 à 511, palette la palette OBJ 0 à 7 et priorite un niveau de 0 à 3. `flipX` et `flipY` retournent le dessin. `large` sélectionne la taille dans la paire définie par OBSEL. Après `InitializeBlank()`, `false` sélectionne 32 × 32 pixels et `true` sélectionne 64 × 64 pixels. Un slot hors plage est ignoré.

## Text

- `void Write(int tilemap, int column, int row, string text)` — Écrit un texte ASCII imprimable dans une carte vidéo de 32 × 32 tuiles. carte est son adresse VRAM en mots. colonne et ligne vont de 0 à 31. La tuile 0 de la police doit représenter l’espace. L’écriture s’arrête au bord droit. Une position hors carte est ignorée. Charge la police et effectue l’écriture pendant le blanking.

## Collision

- `bool RectanglesOverlap(int ax, int ay, int widthA, int heightA, int bx, int by, int widthB, int heightB)` — Renvoie true si les deux rectangles alignés sur les axes se recouvrent. Donne le coin supérieur gauche et les dimensions de chaque rectangle dans la même unité. Deux bords qui se touchent ou une dimension nulle ou négative donnent false.

## Audio

- `void Initialize()` — Installe le pilote SPC700 et initialise les registres du mixage. Appelle cette méthode une fois avant le premier accès audio.
- `void WriteRegister(int register, int value)` — Envoie au pilote le numéro d’un registre S-DSP et une valeur sur un octet. Attend l’accusé de réception du SPC700.
- `void Play(int voice, int instrument, int pitch, int volume)` — Déclenche un son sur la voix 0 à 7. instrument vaut 0 pour l’onde intégrée ou le numéro d’un WAV importé. hauteur est le pas de lecture du DSP (4096 pour la fréquence d’origine, plage 0 à 16383). Un volume de 0 à 127 est appliqué aux deux canaux. Avec une musique, réserve la voix 7 aux effets.
- `void StopVoices(int voiceMask)` — Envoie un arrêt aux voix indiquées par le masque. Par exemple, `Audio.StopVoices(1 << 7)` coupe la voix 7.

## Music

- `bool Play(string fileName, bool loop)` — Sélectionne le MIDI par son nom, arrête la séquence précédente et prépare la lecture. repeter active la boucle. Renvoie true pour une séquence reconnue et false si le descripteur est d’un autre type.
- `void Stop()` — Coupe les voix actives de la séquence et remet la lecture à l’arrêt.
- `void Update()` — Traite les notes prévues pour cette image, sur les voix 0 à 6. Appelle cette méthode une fois après chaque WaitForFrame tant que la musique doit avancer.

## Bus

- `int Read8(int address)` — Lit un octet à l’adresse 24 bits indiquée sur le bus de la console. Renvoie un entier de 0 à 255. Une lecture de registre peut acquitter un événement ou faire avancer un périphérique.
- `void Write8(int address, int value)` — Écrit l’octet bas de valeur à l’adresse 24 bits. Utilise les constantes Registers pour identifier les ports matériels.

## Dma

- `void Configure(int channel, int mode, int portB, int address, int length)` — Prépare le canal 0 à 7. mode contient les bits du registre DMAP (sens, progression et motif du transfert). portB est l’octet bas du registre de destination ou de source sur le bus B. adresse désigne l’adresse 24 bits du bus A. longueur compte des octets sur 16 bits. La valeur matérielle 0 représente 65536 octets.
- `void Transfer(int mask)` — Lance immédiatement les canaux du masque, un bit par canal. `Dma.Transfer(2)` lance le canal 1.
- `void ConfigureHdma(int channel, int mode, int portB, int table, int indirectBank)` — Prépare un canal pour un transfert par ligne. table est l’adresse 24 bits de la table HDMA. banqueIndirecte est le numéro de banque des données en mode indirect. L’adresse de table, son contenu et le mode doivent correspondre.
- `void EnableHdma(int mask)` — Écrit le masque des canaux HDMA à activer. Un masque nul les désactive tous. Coordonne les canaux avec les transferts du jeu.

## Sdd1

- `void Decompress(int source, int wramOffset, int length)` — Avec le profil SDD1, décompresse un flux depuis une adresse de ressource LoROM vers un décalage en WRAM (0 à 0x1FFFF). longueur est le nombre d’octets de sortie. Utilise le canal DMA 3 et la fenêtre C0–CF de la puce.

## Spc7110

- `void StartBlock(int directory, int index, int offset)` — Sélectionne le répertoire de données de la puce (adresse sur 24 bits), l’entrée index et la position de départ sur 16 bits. Attend que le décompresseur soit prêt. Utilise une cartouche SPC7110 ou SPC7110-RTC et des données au format de la puce.
- `int ReadByte()` — Renvoie le prochain octet du flux de décompression démarré par StartBlock.

## Registers

Chaque constante est une adresse entière en banque 00. Les noms figurent dans l’ordre des adresses. Par exemple, `Bus.Write8(Registers.TM, 0x11)` active BG1 et les sprites sur l’écran principal. Pour un registre de DMA du canal n, ajoute `n << 4` à l’adresse du canal 0. Consulte le manuel matériel pour le sens de chaque bit et les restrictions de lecture et d’écriture. [Couverture et références matérielles](../COUVERTURE.md)

| Adresses | Constantes successives de Registers |
|---|---|
| `0x2100` à `0x2104` | `INIDISP`, `OBSEL`, `OAMADDL`, `OAMADDH`, `OAMDATA` |
| `0x2105` à `0x210a` | `BGMODE`, `MOSAIC`, `BG1SC`, `BG2SC`, `BG3SC`, `BG4SC` |
| `0x210b` à `0x2110` | `BG12NBA`, `BG34NBA`, `BG1HOFS`, `BG1VOFS`, `BG2HOFS`, `BG2VOFS` |
| `0x2111` à `0x2114` | `BG3HOFS`, `BG3VOFS`, `BG4HOFS`, `BG4VOFS` |
| `0x2115` à `0x2119` | `VMAIN`, `VMADDL`, `VMADDH`, `VMDATAL`, `VMDATAH` |
| `0x211a` à `0x2120` | `M7SEL`, `M7A`, `M7B`, `M7C`, `M7D`, `M7X`, `M7Y` |
| `0x2121` à `0x2125` | `CGADD`, `CGDATA`, `W12SEL`, `W34SEL`, `WOBJSEL` |
| `0x2126` à `0x212b` | `WH0`, `WH1`, `WH2`, `WH3`, `WBGLOG`, `WOBJLOG` |
| `0x212c` à `0x2133` | `TM`, `TS`, `TMW`, `TSW`, `CGWSEL`, `CGADSUB`, `COLDATA`, `SETINI` |
| `0x2134` à `0x213a` | `MPYL`, `MPYM`, `MPYH`, `SLHV`, `RDOAM`, `RDVRAML`, `RDVRAMH` |
| `0x213b` à `0x213f` | `RDCGRAM`, `OPHCT`, `OPVCT`, `STAT77`, `STAT78` |
| `0x2140` à `0x2143` | `APUIO0`, `APUIO1`, `APUIO2`, `APUIO3` |
| `0x2180` à `0x2183` | `WMDATA`, `WMADDL`, `WMADDM`, `WMADDH` |
| `0x4016` à `0x4017` | `JOYSER0`, `JOYSER1` |
| `0x4200` à `0x4201` | `NMITIMEN`, `WRIO` |
| `0x4202` à `0x4206` | `WRMPYA`, `WRMPYB`, `WRDIVL`, `WRDIVH`, `WRDIVB` |
| `0x4207` à `0x420d` | `HTIMEL`, `HTIMEH`, `VTIMEL`, `VTIMEH`, `MDMAEN`, `HDMAEN`, `MEMSEL` |
| `0x4210` à `0x4215` | `RDNMI`, `TIMEUP`, `HVBJOY`, `RDIO`, `RDDIVL`, `RDDIVH` |
| `0x4216` à `0x421b` | `RDMPYL`, `RDMPYH`, `JOY1L`, `JOY1H`, `JOY2L`, `JOY2H` |
| `0x421c` à `0x421f` | `JOY3L`, `JOY3H`, `JOY4L`, `JOY4H` |
| `0x4300` à `0x4304` | `DMAP0`, `BBAD0`, `A1T0L`, `A1T0H`, `A1B0` |
| `0x4305` à `0x430a` | `DAS0L`, `DAS0H`, `DASB0`, `A2A0L`, `A2A0H`, `NTRL0` |

## Ressources

Le compilateur prépare les ressources pendant `dotnet build`. Utilise le nom du fichier avec son extension dans ton code, par exemple `"champignon.png"`. Pour un PNG rangé dans un dossier de ton choix, passe son chemin depuis le projet, par exemple `Graphics.LoadSprite("Graphics/Personnages/champignon.png")`. Deux dossiers peuvent ainsi contenir des sprites du même nom. Les PNG placés directement dans `Ressources` ou à la racine restent accessibles par leur nom seul.

| Fichier du projet | Préparation et utilisation |
|---|---|
| `Ressources/champignon.png` | PNG non entrelacé, RGB/RGBA 8 bits ou indexé. Largeur et hauteur multiples de 8, au plus 65 536 pixels. Utilise une transparence binaire et jusqu’à 15 couleurs opaques après conversion en couleur 15 bits. Un PNG à la racine du jeu est aussi accepté. |
| `Ressources/titre.txt` | Jusqu’à 32 lignes de 32 caractères ASCII imprimables. Produit `titre.map`, une carte de 2 048 octets. Charge séparément les tuiles de la police, dans l’ordre ASCII à partir de l’espace, et configure la couche de fond pour afficher la carte. |
| `Ressources/niveau.bin` | Données brutes de 1 à 32 768 octets. Obtiens leur adresse avec `[RomResource("niveau.bin")]` et lis-les avec `Bus.Read8`, ou transfère-les par DMA. |
| `Audio/impact.wav` | WAV PCM mono 16 bits à 32 000 Hz. Le compilateur encode les échantillons en BRR. Les WAV sont numérotés à partir de 1 dans l’ordre ordinal des noms. L’instrument 0 est réservé à l’onde intégrée. L’ensemble doit tenir en RAM audio. |
| `Audio/theme.mid` | MIDI 0 ou 1 en ticks par noire. Exporte les notes et le tempo avec le programme 0, au plus sept notes simultanées et des fins de notes explicites. Le compilateur convertit les durées pour la région choisie. |

Pour afficher une carte, choisis trois emplacements compatibles entre eux : la base des tuiles en VRAM, la base de la carte en VRAM et le début de la palette en CGRAM. Le jeu **La Traversée** fournit une configuration complète. Il charge la police, active BG1 et les sprites, copie la carte de titre puis écrit une ligne de texte. [Code et ressources de La Traversée](../Exemples/LaTraversee)

Pour ajouter du son, appelle `Audio.Initialize()` après le démarrage. Lance ensuite `Music.Play("theme.mid", true)` une fois au début de la scène, puis `Music.Update()` à chaque image. Avec un unique WAV nommé `impact.wav`, appelle `Audio.Play(7, 1, 4096, 80)` au moment de la collision.

## Attributs

Ces deux attributs décrivent une méthode au compilateur de ROM. Leur argument est un littéral de chaîne.

| Déclaration | Effet dans la ROM |
|---|---|
| `[RomResource(string fileName)]` sur une méthode `static int` sans paramètre | Un appel fournit l’adresse de la ressource sur le bus. Le nom est accessible dans la propriété en lecture seule `FileName` de `RomResourceAttribute`. |
| `[Routine65816(string symbol)]` sur une méthode `static void` sans paramètre | Un appel exécute la routine assembleur portant ce symbole. La propriété en lecture seule `Symbol` appartient à `Routine65816Attribute`. |

Par exemple, dans la classe du jeu, déclare la méthode suivante pour accéder à la carte produite depuis `Ressources/titre.txt`.

```csharp
[RomResource("titre.map")]
static int TitleAddress() => 0;
```

Pendant le blanking, `Video.LoadVram(TitleAddress(), 0x4000, 2048)` place la carte au mot VRAM 0x4000. Les adresses de ressources PNG générées portent aussi les suffixes `.tiles` (tuiles) et `.pal` (palette).

Les fichiers `Assembleur/*.asm` sont liés au code 65816. Une routine appelée par attribut entre et sort avec A, X et Y sur 16 bits, DBR et page directe à zéro, et retourne par RTS. Un gestionnaire d’interruption doit préserver les registres et retourner par RTI. Les programmes destinés à un autre processeur vont sous `Programmes/*.asm` et sont assemblés séparément avec Asar. [Interruptions et modes vidéo](../Exemples/ModesVideo) · [Programme pour le Super FX](../Exemples/CartoucheSuperFX)

## Compilation

Dans le fichier `.csproj` du jeu, les propriétés suivantes vont dans `<PropertyGroup>`. Le paquet NuGet ajoute lui-même la cible qui génère la ROM après la compilation C#.

| Propriété | Valeur par défaut | Utilisation |
|---|---|---|
| `SnesTitle` | `SNESCS` | Titre ASCII dans l’en-tête, jusqu’à 21 caractères. Le nom du fichier de sortie suit le nom de l’assembly du projet. |
| `SnesRegion` | `NTSC` | Choisis `PAL` ou `NTSC`. Un déplacement exprimé en pixels par image dépend de la cadence de la console. |
| `SnesCartridge` | `Standard` | Choisit le profil de cartouche. La liste présente les cartes mémoire, les coprocesseurs et les opérations effectivement testées pour chacun. [Profils et couverture matérielle](../COUVERTURE.md) |
| `SnesCode` | Sélection automatique | `MultiBanque` force le placement du code sur plusieurs banques. Une méthode individuelle doit tenir dans 32 Kio. |

### Carte à tuiles carrées

Décris le niveau dans ton jeu avec un tableau C# et un PNG. Chaque nombre sélectionne un dessin du PNG, de gauche à droite puis de haut en bas. Le premier dessin porte le numéro 1. La valeur 0 laisse la case vide.

```csharp
SnesConsole.InitializeBlank();
var map = new Tilemap(16);
if (!map.Load("Graphics/forest_tiles16.png", 2)) return;

byte[,] level = { { 1, 2, 3 }, { 0, 1, 0 } };
map.Draw(level);
Ppu.SetMainScreenLayers(Layer.BG1);
Video.SetBrightness(15);
```

Le constructeur choisit la taille matérielle des tuiles de BG1 en mode 1. Le second argument de `Load` réserve de 1 à 16 écrans de 256 pixels de large. La largeur et la hauteur du PNG doivent être multiples de la taille choisie. `Load` renvoie `false` pour une taille de 32 pixels ou une planche incompatible.

| Taille | Cases dans un écran de 256 pixels de large | Dimensions d’une page matérielle de 32 × 32 entrées | Capacité de la planche dans le SDK |
|---|---:|---|---:|
| 8 × 8 pixels | 32 | 256 × 256 pixels | 416 dessins |
| 16 × 16 pixels | 16 | 512 × 512 pixels | 96 dessins |

Dans les deux cas, une case occupe deux octets dans la carte en VRAM. `Draw(byte[,])` efface les pages réservées à BG1 puis dessine le tableau. Un identifiant stocké dans un `byte` va de 0 à 255. `SetTile` accepte aussi les identifiants supérieurs disponibles sur une planche 8 × 8.

**Modifier une case.** Le tableau utilise l’ordre `[ligne, colonne]`. La méthode de dessin utilise l’ordre `(colonne, ligne, dessin)`. Pour retirer la tuile de la colonne 2, ligne 0, mets à jour le niveau et le décor pendant le retour vertical.

```csharp
SnesConsole.WaitForFrame();
level[0, 2] = 0;
map.SetTile(2, 0, 0);
```

**Déplacer la caméra.** `map.SetCamera(x)` prend une position horizontale en pixels. `map.ShowPage(1)` affiche le deuxième écran de 256 pixels. Appelle ces méthodes pendant le retour vertical. Les instances de `Tilemap` partagent BG1 et la même zone vidéo.

**Afficher du texte.** Pendant que l’écran est éteint, `map.LoadFont("Graphics/letters.png")` charge un PNG de 96 caractères ASCII de 8 × 8 pixels, dont le premier est un espace transparent. Vérifie sa valeur de retour. `map.WriteText(colonne, ligne, "BRAVO")` utilise une grille de caractères de 8 pixels et s’arrête au bord droit de l’écran de 256 pixels concerné. En mode 16 × 16, la police utilise BG2 et suit la caméra. Active alors `Layer.BG1 | Layer.BG2`, avec `Layer.Sprites` si nécessaire. Avec cette police, la place disponible permet dix écrans en 16 × 16.

### Tableaux modifiables en RAM

Utilise `byte` pour des valeurs de 0 à 255, `ushort` pour 0 à 65 535 et `int` pour les entiers signés de 32 bits. Le type choisi détermine directement la place de chaque case en RAM. La seconde dimension correspond ici aux colonnes du niveau.

```csharp
byte[,] tiles = { { 1, 1, 1 }, { 1, 2, 0 } };
ushort[] scores = new ushort[2];
int[,] positions = new int[4, 2];

tiles[1, 1] = 0;
scores[0] += 100;
positions[0, 1] = -12;
```

Les indices commencent à zéro. `tiles.GetLength(0)` donne le nombre de lignes, `tiles.GetLength(1)` le nombre de colonnes et `tiles.Length` le nombre total de cases. Les nouvelles cases valent zéro sauf si tu fournis des valeurs initiales. Une écriture change la RAM du jeu. L’affichage du décor se met à jour séparément.

Un tableau `new byte[14, 96]` occupe 1 352 octets, dont huit pour ses dimensions et ses métadonnées. Alloue-le une fois, puis réutilise-le dans la boucle du jeu. Les tableaux partagent le tas de la banque WRAM `$7E` avec les objets du jeu. Un indice hors limites ou une allocation trop grande déclenche l’arrêt de sécurité du runtime.

**Quel C# écrire ?** Utilise les entiers de 32 bits, les booléens, les conditions, les boucles, les classes, les champs, les constructeurs et les tableaux à une dimension et les tableaux rectangulaires de `byte`, `ushort` et `int`. Le profil prend aussi en charge l’héritage simple et les méthodes virtuelles des classes du jeu. Alloue les objets au début d’une scène et réutilise-les. Le tas en WRAM fonctionne sans ramasse-miettes. Les flottants, génériques, interfaces, exceptions, appels récursifs, manipulations générales de chaînes et bibliothèques .NET ordinaires sont hors profil. [Profil C# et mémoire](../README.md#profil-c-et-mémoire)

**Quelle mémoire utiliser ?** La copie OAM du SDK occupe 0x0200 à 0x041F en WRAM basse. Le tas démarre à 0x7E2000. Le canal DMA 0 sert à l’OAM, le canal 1 aux transferts vidéo du SDK et le canal 3 à la routine S-DD1. Si tu ajoutes du HDMA, choisis ses canaux en tenant compte de ces usages.

**Comment trouver l’origine d’une erreur ?**

| Symptôme | Vérification |
|---|---|
| `dotnet build` signale `SNES001` | Lis le texte après le code. Pour une ressource, vérifie le nom, l’extension et le format du fichier indiqué. Pour une instruction C# hors profil, repère la méthode nommée dans le diagnostic. |
| L’écran affiche le fond mais le champignon est invisible | Avec le PNG du modèle, charge `"champignon.png"` pendant le blanking, vérifie le retour de `LoadSprite`, puis utilise `Graphics.DrawSprite` dans la boucle. Un projet créé avec un ancien modèle garde sa copie de `Player.cs`. |
| L’écran devient rouge pendant le jeu | Vérifie les indices de tableaux, les références nulles, les divisions et les allocations répétées. Le runtime signale ainsi un arrêt. |
| Une modification semble sans effet | Recompile avec `dotnet build` et recharge le fichier `.sfc` du bon projet et de la bonne configuration dans Mesen. |

Pour explorer les puces de cartouche, commence par les exemples exécutables. La sélection du profil configure la cartouche. Chaque puce conserve son propre protocole. Les résultats publiés concernent l’émulation et précisent les essais restant à faire sur console physique. [Banc de cartouches](../Exemples/BancCartouches) · [SA-1](../Exemples/CartoucheSA1) · [Couverture par puce](../COUVERTURE.md)

### Importer un calque LDtk

Dans le projet du jeu, place le fichier LDtk et le PNG de son tileset. Le compilateur retrouve le PNG grâce au lien enregistré dans LDtk. Une sauvegarde dans LDtk suivie d’une compilation suffit pour mettre à jour la ROM.

```csharp
SnesConsole.InitializeBlank();
var terrain = new LdtkLayer("Levels/MushroomQuest.ldtk#Level_0/Terrain");
if (!terrain.Draw()) return; // Call during forced blank.
Ppu.SetMainScreenLayers(Layer.BG1);
Video.SetBrightness(15);
while (true) SnesConsole.WaitForFrame();
```

Dans LDtk, enregistre le projet après avoir peint tes tuiles. Dans Mushroom Quest, F5 recompile la ROM et ouvre Mesen. Si la compilation signale une case en erreur, les coordonnées du diagnostic sont en pixels depuis le coin supérieur gauche du calque.

Après le signe `#`, indique les identifiants du niveau et du calque en respectant les majuscules. Le SDK conserve une case par octet en ROM. `GetTile` renvoie zéro pour une case vide ou hors limites, et 1 pour la première tuile du PNG. Le jeu choisit quels identifiants déclenchent une collision. Pour faire défiler le décor, utilise `terrain.Map.SetCamera(x)`.

Cette première version importe un calque **Tiles** peint à la main dans un niveau inclus dans le fichier projet. Elle accepte une grille de 8 ou 16 pixels, un atlas PNG sans marge ni espacement et un décor horizontal de 4096 × 256 pixels maximum, dans les limites de la classe Tilemap. Utilise des tuiles opaques, alignées, sans retournement. Si deux tuiles occupent une case, la tuile du dessus doit masquer tous les pixels visibles de celle du dessous. Les auto-layers et les collisions IntGrid sont hors du périmètre de cette version.

### Marquer les tuiles dans LDtk

1. Dans **Project Enums**, crée une énumération locale, par exemple `TerrainTag`, et ajoute les valeurs dont le jeu a besoin, comme `Solid`, `PassThrough` ou `Spikes`.
2. Dans **Project Tilesets**, sélectionne le tileset, puis choisis `TerrainTag` dans **Enum for tile marking**.
3. Sélectionne une valeur et clique sur les tuiles qui doivent la porter. Chaque occurrence de ces tuiles dans le niveau hérite du tag. Une tuile peut en porter plusieurs, par exemple `Solid` et `Spikes`.
4. Enregistre le projet LDtk et recompile le jeu.

En C#, interroge le calque avec `HasTag(row, column, tag)`. Les indices commencent à zéro et désignent une ligne puis une colonne de **tuiles**. Le nom du tag respecte les majuscules. La méthode renvoie `false` pour une case vide, une position hors limites ou un tag inconnu. Les associations sont stockées en ROM par tuile du tileset.

#### Exemple de plateforme traversable

Le jeu peut réserver `Solid` aux blocs pleins et attribuer uniquement `PassThrough` aux plateformes que le personnage peut traverser en sautant. Dans la routine de déplacement, une fois la case cible identifiée, les tests peuvent s’écrire ainsi :

```csharp
bool solid = terrain.HasTag(row, column, "Solid");
bool blocksSideOrCeiling = solid;
bool supportsLanding = solid || terrain.HasTag(row, column, "PassThrough");
```

Utilise `blocksSideOrCeiling` pour arrêter le personnage contre un mur ou un plafond. Utilise `supportsLanding` à la descente, quand les pieds franchissent le bord supérieur de la case. Cette condition laisse le personnage monter à travers une plateforme puis atterrir dessus. Le SDK fournit les tags et le jeu applique les règles de mouvement.

### Placer des entités dans LDtk

Crée un calque de type **Entities**, définis une entité dans **Project Entities**, puis place-la dans le niveau. Pour le départ de Mushroom Quest, utilise le nom exact `PlayerStart`, un pivot en haut à gauche et une taille de 32 × 32 pixels pour représenter le champignon. Place une seule instance au-dessus du sol. Enregistre le projet et recompile.

```csharp
var entities = new LdtkEntities("Levels/MushroomQuest.ldtk#Level_0");
var start = entities.Get("PlayerStart");
if (start == null) return;
int x = start.X;
int y = start.Y;
int speed = start.GetInt("Speed", 3);
int frame = start.GetInt("Frame", 0);
```

Ajoute les champs personnalisés dans la définition LDtk puis règle leurs valeurs sur chaque instance. Les méthodes ci-dessous lisent les champs par nom. Pour les entiers, booléens et textes, le paramètre facultatif `fallback` fournit la valeur à utiliser si le champ manque, est nul ou a un autre type. Les noms respectent la casse. `Get` renvoie `null` si l’entité manque. Conserve cet objet pour le réutiliser.

Le compilateur rassemble les placements des calques Entities du niveau dans la ROM. Les coordonnées désignent le pivot en pixels depuis l’origine du niveau, décalage du calque inclus. Le jeu choisit quel sprite afficher et quel comportement lui donner. Au chargement du niveau, utilise `Get("PlayerStart")` pour la première instance et `GetAll("Coin")` pour toutes les pièces. Le tableau suit l’ordre des placements importés et reste vide si aucune pièce ne correspond. Conserve-le pour la boucle de jeu, car chaque appel alloue un nouveau tableau en RAM.

```csharp
var coins = entities.GetAll("Coin");
foreach (var coin in coins)
{
    // coin.X et coin.Y donnent la position de cette pièce dans le niveau.
}
```

Pour des objets à ramasser, crée aussi un tableau `var collected = new bool[coins.Length];` au chargement du niveau. Chaque indice correspond à une pièce. Quand le joueur touche la pièce `i`, passe `collected[i]` à `true` et masque son sprite. Les autres pièces conservent leur état.

`GetAll()` récupère les placements de tous les types. Pour parcourir les données en ROM sans créer de tableau, utilise `Find("Coin", startIndex)` avec `GetX(index)` et `GetY(index)`.

#### Lire les champs personnalisés

| Type dans LDtk | Lecture depuis une entité | Résultat |
|---|---|---|
| Integer, Boolean | `GetInt("Life")`, `GetBool("Active")` | Entier signé sur 32 bits ou booléen |
| Float | `GetFixed16("Speed")`, `GetFloatBits("Speed")` | Entier en virgule fixe Q16.16 ou bits IEEE 754 simple précision |
| String, Multilines | `GetString("Message")` | Texte UTF-8 avec les retours à la ligne enregistrés |
| Color | `GetColor("Tint")` | Entier RVB au format `0xRRGGBB` |
| Enum | `GetEnum("Behavior")` | Identifiant de la valeur, comparable à une chaîne comme `"Patrol"` |
| File path | `GetFilePath("Image")` | Chemin tel que sauvegardé par LDtk. Le champ seul ne charge aucune ressource |
| Point | `GetPoint("Goal")` | Objet avec `X` et `Y` en cases de grille |
| Tile | `GetTile("Icon")` | `TilesetUid`, `X`, `Y`, `Width`, `Height`. Le rectangle est en pixels dans le tileset |
| Entity ref | `GetEntityRef("Target")` | Identifiants `EntityIid`, `LayerIid`, `LevelIid`, `WorldIid`. Passe la référence à `entities.Resolve(reference)` sur la collection du niveau cible pour obtenir l’objet |

Pour un champ **Array**, `GetArrayLength` donne le nombre de cases, y compris les éléments nuls. Utilise le même accesseur avec un index à partir de zéro :

```csharp
int count = enemy.GetArrayLength("Frames");
if (count > 0)
{
    int firstFrame = enemy.GetInt("Frames", index: 0);
}
```

Un point, une tuile ou une référence absente renvoie `null`. Lis ces objets lors de l’initialisation et conserve-les si tu les utilises à chaque image. La police du SDK affiche les glyphes ASCII imprimables. Pour un texte UTF-8 multiligne, le jeu gère les lignes et les glyphes de sa police.

Pour une vitesse de 1,5 pixel par image, `GetFixed16` donne 98304. Ajoute cette vitesse à une position en Q16.16 puis utilise `position >> 16` pour dessiner en pixels. Si la valeur dépasse l’intervalle du Q16.16 signé, cette méthode renvoie le paramètre `fallback`. `GetFloatBits` permet aussi de récupérer la représentation simple précision.
