# Référence technique du SDK SnesCS

Les types publics appartiennent à l’espace de noms `SuperNes`. Les coordonnées et tailles sont indiquées en pixels sauf mention contraire. Les adresses de VRAM sont exprimées en mots de 16 bits.

## Index

| Domaine | Types et rubriques |
|---|---|
| Initialisation et entrées | [SnesConsole](#snesconsole), [Controller](#controller), [InputActions](#inputactions), [Button](#button), [Input](#input), [SnesMouse](#snesmouse) |
| Vidéo | [Graphics](#graphics), [Video](#video), [Palette](#palette), [Ppu](#ppu), [Text](#text), [Tilemap](#tilemap), [EditableTilemap](#editabletilemap) |
| Import LDtk | [Format](#import-ldtk), [LdtkBackground](#ldtkbackground), [LdtkIntGrid](#ldtkintgrid), [LdtkLayer](#ldtklayer), [LdtkEntities](#ldtkentities), [LdtkEntity](#ldtkentity) |
| Géométrie et sélection spatiale | [Camera2D](#camera2d), [Subpixel](#subpixel), [Collision](#collision), [CollisionGrid](#collisiongrid), [CollisionGroup](#collisiongroup), [ActiveArea](#activearea) |
| Gestion des emplacements | [IndexPool](#indexpool) |
| Tirages pseudo-aléatoires | [GameRandom](#gamerandom) |
| Cadence | [FrameCadence](#framecadence) |
| Audio | [Audio](#audio), [Music](#music) |
| Matériel | [Bus](#bus), [Dma](#dma), [Sdd1](#sdd1), [Spc7110](#spc7110), [Registers](#registers) |
| Compilation et exécution | [Ressources](#ressources), [Attributs](#attributs), [Compilation](#compilation), [Mémoire](#mémoire) |

## SnesConsole

- `void Initialize()` — À appeler une fois au démarrage. Initialise la vidéo, la mémoire des sprites et la lecture automatique des manettes, puis active l’affichage.
- `void InitializeBlank()` prépare la vidéo, les sprites et les manettes en gardant l’écran éteint.
- `void WaitForFrame()` — Attend le prochain intervalle de retour vertical (VBlank), la fin de la lecture des manettes et transfère la copie des sprites vers l’OAM par DMA. Appelle cette méthode une fois par tour de boucle.
- `int ReadController(int port)` — Renvoie le masque des boutons actuellement enfoncés. Port 0 pour la première manette, 1 pour la seconde. Un autre numéro déclenche l’arrêt de la ROM.
- `void SetSpritePosition(int slot, int x, int y)` — Place un sprite de la planche du jeu dans un emplacement de 0 à 127. Cette routine historique impose la tuile 4 et retourne horizontalement les emplacements impairs. Pour un PNG chargé avec LoadSprite, utilise Graphics.DrawSprite.

### Budget d’une image PAL

À 50 images par seconde, la boucle dispose d’environ 20 ms entre deux retours verticaux. Appeler `WaitForFrame()` une fois par tour synchronise le jeu avec la vidéo. Si la boucle arrive après le retour vertical suivant, la console peut afficher une seconde fois la même image.

Charge les graphismes pendant le noir initial. Pour animer un sprite déjà chargé avec `Graphics.LoadSheet`, change son numéro d’image avec `SpriteImage.Draw`. La planche reste en VRAM. Pendant le jeu, réserve le début du VBlank aux opérations qui accèdent à la VRAM, comme `Tilemap.SetTile`. La logique de déplacement et les lectures du terrain en ROM peuvent se poursuivre pendant l’affichage.

`ActiveArea` permet de limiter les mises à jour aux objets qui intersectent une fenêtre. Enregistre une fois les objets fixes et appelle `Set` lorsqu’un rectangle mobile change. Pour évaluer la marge restante, mesure la durée du tour le plus chargé, en incluant les événements musicaux et les changements de décor qui peuvent tomber sur la même image.

## Controller

Chaque instance correspond à un port et mémorise deux lectures successives pour distinguer un bouton maintenu d’un nouvel appui.

- `Controller(int port = 0)` sélectionne la première manette par défaut. Le port 1 désigne la seconde manette.
- `void Read()` prend un nouvel échantillon. Appelle cette méthode une fois par image, après `SnesConsole.WaitForFrame()`.
- `bool IsButtonDown(int button)` vaut vrai tant que le bouton est enfoncé.
- `bool IsButtonPressed(int button)` vaut vrai à la première lecture où le bouton est enfoncé après avoir été relâché. Les boutons commencent relâchés. Plusieurs appels entre deux lectures donnent le même résultat.
- `bool IsButtonRepeated(int button, int delay = 15, int interval = 4)` vaut vrai au premier appui, puis après `delay` lectures supplémentaires, et ensuite toutes les `interval` lectures tant que le bouton reste enfoncé. Avec les valeurs par défaut, en comptant le premier appui comme image 0, les réponses positives arrivent aux images 0, 15, 19, 23… Relâcher puis appuyer déclenche immédiatement une nouvelle séquence.
- Fournis une seule constante `Button` et deux durées strictement positives. Un masque vide, combiné ou invalide, ou une durée inférieure à 1, renvoie `false`. Chaque bouton et chaque manette ont leur propre date d’appui. Les consultations sont indépendantes et peuvent utiliser des délais différents. Une consultation omise ne décale pas la séquence.
- `Read()` échantillonne le port une fois. Les trois méthodes de consultation utilisent cet échantillon. Si la ROM utilise la répétition, chaque manette réserve son tableau de suivi (56 octets) à son premier appui échantillonné et le réutilise ensuite. Chaque instance de `Controller` comporte un champ de référence supplémentaire de 4 octets. Dans une ROM qui utilise uniquement les lectures classiques, le compilateur conserve la routine d’échantillonnage seule.

## InputActions

Une table associe les actions définies par le jeu à une instance de `Controller`. Donne à chaque action un identifiant entier entre 0 et `count - 1`. Une constante C# permet de nommer cet identifiant. Appelle `controller.Read()` une fois par image avant les consultations, même si plusieurs tables partagent la manette.

| Méthode | Comportement |
|---|---|
| `InputActions(Controller controller, int count)` | Crée une table de taille fixe. Toutes les actions sont initialement libres. Une taille nulle ou négative crée une table vide. |
| `bool Bind(int action, int button)` | Affecte un bouton à l’action. La valeur 0 supprime l’affectation. Renvoie `false` pour un identifiant hors limites ou un masque de bouton invalide et conserve alors l’affectation précédente. |
| `bool IsDown(int action)` | Indique si le bouton associé est maintenu. |
| `bool IsPressed(int action)` | Indique si le bouton associé vient d’être enfoncé. Plusieurs consultations donnent le même résultat jusqu’au prochain `Read()`. |
| `bool IsRepeated(int action, int delay = 15, int interval = 4)` | Applique les délais de [Controller](#controller) au bouton associé. |

Les trois consultations renvoient `false` pour une action libre ou hors limites. Une affectation prend effet immédiatement et utilise l’historique du bouton physique. Associer une action à un bouton déjà maintenu depuis plusieurs images donne donc `IsDown == true` et `IsPressed == false`. La répétition garde également la date de l’appui physique.

Plusieurs actions peuvent partager le même bouton. Pour exiger deux boutons simultanément, consulte les deux actions avec `&&`. Deux manettes peuvent utiliser des affectations différentes.

La table réserve **12 octets fixes et 2 octets par action** sur le tas WRAM à la construction, en plus de la manette. Les réaffectations et les consultations réutilisent cette mémoire. Chaque consultation accède directement à l’entrée de l’action et réutilise l’échantillon de la manette.

En ROM PAL Standard, dans Mesen, un test conditionnel sur une action constante a coûté 272 cycles d’horloge maître de plus que le même test sur le bouton physique (environ 0,013 ms pour `IsPressed` et `IsDown`). Le compilateur lit l’affectation en WRAM à chaque appel, y compris si le code utilise une constante pour l’identifiant. Pour `IsRepeated`, le surcoût mesuré au premier appui est de 694 cycles (environ 0,033 ms). Ces mesures concernent une action liée, un bouton enfoncé et une branche prise dans le code C#.

## SnesMouse

`new SnesMouse(int port = 0)` sélectionne le port physique 0 ou 1. Appelle `Read()` une fois par image, juste après `SnesConsole.WaitForFrame()`, avant toute lecture série ou impulsion `Input.Latch()`. Le SDK utilise l’en-tête lu automatiquement et poursuit la lecture des 16 bits de déplacement sur le même port.

- `IsConnected` indique si le dernier échantillon porte la signature de la souris. Un port invalide ou un échantillon sans signature donne des déplacements et des boutons à zéro.
- `DeltaX` et `DeltaY` sont des déplacements relatifs de −127 à 127. Les valeurs positives vont vers la droite et le bas.
- `LeftDown` et `RightDown` suivent les boutons maintenus. `LeftPressed` et `RightPressed` signalent un nouvel appui sur le dernier échantillon.

Dans Mesen, sélectionne **SNES Mouse** sur le port 1 pour tester le port SDK 0, ou sur le port 2 pour tester le port SDK 1. La souris du PC fournit les déplacements et les clics. Les propriétés peuvent être consultées plusieurs fois entre deux appels à `Read()` et renvoient le même échantillon.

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

- `bool CullSprite(int slot, int x, int y, int width, int height)` — Teste le rectangle en coordonnées écran, pour une fenêtre de 256 × 224 pixels. Si le rectangle est entièrement hors écran ou a une dimension nulle ou négative, masque le slot et renvoie `true`. Sinon renvoie `false` et laisse le dessin à l’appelant. Passer les coordonnées après soustraction de la caméra et les dimensions en pixels du sprite affiché. Un sprite partiellement visible reste dessinable, y compris avec une coordonnée négative. Pour le faire réapparaître, redessiner le même slot lorsque la méthode renvoie `false`.
- `void HideSprite(int slot)` — Masque le slot 0 à 127 dans la copie de l’OAM en RAM, transmise au prochain `WaitForFrame()`. Un dessin ultérieur peut réutiliser ce slot. Les appels répétés sur un slot déjà masqué évitent les écritures redondantes. Les numéros de slot hors plage sont ignorés.

### Décors et parallaxe

- `bool LoadBackground(string fileName, int vramWordAddress, int colorIndex)` — Transfère les tuiles 4 bpp du PNG à l’adresse VRAM indiquée en mots et ses 16 couleurs à partir de indexCouleur en CGRAM. Renvoie true après le transfert, false pour un descripteur incompatible ou vide. Configure ensuite la carte et la base des tuiles du fond.
- `BackgroundLayer Graphics.LoadBackdrop(string fileName, int layer, int top = 0)` charge pendant le blanking forcé une bande PNG répétée horizontalement. Utiliser le mode 1 avec des tuiles de 8 × 8 sur le plan choisi. Charger le terrain BG1 avant les décors et activer les plans voulus avec `Ppu.SetMainScreenLayers`. Un nouveau chargement sur le même plan remplace son contenu.
- `layer` accepte `Layer.BG2` (15 couleurs opaques et transparence, 4 bits par pixel) ou `Layer.BG3` (3 couleurs opaques et transparence, 2 bits par pixel). Largeurs acceptées en pixels : 8, 16, 32, 64, 128 ou 256. La hauteur est un multiple de 8, au maximum 256. Le bord supérieur `top` se règle au pixel près entre 0 et `256 - hauteur`. Le reste du plan est transparent.
- Le compilateur prépare les tuiles et la carte pour un transfert DMA au chargement. Chaque plan peut contenir 255 motifs distincts de 8 × 8 en plus du motif transparent. La méthode renvoie `null` pour un plan ou un visuel incompatible, une position invalide ou un conflit avec le terrain ou la police du SDK.
- Pour les transferts manuels, les adresses VRAM sont en mots. BG2 réserve ses motifs à partir de `$6000`, sa carte à `$7C00` et les couleurs CGRAM 33 à 47. BG3 utilise `$7000`, `$7800` et les couleurs 9 à 11. Le plan BG1 du SDK utilise la base de motifs `$2000`. Recharger les décors après un nouveau terrain.
- `void BackgroundLayer.SetScrollX(int pixels)` met à jour le défilement horizontal pendant le blanking vertical. Une valeur positive déplace le décor vers la gauche. L’appel écrit le registre de défilement du plan et conserve sa position verticale.

Pour régler la parallaxe, conserver la référence renvoyée par `LoadBackdrop`. Après `SnesConsole.WaitForFrame()`, passer à `SetScrollX` la position absolue du plan en pixels. Si `cameraX` est la position horizontale de la caméra dans le niveau, `plan.SetScrollX(cameraX / 2)` déplace le décor d’un pixel pour deux pixels de caméra. Avec `cameraX / 4`, le décor se déplace d’un pixel pour quatre. La mise à jour du défilement ne retransfère ni les tuiles ni leur palette.

### Chargement et dessin des sprites

Pour un PNG 4 bpp charg� directement, le diagnostic de palette indique le fichier, le pixel source et la tuile 8 � 8 qui introduit la seizi�me couleur opaque apr�s conversion en couleurs SNES. La limite de 15 couleurs opaques porte sur l�image enti�re. Pour une composition LDtk sur BG1, le contr�le porte sur les pixels visibles de chaque case 8 � 8 apr�s superposition. Le diagnostic indique le niveau, la case, sa position en pixels et les calques visibles dans cette case avec leur tileset. Les coordonn�es commencent � z�ro.

- `SpriteImage? Graphics.LoadImage(string fileName)` charge un PNG carré pendant le blanking forcé. L’image occupe un seul sprite matériel.
- `SpriteImage? Graphics.LoadSheet(string fileName, int frameSize)` charge une planche de poses carrées de 8, 16, 32 ou 64 pixels. Les deux dimensions du PNG doivent être multiples de la taille de pose. Sélectionner la paire de tailles avec `Ppu.SetSpriteSizes` avant le chargement et la conserver pendant le dessin.
- Les deux méthodes cherchent des rangées libres parmi les 32 rangées de 16 tuiles OBJ. Chaque chargement réussi réserve aussi une palette OBJ parmi les huit disponibles. Elles renvoient `null` si la taille est incompatible ou si les ressources disponibles sont insuffisantes. Charger chaque image une fois, puis partager sa référence.
- `int Graphics.ReserveSpriteTiles(int count, int alignment = 1, int firstTile = -1)` réserve une plage de tuiles OBJ de 8 × 8 pixels. La valeur de retour est le numéro de la première tuile, de 0 à 511. Avec la disposition VRAM du SDK, multiplier ce numéro par 16 pour obtenir l’adresse en mots à passer à `Video.LoadVram`.
- `count` accepte 1 à 512 tuiles. `alignment` est une puissance de deux entre 1 et 512, en tuiles. Par défaut, le SDK choisit la première plage libre qui respecte cet alignement. Fournir `firstTile` pour imposer un emplacement. Un conflit, une valeur invalide ou un manque de place renvoie `-1` et conserve les réservations existantes.
- Effectuer les réservations au chargement, puis réutiliser le numéro obtenu à chaque dessin. La réservation reste valable jusqu’au prochain chargement de scène vidéo, à la libération de la scène active ou au redémarrage de la ROM. Elle porte uniquement sur la mémoire des motifs OBJ. Le transfert des pixels, le choix de la palette et les emplacements OAM restent indépendants. Les écritures directes en VRAM utilisent les adresses fournies par le programme.
- `SpriteImage.FrameCount` donne le nombre de poses, dans l’ordre de lecture du PNG.
- `image.Draw(slot, x, y)` place la première pose. `image.Draw(slot, x, y, frame, flipX, flipY)` sélectionne la pose et permet un retournement horizontal ou vertical. Les deux booléens sont facultatifs. Les coordonnées sont en pixels écran, la priorité OBJ vaut 3 et un index de pose hors limites est ignoré. Le dessin met à jour la table de sprites tamponnée sans retransférer le PNG.

- `bool LoadSprite(string fileName)` — Charge le PNG à l’adresse VRAM 0 et sa palette à l’index CGRAM 128. Renvoie true en cas de succès, false si la ressource ne fournit pas de planche OBJ (par exemple au-delà de 128 × 128). Le premier chargement réserve cette plage et la palette OBJ 0. Si la plage ou la palette est déjà occupée, la méthode renvoie `false` avant tout transfert. Les appels suivants réutilisent ces destinations et peuvent agrandir la plage si les tuiles adjacentes sont libres.
- `bool LoadSprite(string fileName, int frameSize)` charge une planche pendant le blanking. Passe son chemin et le côté d’une pose en pixels. Le PNG peut être horizontal ou réparti sur plusieurs lignes. Ses dimensions doivent être des multiples de la taille de pose. Une page accepte jusqu’à 16 poses de 32 × 32 ou 4 poses de 64 × 64, avec une palette commune. La méthode renvoie `false` si la taille ou la disposition demandée est incompatible.
- `int FrameCount` donne le nombre de poses de la dernière planche chargée avec succès, ou zéro pour un sprite ordinaire.
- `void DrawSpriteFrame(int slot, int x, int y, int frame, bool flipX = false, bool flipY = false)` affiche une pose, numérotée de gauche à droite puis de haut en bas à partir de zéro. Un index hors plage est ignoré. Le SDK choisit la taille de sprite d’après la taille de pose.
- `void DrawSprite(int slot, int x, int y, bool flipX = false, bool flipY = false)` — Place la tuile 0 de la planche dans l’emplacement numero (0 à 127), aux coordonnées x et y en pixels. Utilise la palette OBJ 0, la priorité 3, la petite taille configurée et les symétries demandées. Pour les deux méthodes, `flipX` inverse gauche et droite, et `flipY` inverse haut et bas.

### Plan mémoire vidéo et chargements de scène

Un `VideoScene` décrit les plages VRAM et CGRAM et les transferts à rejouer. Un seul plan occupe la mémoire vidéo à la fois. Deux plans peuvent donc réserver la même adresse. Construire et configurer les plans une fois, puis les conserver pour les prochains chargements.

| Déclaration | Unité et valeur de retour |
| --- | --- |
| `new VideoScene(capacity = 16)` | Capacité de 1 à 256 plages. Chaque réservation occupe une entrée. Une capacité invalide crée un plan vide. |
| `ReserveTiles(words, firstWord = -1)` | Nombre de mots VRAM de 16 bits. Renvoie une base de motifs BG alignée sur 4096 mots. |
| `ReserveMap(pages, firstWord = -1)` | Nombre de pages de 32 × 32 entrées. Renvoie une base VRAM alignée sur 1024 mots. |
| `ReserveSpriteTiles(count, alignment = 1, firstTile = -1)` | Nombre et alignement en tuiles OBJ de 8 × 8 pixels. Renvoie un index de 0 à 511. Multiplier par 16 pour obtenir une adresse en mots. |
| `ReservePalette(count, alignment = 1, firstColor = -1)` | Nombre et alignement en couleurs. Renvoie un index CGRAM de 0 à 255. Choisir la zone et l’alignement adaptés au mode PPU. |
| `ReserveSpritePalette(palette = -1)` | Une palette de 16 couleurs dans la moitié haute de CGRAM. Renvoie un numéro OBJ de 0 à 7, directement utilisable par `Ppu.SetSprite`. |

Une base de `-1` demande un placement automatique. Le SDK cherche la première plage libre alignée et préfère les mots VRAM à partir de `$2000` pour les BG, afin de laisser disponibles les deux pages OBJ. Une base explicite doit respecter l’alignement. Les alignements configurables sont des puissances de deux. Une demande invalide, en conflit ou dépassant la capacité renvoie `-1` et conserve le plan existant.

**Transferts et adressage PPU**

- `SetImage(fileName, firstWord, firstColor)` associe les motifs BG 4 bpp du PNG et ses 16 couleurs à deux réservations. `SetSpriteImage(fileName, firstTile, palette)` associe les motifs au format OBJ préparé par le compilateur et la palette OBJ. Réserver assez de tuiles pour les rangées OBJ de 16 motifs, en tenant compte du remplissage. Choisir une base adaptée à la taille du sprite et à la disposition des motifs dans sa page.
- `SetVramData(firstWord, source, byteCount)` et `SetPaletteData(firstColor, source, byteCount)` enregistrent un transfert DMA depuis une adresse bus de 24 bits. La destination doit être le début de la plage. La longueur en octets doit être positive, paire, tenir dans la réservation et dans une seule banque source. Un nouvel appel valide remplace le transfert précédent pour cette plage. Une plage sans transfert conserve son contenu physique.
- `SetBackground(layer, tiles, map, size = 0)` enregistre les bases de motifs et de carte des BG en modes tuilés 0 à 6. `layer` va de 0 (BG1) à 3 (BG4). Les deux bases sont en mots. Le code de taille 0, 1, 2 ou 3 nécessite respectivement 1, 2, 2 ou 4 pages contiguës, comme pour `Ppu.SetTilemap`. Choisir le mode PPU et les couches visibles au chargement.
- Ces méthodes renvoient `false` en cas d’erreur. Le plan actif est figé. Les écritures bas niveau avec `Video`, `Ppu` ou `Bus` restent sous le contrôle de l’appelant.

**Chargeurs du SDK**

- `UseSdkBackgroundLayout()` réserve les mots VRAM `$2000–$7FFF` et les couleurs 0 à 127 pour les chargeurs de terrain, LDtk, police et parallaxe. Après `Load()`, rappeler les opérations de chargement ou de dessin dans leur ordre habituel, BG1 en premier. Conserver les objets LDtk entre les passages.
- `UseSdkSpriteLayout()` réserve les deux pages OBJ et les couleurs 128 à 255 pour `Graphics.LoadImage`, `LoadSheet`, `LoadSprite` et `Graphics.ReserveSpriteTiles`. Recharger les ressources dans le même ordre avec la même disposition à chaque visite. Le plan réutilise alors les objets `SpriteImage` et leurs tableaux de poses. Changer les dimensions ou le placement peut nécessiter un nouvel objet sur le tas WRAM.
- Chaque option occupe deux entrées et renvoie `false` si l’une des deux zones est indisponible. On peut employer le placement du SDK pour les BG et des plages explicites pour les OBJ, ou inversement. Hors de toute scène, les chargeurs ordinaires utilisent la disposition historique.

**Cycle de vie**

1. `Load()` force le noir, masque les couches et les anciens sprites, libère les réservations actives précédentes et rejoue les transferts avec le canal DMA 1. Il programme les bases des BG déclarés et remet leur défilement à zéro. Un nouvel appel sur le même plan le recharge. Les plans déjà préparés restent disponibles en WRAM.
2. Terminer les chargements, choisir le mode et les couches, puis préparer les sprites. Appeler `SnesConsole.WaitForFrame()` pour transférer l’OAM avant de rendre l’image visible avec `Video.SetBrightness`. Pendant le jeu, utiliser uniquement les références correspondant aux ressources résidentes de la scène active.
3. `Release()` libère la scène active sous écran noir et conserve son plan. Sur une scène inactive, cet appel est sans effet. `Clear()` libère aussi la scène si nécessaire et efface ses déclarations pour réutiliser sa capacité. Ces opérations libèrent la propriété des plages vidéo. Les objets C# gardent leur mémoire sur le tas du SDK.

### Moniteur de charge des sprites

Dans Mesen 2, ouvrir la ROM puis charger [SpriteLoad.lua](../Tools/Mesen/SpriteLoad.lua) dans la fenêtre de scripts du débogueur. Le moniteur fonctionne sur une ROM déjà compilée. Toute la mesure se déroule dans l’émulateur. Le SDK ne réserve ni temps CPU ni WRAM sur la console pour ce diagnostic.

| Indicateur | Lecture |
| --- | --- |
| `OAM` | Nombre estimé de slots préparés parmi 128, déduit de l’OAM matérielle affichée. Les positions de rangement du SDK sont exclues si elles restent hors champ. `in range` compte les slots qui participent à au moins une ligne. |
| `OBJ …/32 @Y` | Nombre maximal d’objets candidats sur une ligne et première ordonnée où ce maximum est atteint. Un objet transparent compte aussi. |
| `8px …/34 @Y` | Demande maximale en tranches de huit pixels, avant la sélection des 32 objets. Un sprite de 32 pixels de large entièrement dans le champ demande quatre tranches par ligne couverte. |
| `Range` et `Time` | Indicateurs de dépassement observés dans la PPU émulée. Une valeur de 1 signale respectivement un dépassement du nombre d’objets ou du nombre de tranches. Si la PPU écarte déjà des objets, la demande théorique peut dépasser 34 alors que `Time` reste à 0. |
| `No SDK update` | Nombre cumulé d’images affichées sans le transfert OAM habituel de `WaitForFrame`, après le premier transfert observé. Une image immobile rafraîchie normalement compte comme une mise à jour. Un dépassement de budget CPU et une pause volontaire peuvent tous deux produire une image sans transfert. |

Les estimations utilisent les coordonnées OAM, les tailles réellement configurées et la hauteur d’affichage de 224 ou 239 lignes. Elles tiennent compte du rebouclage vertical, des bords horizontaux et du cas matériel de X = −256. L’analyse suppose une OAM et une taille stables pendant la partie visible de l’image. Elle est suspendue en entrelacement OBJ. Le compteur de cadence suit spécifiquement le transfert SDK de 544 octets sur le canal DMA 0 et suspend le suivi pendant les écrans de chargement en noir forcé. Relancer le script remet le compteur à zéro.

### Plage de sprites OAM

`new AnimationClip(firstFrame, frameCount, unitsPerFrame)` définit une boucle sur des poses consécutives d’une planche. Chaque instance conserve sa propre progression. Créer le clip au chargement et utiliser sa propriété `Frame` comme indice de pose pour le dessin.

- `Advance()` consomme une unité. Un appel par image donne une durée en images par pose.
- `Advance(units)` consomme plusieurs unités et renvoie la pose atteinte. Pour une animation liée au mouvement, fournir la distance réellement parcourue en pixels. Une valeur nulle ou négative conserve la pose et la progression.
- `Reset()` revient à la première pose avec sa durée complète. Après la dernière pose, la lecture reprend à la première.

`AnimationClip.Once(firstFrame, frameCount, unitsPerFrame)` crée une lecture unique. La dernière pose reste affichée pendant sa durée complète avant que `IsFinished` passe à `true`. Les appels suivants conservent la dernière pose. `Reset()` réarme la lecture. Un clip en boucle garde toujours `IsFinished` à `false`.

Le dernier paramètre facultatif de `Once` accepte une instance d’une classe dérivée de `AnimationFinishedHandler`. Sa méthode `OnFinished()` est appelée une fois par lecture, de façon synchrone dans `Advance`, après la mise à jour de `IsFinished`. Créer le récepteur au chargement et garder son traitement court. Un seul récepteur est associé au clip. Le profil de compilation SNES utilise ici un appel virtuel et ne prend pas en charge les délégués C#.

Le clip ne charge aucune image et ne réserve aucun emplacement OAM. Les indices choisis doivent correspondre à des poses présentes dans la planche.

### Métasprites

`new Metasprite(width, height, large, layout)` copie la disposition de 1 à 128 pièces et calcule ses limites au chargement. Toutes les pièces utilisent la même taille matérielle. Donner les dimensions en pixels de la taille sélectionnée par `large` dans la paire OBJ active.

`new SpritePart(x, y, tile, flipX, flipY)` décrit une pièce. Les décalages `x` et `y`, de −32768 à 32767 pixels, placent son coin supérieur gauche par rapport à l’ancrage. `tile` désigne la première tuile OBJ déjà chargée en VRAM (0 à 511). Les deux retournements locaux valent `false` par défaut. L’ordre du tableau fixe l’ordre des pièces dans l’OAM.

`metasprite.TryDraw(range, x, y, palette, priority, flipX, flipY)` place l’ancrage aux coordonnées écran. La palette OBJ (0 à 7) et la priorité (0 à 3) s’appliquent à toutes les pièces. Les retournements facultatifs agissent autour de l’ancrage et inversent l’orientation locale sur l’axe choisi.

- Encadrer les dessins d’une même plage par `range.BeginFrame()` et `range.EndFrame()`. Dès qu’une pièce est visible, un dessin réussi réserve autant d’emplacements OAM consécutifs qu’il y a de pièces et renvoie `true`. Les pièces entièrement hors écran sont masquées.
- Si toutes les pièces sont hors écran, si le bloc entier ne tient pas ou si les paramètres de dessin ou la disposition sont invalides, `TryDraw` renvoie `false` sans consommer d’emplacement. Appeler quand même `EndFrame()` pour masquer les emplacements utilisés à l’image précédente.
- Le compilateur utilise les limites précalculées des dispositions compactes pour écarter un dessin entièrement hors champ avant de parcourir ses pièces. Le dessin met à jour la copie OAM en WRAM, sans allocation par image. Les limites matérielles par ligne de balayage restent applicables.

### Plages de sprites

`new SpriteRange(first, capacity)` alloue un objet au chargement. Les emplacements vont de `first` à `first + capacity - 1` inclus, dans les 128 entrées OAM. Une capacité nulle, négative ou hors limites donne une plage vide. Le jeu choisit des plages disjointes et les conserve entre les parties. La réservation est une convention entre les auteurs des dessins.

À chaque image, appeler `BeginFrame()`, puis `TryDraw(image, x, y, frame, flipX, flipY)` dans l’ordre de priorité voulu, puis `EndFrame()`. Les trois derniers paramètres sont facultatifs. Les coordonnées sont en pixels écran pour une vue de 256 × 224. Conserver la paire de tailles OBJ utilisée au chargement. Un dessin accepté occupe un emplacement et renvoie `true`. Un sprite entièrement hors champ, une pose invalide ou une plage pleine renvoie `false` et laisse le prochain emplacement disponible. Un sprite partiellement visible utilise le comportement matériel de `SpriteImage.Draw`.

`EndFrame()` masque les anciens emplacements devenus inutiles. Une image vide suffit à effacer la plage, y compris au changement de scène. Ces opérations travaillent sur la copie OAM en WRAM, sans allocation par image ni DMA implicite. `SnesConsole.WaitForFrame()` la publie via le canal DMA 0. Le jeu garde `Ppu.SetSprite` et `SpriteImage.Draw` pour les emplacements extérieurs à la plage. La limite matérielle de sprites par ligne continue de s’appliquer. Le compilateur spécialise `TryDraw` sur 65816 et transmet les arguments déjà sur la pile à la routine de dessin des sprites.

## Video

- `void SetBrightness(int level)` — Active l’affichage au niveau indiqué, de 0 (noir) à 15 (maximum). Met fin au blanking forcé.
- `void ForceBlank()` — Force le blanking. Utilise-le avant de gros transferts vidéo, puis appelle SetBrightness pour rétablir l’image.
- `void SetBg1Scroll(int x, int y)` — Règle le décalage horizontal et vertical du premier plan de fond, en pixels.
- `void LoadVram(int address, int vramWordAddress, int byteCount)` — Copie le nombre d’octets demandé depuis une adresse du bus vers motVRAM, par le canal DMA 1. Une adresse VRAM compte des mots de deux octets. Utilise une longueur positive paire pour transférer des mots complets. La source doit tenir dans la banque.
- `void LoadPalette(int address, int index, int byteCount)` — Copie le nombre d’octets demandé depuis une adresse du bus vers la CGRAM en partant de l’index de couleur indiqué (0 à 255). Compte deux octets par couleur. Utilise le canal DMA 1.

### ScreenFade

`ScreenFade.Start(int from, int to)` prépare un fondu dans l’un ou l’autre sens. Les niveaux sont bornés de 0 à 15. Utilise `Start(0, 15)` pour un fondu d’ouverture et `Start(15, 0)` pour un fondu au noir. `Start` conserve les réglages en RAM sans écrire dans le PPU.

Après chaque `WaitForFrame()`, appelle `bool Advance()` pendant le VBlank. Le premier appel affiche le niveau de départ. Chaque appel suivant avance d’un niveau. Celui qui affiche la cible renvoie `true`. Un fondu complet affiche donc 16 niveaux sur 16 images. Le jeu peut continuer à mettre à jour la musique et les animations entre les appels.

Chaque instance utilise 8 octets sur le tas WRAM. Le compilateur émet une écriture directe de la luminosité dans INIDISP et compare les niveaux en 16 bits. Dans Mushroom Quest, le fondu de sortie a coûté 1,43 ms par image en moyenne dans Mesen PAL, mises à jour du portail et de la musique comprises, contre 1,46 ms avec la boucle manuelle sur la même séquence. Pour charger des ressources après le fondu au noir, appelle ensuite `Video.ForceBlank()`.

## Palette

- `void SetColor(int index, int red, int green, int blue)` — Modifie une couleur de la CGRAM à l’index 0 à 255. Chaque composante rouge, vert, bleu se donne de 0 à 31. Écris pendant le VBlank ou écran éteint.
- `void SetColorRgb8(int index, int red, int green, int blue)` accepte les couleurs d’un sélecteur RGB, avec des composantes de 0 à 255. Le SDK arrondit chaque composante au niveau SNES le plus proche.

- `bool SetColorHex(int index, string color)` applique à l’index CGRAM indiqué une couleur au format `#RRGGBB`. Les lettres majuscules et minuscules sont acceptées. La méthode renvoie `true` si la couleur a été appliquée et `false` si le format est invalide.

## Ppu


`void SetSpriteSizes(int sizes)` définit les deux tailles disponibles pour tous les sprites. Appeler pendant le VBlank ou le blanking forcé. La méthode écrit OBSEL avec la disposition VRAM du SDK (base OBJ au mot `$0000`, seconde page au mot `$1000`). Un réglage personnalisé des adresses OBJ est remplacé.

| Valeur de `SpriteSizePair` | `SetSprite(..., large: false)` | `SetSprite(..., large: true)` |
|---|---|---|
| `Size8x8And16x16` | 8 × 8 | 16 × 16 |
| `Size8x8And32x32` | 8 × 8 | 32 × 32 |
| `Size8x8And64x64` | 8 × 8 | 64 × 64 |
| `Size16x16And32x32` | 16 × 16 | 32 × 32 |
| `Size16x16And64x64` | 16 × 16 | 64 × 64 |
| `Size32x32And64x64` | 32 × 32 | 64 × 64 |
| `Size16x32And32x64` | 16 × 32 | 32 × 64 |
| `Size16x32And32x32` | 16 × 32 | 32 × 32 |

- `void SetMode(int mode, int largeTileMask)` — Sélectionne le mode de fond de 0 à 7. grandesTuiles est un masque des couches BG1 à BG4 (bits 0 à 3) pour sélectionner leurs grandes tuiles dans les modes concernés.
- `void SetMainScreenLayers(int layers)` sélectionne les couches visibles sur l’écran principal. Combine les constantes `Layer.BG1` à `Layer.BG4` et `Layer.Sprites` avec `|`. Chaque appel remplace la sélection précédente. Utilise `Layer.None` pour masquer toutes ces couches. L’écran secondaire conserve son réglage.
- `void SetScreens(int mainScreen, int subScreen)` — Affecte les couches aux écrans principal et secondaire. Dans chaque masque, les bits 0 à 3 activent BG1 à BG4, le bit 4 active les sprites. Le masque 0x11 active BG1 et les sprites.
- `void SetTilemap(int layer, int wordAddress, int size)` — Définit la carte de la couche 0 à 3 (BG1 à BG4). adresseMot est une base VRAM alignée sur 0x400 mots. taille vaut 0 pour 32 × 32 tuiles, 1 pour 64 × 32, 2 pour 32 × 64 et 3 pour 64 × 64.
- `void SetScroll(int layer, int x, int y)` — Règle le défilement en pixels de la couche 0 à 3. La routine effectue les doubles écritures des registres horizontal et vertical.
- `void SetMode7Matrix(int a, int b, int c, int d, int centerX, int centerY)` — Écrit les quatre coefficients de la transformation Mode 7 et les deux coordonnées du centre. Les coefficients sont en virgule fixe avec 8 bits fractionnaires. Pour la matrice identité, utilise 256, 0, 0, 256.
- `void SetMode7Camera(int centerX, int centerY, int angle, int zoom)` — Centre le point de la carte sur la vue 256 × 224 et règle la rotation et le grossissement. Un tour horaire vaut 256 pas. Un zoom de 256 donne la taille réelle, 512 la double. La plage est bornée à 64–1 024. Appeler pendant le blanking en mode 7 sans retournement. La méthode écrit le défilement BG1, le pivot et la matrice. Sur le trajet du damier (256 mises à jour), Mesen mesure 5 239 cycles d’horloge maître en moyenne et 7 016 au maximum : 0,246 ms et 0,330 ms en PAL, 0,244 ms et 0,327 ms en NTSC. La mesure couvre le calcul et les écritures PPU. Une ROM qui utilise cette fonction inclut une table trigonométrique de 512 octets.
- `void BuildMode7Perspective(int address, int horizon, int depth)` prépare en WRAM une table HDMA directe pour une vue de 224 lignes. Réserver 454 octets contigus dans une seule banque. Les deux paramètres sont bornés à 1–127. Le premier fixe le nombre de lignes au-dessus du sol. Le second règle l’échelle du damier. Chaque ligne du sol utilise le coefficient entier `(depth × 256) / (16 + distance à l’horizon)`. La routine utilise le diviseur matériel du CPU. Construire la table pendant le chargement, avant d’activer les canaux qui la lisent.
- Régler B et C à zéro et configurer deux canaux HDMA en mode 2 sur la même table, vers les ports `0x1B` (A) et `0x1E` (D). La ROM de test utilise un troisième canal pour masquer BG1 au-dessus de l’horizon. Le matériel relit automatiquement les tables à chaque image. À horizon et profondeur constants, un déplacement de la caméra peut réutiliser les coefficients.
- Mesures Mesen sur la ROM de test, horizon 64 et profondeur 64. Génération initiale des 326 octets de coefficients et de commandes en 62 866 cycles d’horloge maître avec la routine 65816, soit 2,95 ms PAL et 2,93 ms NTSC (contre 32,07 ms et 31,78 ms avec la boucle C# compilée). Coût CPU équivalent des trois canaux actifs, estimé par comparaison du travail effectué sur 60 images avec et sans HDMA, environ 0,63 ms par image dans les deux régions.
- `void SetMosaic(int size, int layerMask)` — Applique un effet de mosaïque de taille 1 à 16 sur les couches choisies par le masque (bit 0 pour BG1). La taille 1 conserve le détail pixel par pixel.
- `void SetWindows(int left1, int right1, int left2, int right2)` — Règle les bords gauche et droit des deux fenêtres, en pixels de 0 à 255. Configure aussi les registres de sélection et les masques de fenêtre pour obtenir un effet visible.
- `void SetSprite(int slot, int x, int y, int tile, int palette, int priority, bool flipX, bool flipY, bool large)` — Écrit les attributs du slot 0 à 127 dans la copie OAM. x utilise 9 bits et y 8 bits. tuile sélectionne l’index 0 à 511, palette la palette OBJ 0 à 7 et priorite un niveau de 0 à 3. `flipX` et `flipY` retournent le dessin. `large` sélectionne la taille dans la paire définie par OBSEL. Après `InitializeBlank()`, `false` sélectionne 32 × 32 pixels et `true` sélectionne 64 × 64 pixels. Un slot hors plage est ignoré.

## Text

- `void Write(int tilemap, int column, int row, string text)` — Écrit du texte avec le répertoire du projet dans une carte vidéo de 32 × 32 tuiles. carte est son adresse VRAM en mots. colonne et ligne vont de 0 à 31. La tuile 0 de la police doit représenter l’espace. L’écriture s’arrête au bord droit. Une position hors carte est ignorée. Charge la police et effectue l’écriture pendant le blanking.

### Fenêtres de texte

`Tilemap.WriteWindow(column, row, width, height, text)` remplace le contenu d’un rectangle avec la police chargée par `Tilemap.LoadFont`. Les coordonnées et les dimensions sont exprimées en caractères de 8 × 8 pixels. Le rectangle doit avoir une largeur et une hauteur positives et tenir sur une seule page de 32 × 32 caractères.

Les mots passent à la ligne au niveau des espaces. Un mot plus large que la fenêtre est réparti sur plusieurs lignes. LF (`\n`) et CRLF (`\r\n`) forcent un retour à la ligne. Le texte qui dépasse la dernière ligne est tronqué. Les cases inutilisées sont remplies d’espaces à chaque appel, et une chaîne vide efface toute la fenêtre.

La méthode renvoie `true` après l’écriture, même si le texte a été tronqué. Si la police n’est pas chargée ou si le rectangle est invalide, elle renvoie `false` avant toute écriture en VRAM.

Appeler la méthode pendant le blanking forcé, au changement du message. Le texte reste affiché entre les appels. Sur une fenêtre de 20 × 3 caractères en PAL Standard, Mesen a mesuré **1,44 ms** pour écrire le message de test sur trois lignes et **0,70 ms** pour le remplacer par sept caractères, effacement compris.

#### Pagination

`Tilemap.WriteWindowPage(column, row, width, height, text, offset = 0)` affiche une page pendant le blanking forcé, avec les mêmes règles de dimensions, de retour à la ligne et d’effacement que `WriteWindow`. Omettre `offset` pour commencer au début du message. Le jeu choisit quand afficher la page suivante.

| Valeur renvoyée | Signification |
|---|---|
| Positive | Position en octets du prochain caractère à afficher. Passer cette valeur et le même texte au prochain appel. |
| `0` | La dernière page est affichée. Un nouvel appel avec zéro recommence le message. |
| `-1` | Police absente, rectangle invalide ou position hors du texte. La VRAM reste intacte. |

#### Polices, accents et caractères spéciaux

Le répertoire par défaut couvre l’ASCII imprimable. Pour le personnaliser, placer un fichier UTF-8 nommé `font.charset` à côté du `.csproj`. Inscrire 96 caractères distincts dans l’ordre des tuiles 8 × 8 du PNG passé à `LoadFont`, de gauche à droite et de haut en bas. Les sauts de ligne séparent les rangées du fichier. Les espaces sont significatifs. Conserver l’espace, `#`, `-`, les chiffres et `?` à leurs positions ASCII (indice de tuile = code ASCII moins 32) pour l’effacement, l’affichage numérique et le remplacement des caractères manquants.

Dans le code C#, écrire directement les messages en français. Le compilateur normalise les accents (NFC) et encode chaque caractère sur une case. Tout caractère absent est affiché avec la tuile `?`. LF et CRLF restent des commandes de mise en page. Les positions renvoyées par la pagination sont des positions dans ce texte encodé. Les transmettre telles quelles à la méthode.

`Text.GetGlyphId(text)` donne l’indice de la première tuile dans la planche (de 0 à 95). Une chaîne vide, un saut de ligne ou un caractère absent donne l’indice de `?` (31). Le même répertoire s’applique à `WriteText`, `WriteWindow`, `WriteWindowPage` et `Text.Write`. Toutes les polices chargées par un même jeu doivent suivre cet ordre.

Le [répertoire français de test](../Tests/Graphics/french.charset) et sa [planche de glyphes](../Tests/Graphics/french-font.png) forment une paire à copier ou adapter. Chaque accent et symbole occupe une des 96 places disponibles.

#### Catalogue de messages en ROM

Un catalogue est un fichier UTF-8 dont le nom se termine par `.messages.json`. Le premier niveau du JSON associe chaque langue à un objet de traductions. Chaque traduction associe un identifiant à une chaîne. Les langues doivent définir les mêmes identifiants, dans l’ordre de leur choix. Les noms sont sensibles à la casse. Utiliser des identifiants simples pour les langues et les messages, par exemple `fr` et `DoorLocked`. Les suffixes de ressources sont réservés au compilateur.

| Appel | Comportement |
|---|---|
| `new MessageCatalog(file, language)` | Ouvre par son chemin relatif au projet un catalogue compilé en ROM. Une langue initiale inconnue laisse le catalogue sans sélection. |
| `catalog.SetLanguage(language)` | Sélectionne une langue pour cette instance. Une langue absente renvoie `false` et conserve la sélection précédente. |
| `catalog.Get(identifier)` | Renvoie la chaîne en ROM. Un identifiant absent ou une sélection vide renvoie une chaîne vide. |

Le compilateur prépare les traductions avec le répertoire de la police du projet. La console effectue une recherche binaire dans la table sélectionnée. L’appel à `Get` ne copie pas le texte et ne réserve pas de mémoire sur le tas. Conserver la chaîne pendant la lecture de ses pages. Après un changement de langue, récupérer la nouvelle traduction et reprendre à la position zéro. Le fichier [story.messages.json](../Tests/Graphics/story.messages.json) illustre le format.

Dans le test PAL Standard sous Mesen (deux langues, deux identifiants), la récupération d’un message prend de 0,174 à 0,208 ms, coût des marqueurs soustrait et affichage exclu. Cette mesure porte sur ce petit catalogue. Le nombre de comparaisons augmente logarithmiquement avec le nombre d’identifiants. Le passage à la page suivante réutilise la chaîne déjà obtenue.

#### Apparition progressive

`Text.LayoutPage(glyphs, width, height, text, offset)` prépare une page dans un tableau de `byte` réutilisable, à raison d’un identifiant de glyphe par case, ligne par ligne. Les dimensions vont de 1 à 32. Les règles de retour à la ligne et la valeur de retour sont celles de `WriteWindowPage`. Un tampon trop petit ou des paramètres invalides donnent `-1` avant toute écriture. La préparation se fait une fois par page. Une fenêtre de 20 × 3 cases utilise 60 octets de données dans le tampon. Conserver la position de départ de la page pour pouvoir la révéler entièrement, puis utiliser la position renvoyée pour avancer.

`map.WriteGlyph(column, row, glyph)` écrit une case avec la police chargée, pendant le VBlank ou le blanking forcé. Le glyphe va de 0 à 95. Une position ou un indice invalide est ignoré. Une fenêtre préalablement effacée permet de sauter les espaces. Le jeu choisit la cadence en images et peut révéler immédiatement la page complète avec `WriteWindowPage` en utilisant sa position de départ.

Dans le test PAL Standard de 20 × 3 cases, Mesen mesure environ 0,158 ms pour lire un indice dans le tampon, calculer la colonne et écrire le glyphe. Cette mesure exclut la préparation de page, la lecture de la manette et la gestion du délai.

#### Choix interactif, changement de police et budget

L’exemple [DialogueChoice](../Tests/Graphics/DialogueChoice.cs.txt) utilise le front d’appui de la manette pour séparer révélation, changement de page et confirmation. Le choix reste un état du jeu. Recharger une planche de 96 glyphes par `LoadFont` pendant le blanking forcé remplace leurs motifs en VRAM. Si les deux planches suivent le même `font.charset`, les indices déjà affichés, le texte préparé en RAM et la position de pagination restent valides.

Mesures sur la ROM de test PAL Standard, dans Mesen :

| Ressource ou opération | Périmètre | Résultat |
|---|---|---:|
| Catalogue en ROM | 2 langues × 5 identifiants. Tables et en-tête : 136 octets ; 16 descripteurs de chaînes distinctes : 448 ; chaînes UTF-8 terminées : 256 ; encodages de glyphes supplémentaires : 83. Comptage du format compilé, chaînes partagées comptées une fois. | 923 octets |
| Objet catalogue en WRAM | Variation du pointeur de tas lors de la construction | 8 octets |
| Tampon de page en WRAM | Tableau de 20 × 3 cases, 60 octets utiles et en-tête de 4 octets | 64 octets |
| Police active en VRAM | 96 tuiles de 8 × 8 pixels à 4 bits par pixel, hors palette | 3 072 octets |
| Préparer une ligne en WRAM | `Text.LayoutPage`, 20 × 1, « La porte est fermée. » | 9 408 cycles maîtres, environ 0,44 ms (contre 112 456 cycles avec la boucle C# générique) |
| Écrire la même ligne directement en VRAM | `WriteWindowPage`, blanking forcé | 14 826 cycles maîtres, environ 0,70 ms |

Sur la première page française complète de la même fenêtre (20 × 3), la préparation seule passe de 287 632 à 20 728 cycles maîtres, soit environ 13,52 ms puis 0,97 ms. Les deux temps de ligne sont mesurés séparément, coût des marqueurs soustrait. La préparation du tampon a lieu au changement de page. Le tas reste stable pendant le parcours après la création du catalogue et du tampon. Les 72 octets mesurés pour ces deux allocations excluent la pile, les cadres du compilateur et les autres objets du jeu. Le total ROM de 923 octets exclut le code, les polices et le remplissage de la cartouche.

### Affichage numérique

- `Tilemap.WriteNumber(int column, int row, int value, int width, bool zeroPad = false)` écrit un entier signé dans un champ fixe avec la police chargée par `LoadFont`. Pour cet affichage, la police doit contenir l’espace, les chiffres de 0 à 9, le signe moins et le caractère # à leurs positions ASCII. Le champ doit tenir sur une seule page de 32 colonnes. Appelle la méthode pendant le blanking forcé ou le VBlank. En PAL Standard sur Mesen, l’écriture mesurée de `99` dans un champ de quatre caractères a pris environ 0,37 ms avec l’écriture native, contre 1,03 ms avec sa première version. Vérifie le budget VBlank si plusieurs champs changent sur la même image.
- `Text.FormatNumber(byte[] destination, int offset, int value, int width, bool zeroPad = false)` écrit le même champ en ASCII dans un tampon fourni par le jeu, sans terminateur. Cette méthode permet de choisir le support d’affichage.

Le champ est aligné à droite. Par défaut, les espaces remplacent les caractères inutilisés. Avec `zeroPad`, les zéros suivent le signe éventuel. Si le nombre dépasse la largeur, le champ est rempli de `#` et la méthode renvoie `false`. Une destination hors limites renvoie `false` sans modifier le champ. Les deux méthodes couvrent `int.MinValue` et `int.MaxValue` et ne réservent aucune mémoire sur le tas.

## Sauvegarde en SRAM

Les profils `LoROM-SRAM` et `HiROM-SRAM` exposent 8 192 octets. Choisir le profil avec `<SnesCartridge>LoROM-SRAM</SnesCartridge>` dans le projet ou `dotnet build -p:SnesCartridge=HiROM-SRAM`. `Sram.Capacity` indique la capacité du profil compilé. Sur les autres profils, la capacité vaut zéro et les opérations renvoient `false`. Sur console physique, la cartouche doit fournir la SRAM et assurer sa conservation hors tension.

| Appel | Contrat |
|---|---|
| `Sram.Read(offset, data)` / `Sram.Write(offset, data)` | Copie exactement la longueur du tableau à partir de l’offset en octets. Vérifie la plage entière avant la copie. |
| `Sram.Save(offset, version, data)` | Écrit un enregistrement comprenant huit octets d’en-tête et le contenu du tableau. La version est un entier de 0 à 65 535 choisi par le jeu. |
| `Sram.Load(offset, version, data)` | Vérifie la signature, la version exacte, la longueur attendue et le CRC avant de remplir le tableau. En cas d’échec, le tableau conserve sa valeur précédente. |

L’en-tête contient les octets `53 56` en hexadécimal, suivis de trois entiers de 16 bits en little-endian : version, longueur et CRC-16/CCITT-FALSE du contenu (polynôme `0x1021`, initialisation `0xFFFF`). Le jeu choisit l’organisation de ses données et les offsets de ses emplacements. La première écriture invalide la signature ; la dernière la rétablit. Une interruption peut rendre l’unique copie inutilisable. Pour conserver la génération précédente, utiliser les méthodes à deux copies ci-dessous. En émulation, conserver le fichier de batterie associé à la ROM entre les lancements.

### Sauvegarde à deux copies

`Sram.SaveWithBackup(offset, version, data)` écrit dans la copie inactive et valide son marqueur en dernier. `Sram.LoadWithBackup(offset, version, data)` charge la génération valide la plus récente pour cette version et cette longueur. Si les deux copies échouent aux contrôles, il renvoie `false` et préserve le tableau. La première sauvegarde complète établit le point de récupération. Une perte de toute la SRAM affecte les deux copies.

Réserver par emplacement **2 × (8 + longueur du tableau)** octets contigus. La longueur maximale à l’offset zéro est 4 088 octets. Conserver une longueur et une version fixes pour chaque emplacement. Pour migrer un format, lire l’ancien puis enregistrer le nouveau dans une zone distincte. Les formats simple et double utilisent des marqueurs différents. Le CRC couvre la génération, la version, la longueur et le contenu.

## Collision

- `bool RectanglesOverlap(int ax, int ay, int widthA, int heightA, int bx, int by, int widthB, int heightB)` — Renvoie true si les deux rectangles alignés sur les axes se recouvrent. Donne le coin supérieur gauche et les dimensions de chaque rectangle dans la même unité. Deux bords qui se touchent ou une dimension nulle ou négative donnent false.

## Camera2D

Ces fonctions statiques travaillent sur un axe à la fois, en pixels entiers. Elles acceptent les dimensions calculées par le jeu, quelle que soit la source des données. Elles ne réservent aucune mémoire par caméra et n’écrivent dans aucun registre vidéo.

| Appel | Résultat |
|---|---|
| `Clamp(origin, worldSize, viewportSize)` | Borne la coordonnée du bord gauche ou supérieur entre 0 et `worldSize - viewportSize`. Renvoie 0 si le monde tient dans la fenêtre ou si une dimension est nulle ou négative. |
| `CenterOn(target, worldSize, viewportSize)` | Place la cible à l’indice `viewportSize / 2` de la fenêtre, puis applique le même bornage. Une petite salle reste alignée sur l’origine. |
| `ToScreen(worldPosition, cameraOrigin)` | Renvoie la différence signée en pixels. Une position hors écran est conservée. La différence doit tenir dans un `int`. |

Pour une carte C# `byte[,] cells` de tuiles carrées, la largeur en pixels est `cells.GetLength(1) * tileSize` et la hauteur est `cells.GetLength(0) * tileSize`. Calculer l’origine une fois pour l’image et la partager entre le décor et les sprites. Le HUD utilise directement ses coordonnées écran.

```csharp
int cameraX = Camera2D.CenterOn(targetX, worldWidth, 256);
int cameraY = Camera2D.CenterOn(targetY, worldHeight, 224);
map.SetCamera(cameraX, cameraY);
sprite.Draw(slot, Camera2D.ToScreen(worldX, cameraX), Camera2D.ToScreen(worldY, cameraY));
```

Le jeu peut appliquer son propre suivi avant d’appeler `Clamp`. Pour une position sous-pixel, convertir d’abord en pixels avec `Subpixel.ToPixels`.

Quand la taille de la fenêtre est une constante, par exemple `256` ou `224`, le compilateur intègre directement le bornage dans le code appelant. Pour `CenterOn`, il calcule aussi la demi-taille de la fenêtre à la compilation. Une taille déterminée en cours de jeu conserve les mêmes règles de centrage et de bornage.

Le compilateur traduit `ToScreen` en soustraction 32 bits. Pour une affectation comme `screenX = Camera2D.ToScreen(worldX, cameraX)`, il peut lire les coordonnées et écrire le résultat directement en mémoire lorsque les opérandes et la destination s’y prêtent. Cela évite des passages par la pile du processeur, y compris lorsque la position à l’écran est négative.

## Subpixel

Une position ou une vitesse sous-pixel tient dans un `int` signé de 4 octets. `Subpixel.One` vaut 256 unités par pixel. La précision est de 1/256 de pixel, pour des positions allant de −8 388 608 à 8 388 607 + 255/256 pixels. Les opérations sur les coordonnées ne nécessitent aucune allocation.

| Appel | Résultat |
| --- | --- |
| `FromPixels(pixels)` | Convertit un nombre entier de pixels en unités sous-pixel. Une entrée hors plage donne la borne représentable la plus proche. |
| `Add(position, delta)` | Additionne deux valeurs en unités sous-pixel. Un dépassement donne `int.MinValue` ou `int.MaxValue`. |
| `ToPixels(position)` | Renvoie la coordonnée entière arrondie vers le bas. Ainsi −½ pixel appartient au pixel −1. |
| `Cos(angle)`, `Sin(angle)` | Composantes X et Y d’une direction unitaire, dans la plage −256 à 256. Un tour compte 256 pas dans le sens horaire. L’angle 0 pointe à droite et 64 vers le bas. Les valeurs utilisent une table précalculée de 65 mots, chargée une fois au premier usage des angles. |

Conserver la position sous-pixel entre les images. Pour la faire avancer d’un demi-pixel, écrire `x = Subpixel.Add(x, Subpixel.One / 2)`. Convertir avec `Subpixel.ToPixels(x)` au moment de dessiner. Pour interroger `CollisionGrid`, demander le déplacement entre les pixels de départ et d’arrivée. Si un mur raccourcit le déplacement, recaler la position sous-pixel sur le pixel de contact avec `FromPixels`. Les coordonnées entières habituelles restent utilisables directement pour le dessin et les collisions.

### Coût du déplacement sous-pixel

Utiliser le sous-pixel lorsqu’une vitesse ou une accélération demande une fraction de pixel. Pour des pas toujours entiers, les coordonnées en pixels suffisent. Le coût dépend des opérations exécutées et de la façon dont les positions sont stockées.

Temps moyen par image mesuré dans Mesen 2.2.1, en PAL, sur 60 images par scénario avec une ROM Standard compilée en Release. La boucle met à jour deux tableaux de coordonnées `int[]` (X et Y) et appelle `SpriteImage.Draw` une fois par projectile. La mesure commence après l’attente du rafraîchissement et couvre le déplacement et le dessin. Les collisions, le son et les calculs d’angle sont hors mesure.

| Calcul par axe à chaque image | 1 projectile | 12 projectiles |
|---|---:|---:|
| Pixels entiers, pas de 1 pixel | 0,42 ms | 4,18 ms |
| Sous-pixel manuel, ajout de 128 unités et conversion par `>> 8` | 0,46 ms | 4,61 ms |
| `Subpixel.Add` et `ToPixels`, même demi-pixel, avant optimisation | 0,45 ms | 4,44 ms |
| `Subpixel.Add` et `ToPixels`, même demi-pixel, compilateur optimisé | **0,39 ms** | **3,79 ms** |

Avec 12 projectiles, cette boucle utilise environ **19 % du budget de 20 ms** d’une image à 50 i/s. L’optimisation économise **0,65 ms par image** sur la même trajectoire en évitant des passages par la pile du processeur. L’écart mesuré avec les pixels entiers est propre à cette boucle.

## CollisionGrid

`CollisionGrid` calcule le déplacement autorisé d’une hitbox rectangulaire sur une grille de cases carrées. La case zéro est vide. Toute valeur de case différente de zéro est solide sur ses quatre faces. L’extérieur de la carte est vide.

| Appel | Rôle |
| --- | --- |
| `new CollisionGrid(byte[,] cells, int cellSize)` | Utilise le tableau C# indexé par ligne puis colonne. La taille de case est exprimée en pixels. Toute modification du tableau prend effet à la prochaine requête. |
| `new CollisionGrid(LdtkIntGrid grid)` | Utilise la taille de case enregistrée dans LDtk et lit les valeurs directement en ROM. Aucune copie du niveau en WRAM. |
| `MoveX(x, y, width, height, dx)` | Renvoie la distance horizontale signée autorisée en pixels. Une valeur positive déplace vers la droite. |
| `MoveY(x, y, width, height, dy)` | Renvoie la distance verticale signée autorisée en pixels. Une valeur positive déplace vers le bas. |

Les coordonnées sont locales à la grille. La hitbox commence en `(x, y)`, avec des bords droit et inférieur exclus. Un contact exact autorise le glissement le long d’une face. Partir d’une position libre de tout chevauchement. Les méthodes examinent les rangées ou colonnes traversées par le bord avant, y compris si le déplacement dépasse plusieurs cases.

Appliquer la distance renvoyée avant de résoudre le second axe. L’ordre choisi détermine comment la hitbox contourne un coin.

Pour les cases de 8, 16 ou 32 pixels, par exemple, un déplacement d’au plus une case peut atteindre une seule nouvelle rangée ou colonne. Le compilateur optimise ce cas pour les coordonnées usuelles du niveau. Tant que le bord de la hitbox reste dans la même case, aucune cellule de collision n’est lue. Les déplacements plus longs conservent le balayage complet. Le SDK ne lance aucune vérification automatique par image.

```csharp
x += grid.MoveX(x, y, width, height, dx);
y += grid.MoveY(x, y, width, height, dy);
```

Une grille vide autorise le déplacement complet. Une dimension de hitbox nulle ou négative renvoie zéro. Une taille de case absente ou non positive, ou une étendue de grille en pixels supérieure à `int.MaxValue`, renvoie également zéro. Les requêtes réutilisent la grille et ne font aucune allocation.

### Plateformes et projectiles

Ces requêtes facultatives fonctionnent avec une grille C# ou une IntGrid LDtk. Chaque requête interprète les valeurs de sa propre grille. Pour combiner des murs pleins avec des plateformes à sens unique, utiliser une grille par comportement. Appliquer le mouvement horizontal sur la grille solide puis limiter la descente avec les deux grilles.

| Appel | Convention |
|---|---|
| `MoveYOneWay(x, y, width, height, dy, ignoreTop = -1)` | Renvoie un déplacement vertical signé. Seule la face supérieure des cases non vides arrête une descente qui la franchit. Une montée traverse ces surfaces librement. Pour descendre volontairement, passer dans `ignoreTop` la coordonnée Y de la surface en pixels dans le monde. La valeur par défaut (−1) teste toutes les surfaces. Une éventuelle plateforme plus basse reste active dans le même déplacement. |
| `HitsAlongPath(x0, y0, x1, y1)` | CCD d’un point contre une grille fixe de cases pleines. Renvoie `true` dès que le segment rectiligne entre l’ancienne et la nouvelle position rencontre une case occupée. Les deux positions sont incluses. Un point immobile teste sa propre case. |

Pour les déplacements courts sur une grille de 8 ou 16 pixels, le compilateur peut tester directement la seule rangée que les pieds peuvent atteindre. Si cette rangée correspond à `ignoreTop`, aucune lecture de case n’est nécessaire. Les déplacements plus longs conservent le balayage complet pour détecter les plateformes suivantes.

Au passage exact par un coin intérieur du trajet, le segment entre directement dans la case diagonale. Les deux cases latérales seulement effleurées sont ignorées. Sur une frontière verticale ou horizontale, le point appartient respectivement à la colonne de droite ou à la ligne du dessous. La CCD décrit un projectile ponctuel. Un projectile avec un rayon ou une hitbox étendue demanderait un balayage de sa forme.

Le compilateur génère un parcours 65816 pour les tirs entre cellules. Dans une même banque, la routine avance directement dans les données de collision. Si une IntGrid LDtk traverse plusieurs banques, la routine retrouve la rangée dans le répertoire ROM à chaque changement de ligne. Aucune copie de la carte en RAM n’est nécessaire. La recherche s’arrête à la première case occupée.

Mesures par appel dans Mesen, en ROM standard PAL, sur une grille de 34 × 34 cellules de 8 pixels. Chaque valeur est la médiane de huit appels instrumentés depuis le point (1, 4).

| Déplacement (X, Y) | Grille C# en RAM | IntGrid LDtk en ROM |
|---|---:|---:|
| (4, 0), même cellule | 0,25 ms | 0,26 ms |
| (16, 0), sans impact | 0,27 ms | 0,28 ms |
| (16, 16), sans impact | 0,45 ms | 0,47 ms |
| (64, 64), sans impact | 0,58 ms | 0,60 ms |
| (256, 256), sans impact | 1,12 ms | 1,14 ms |
| (256, 256), impact dans la cellule (1, 1) | 0,43 ms | 0,45 ms |

La durée dépend aussi de l’angle, de la taille des cellules et de la position des extrémités. Sur la même grille LDtk, un tir de (256, 137) sans obstacle prend 1,72 ms. Il prend 3,43 ms en partant un pixel à gauche de la carte. Pour les coordonnées extrêmes, le compilateur conserve les calculs sur toute la largeur d’un entier.

Sur cette grille LDtk, une boucle de douze tirs horizontaux de 16 pixels sans impact a pris 5,61 ms, soit 28 % du budget de 20 ms à 50 images par seconde. Cette mesure comprend le calcul des coordonnées et les requêtes de collision. Le rendu et l’audio sont exclus.

## IndexPool

`IndexPool` distribue des indices entiers pour accéder à des emplacements réutilisables. Le jeu choisit ce que contient chaque emplacement et réserve ses tableaux ou ses objets séparément. Un même indice peut ainsi désigner une position, une vitesse et un état dans trois tableaux distincts.

| Appel | Fonctionnement |
|---|---|
| `new IndexPool(capacity)` | Réserve la table à la création. Une capacité positive donne des indices de `0` à `capacity - 1`. Une capacité nulle ou négative crée un pool vide. La capacité est fixe. |
| `Acquire()` | Renvoie un indice disponible. Les indices neufs sont attribués dans l’ordre croissant. Les indices rendus sont prioritaires, en commençant par le dernier rendu. Quand le pool est plein ou vide de capacité, renvoie `-1` et conserve son état. L’indice `0` est valide. |
| `Release(id)` | Rend immédiatement l’indice disponible pour une nouvelle acquisition dans ce pool. Un indice hors limites, jamais attribué ou déjà libre est ignoré. |

### Cycle de vie

Créer le pool et les données associées au chargement. À chaque acquisition, vérifier `id >= 0` avant d’indexer les tableaux. Initialiser les données de l’emplacement, car elles peuvent provenir de son occupation précédente. Si `Acquire()` renvoie `-1`, le jeu choisit de reporter ou d’abandonner la demande.

Lors du retrait, terminer l’utilisation de l’emplacement puis appeler `Release(id)`. Les données restent en mémoire. Le jeu gère lui-même la liste des éléments à mettre à jour ou à dessiner. Chaque pool est indépendant. Un indice est un simple entier, valable uniquement pour le pool qui l’a attribué et jusqu’à sa libération. Après réattribution, un ancien détenteur qui rappelle `Release(id)` libérerait le nouvel occupant.

### Coût mémoire et temps de calcul

Sur la cible SNES actuelle, un pool de capacité positive N occupe **16 octets fixes, plus la table des emplacements** sur le tas WRAM. L’objet occupe 12 octets et l’en-tête du seul tableau alloué 4 octets. Jusqu’à 255 places incluses, chaque emplacement occupe un octet et la taille de la table est arrondie au nombre pair supérieur. Dès 256 places, la table occupe 2 × N octets. Un pool vide occupe 16 octets. Ajouter séparément le coût des données du jeu. La capacité doit tenir dans le tas disponible à la création. Comme pour les autres tableaux du SDK, un dépassement du tas déclenche l’arrêt de sécurité.

La création initialise le tableau en O(N). Ensuite, `Acquire()` et `Release(id)` effectuent un nombre borné d’opérations en O(1), quel que soit le nombre d’emplacements occupés. Ils ne font aucune allocation. Le compilateur lit les liens sur 8 ou 16 bits selon la capacité et transmet les références et les indices aux routines 65816 par registres. L’API conserve les indices C# de type `int`.

Mesures Mesen en ROM standard PAL. Un seul emplacement est libre, au dernier indice. Chaque série effectue 16 acquisitions et libérations successives du même emplacement. Les chiffres ci-dessous indiquent le temps moyen par paire dans la série médiane de huit séries, boucle et instrumentation comprises.

| Capacité | Tas WRAM du pool | Pool, acquisition et libération | Recherche depuis l’indice 0 dans un `byte[]`, puis libération |
|---:|---:|---:|---:|
| 12 | 28 octets | 0,11 ms | 1,08 ms |
| 64 | 80 octets | 0,11 ms | 5,08 ms |
| 300 | 616 octets | 0,12 ms | 23,25 ms |

La recherche linéaire est ici mesurée dans un cas défavorable. Elle peut trouver une place dès le premier indice sur une table peu remplie et demande moins de mémoire pour ses marqueurs. Le pool apporte surtout un coût prévisible à forte occupation. Face à une création répétée d’objets, il permet aussi de réutiliser leurs données **si le jeu les préalloue**. Le tas SNES du SDK ne récupère pas les objets abandonnés. Le pool n’accélère pas le mouvement, les collisions ou le dessin des éléments actifs.

## GameRandom

`new GameRandom(int seed = 1234)` crée un générateur indépendant avec huit octets d’état. Toutes les valeurs de graine de type `int` sont acceptées. Deux instances qui reçoivent la même graine puis les mêmes appels produisent la même suite. Pour varier les parties, le jeu peut fournir le nombre d’images écoulées avant le premier appui sur Start.

| Appel | Résultat |
| --- | --- |
| `rnd.Next(maxExclusive)` | Entier de 0 inclus à `maxExclusive` exclu. Renvoie 0 si la borne est nulle ou négative. |
| `rnd.Next(minInclusive, maxExclusive)` | Entier de `minInclusive` inclus à `maxExclusive` exclu. Renvoie `minInclusive` si l’intervalle est vide. |

Un intervalle vide conserve l’état. Chaque tirage sur un intervalle valide fait avancer la séquence, sans allocation. Pour une largeur qui est une puissance de deux, un seul échantillon suffit. Pour les autres largeurs, le générateur rejette les valeurs hors intervalle pour éviter un biais.

## CollisionGroup

Un groupe associe chaque identifiant à un rectangle aligné sur les axes. Toutes les coordonnées doivent utiliser le même repère. Les changements prennent effet immédiatement.

- `new CollisionGroup(capacity)` réserve en RAM 16 octets par emplacement, plus les en-têtes du groupe et du tableau. Les identifiants vont de zéro à `capacity - 1`. Tous les emplacements sont initialement vides.
- `Set(id, x, y, width, height)` ajoute un rectangle ou remplace celui de cet identifiant. `x` et `y` désignent le coin supérieur gauche. Une largeur ou une hauteur inférieure ou égale à zéro libère l’emplacement.
- `Remove(id)` libère l’emplacement pour une réutilisation immédiate. `Set` et `Remove` ignorent les identifiants hors du groupe.
- `int Find(x, y, width, height, start = 0)` cherche à partir de `start` inclus et renvoie le premier identifiant qui recouvre une partie de la surface demandée. Deux bords qui se touchent ne produisent aucun contact. Le résultat vaut `-1` en l’absence de contact, pour une surface vide ou pour un départ hors du groupe.

Pour parcourir plusieurs contacts, relancer la même recherche avec `start = id + 1` après chaque résultat. La recherche parcourt les emplacements dans l’ordre croissant et s’arrête au premier contact. Le coût dépend du nombre d’emplacements parcourus. Les requêtes et les déplacements ne font aucune allocation.

## FrameCadence

Une cadence répartit du travail sur plusieurs mises à jour du jeu. Elle démarre à la phase zéro et avance uniquement sur appel de `Advance()`.

- `new FrameCadence(interval)` fixe la durée du cycle en mises à jour. Avec `1`, le travail est dû à chaque mise à jour. Une valeur nulle ou négative désactive la cadence.
- `bool IsDue(int phase = 0)` indique si la phase demandée est active. Un identifiant positif ou nul est ramené à sa position dans le cycle. Avec un intervalle de deux, les identifiants pairs sont dus à la première mise à jour, les impairs à la suivante. Une phase négative renvoie `false`. Plusieurs lectures pendant la même mise à jour donnent le même résultat.
- `Advance()` passe à la phase suivante et revient à zéro à la fin du cycle. Appeler cette méthode une seule fois à la fin de la mise à jour, après avoir traité tous les objets qui partagent la cadence.

## Audio

- `void Initialize()` — Installe le pilote SPC700 et initialise les registres du mixage. Appelle cette méthode une fois avant le premier accès audio.
- `void WriteRegister(int register, int value)` — Envoie au pilote le numéro d’un registre S-DSP et une valeur sur un octet. Attend l’accusé de réception du SPC700.
- `void Play(int voice, int instrument, int pitch, int volume)` — Déclenche un son sur la voix 0 à 7. instrument vaut 0 pour l’onde intégrée ou le numéro d’un WAV importé. hauteur est le pas de lecture du DSP (4096 pour la fréquence d’origine, plage 0 à 16383). Un volume de 0 à 127 est appliqué aux deux canaux. Avec une musique, réserve la voix 7 aux effets.
- `bool Play(string path, int voice = 7, int pitch = 4096, int volume = 80)` — Joue un WAV par chemin relatif. Par défaut, la voix 7 est libre pendant la musique, la hauteur est celle du fichier et le volume vaut 80 sur 127. Renvoie `false` pour un descripteur d’un autre type.
- `bool Play(int voice, string fileName, int pitch, int volume)` — Joue le WAV désigné par son chemin relatif au projet. Les paramètres de lecture sont identiques à ceux de la surcharge numérique. Renvoie `false` pour un descripteur d’un autre type.
- `void StopVoices(int voiceMask)` — Envoie un arrêt aux voix indiquées par le masque. Le bit n sélectionne la voix n.

### Budget de RAM audio à la compilation

Quand la ROM installe le pilote audio, la ligne `Audio RAM:` de `dotnet build` indique les octets alloués sur 65 536 et les octets encore disponibles pour les échantillons. Le bilan compte la région réservée au pilote (alignement et mixeur facultatif inclus), les 1 024 octets du répertoire DSP, les échantillons compressés en BRR (instrument intégré compris), et les 576 octets réservés en bas de mémoire et dans la fenêtre IPL. Le SDK ne réserve actuellement aucun tampon d’écho. Les séquences MIDI sont lues en ROM. Les réservations effectuées par du code audio personnalisé ne sont pas analysées.

Si un échantillon ne tient plus dans la banque, le diagnostic indique le fichier concerné. Au moment du placement, il donne la taille BRR requise, la place encore disponible et le dépassement en octets.

### Banques audio par scène

Après `Audio.Initialize()`, `Audio.LoadBank("Sounds/Forest.audio.json")` arrête la séquence MIDI, vide les demandes de bruitage et coupe le DSP avant de remplacer la banque. Le chemin doit désigner un manifeste du projet. La méthode renvoie `false` pour un descripteur d’un autre type. Une ressource manquante ou une banque trop volumineuse produit une erreur à la compilation.

Le manifeste est un tableau JSON de chemins WAV relatifs au dossier du manifeste, par exemple `["Flute.wav", "Effects/Jump.wav"]`. Inclure également les WAV associés au MIDI par son fichier `.bank.json`. Les séquences MIDI restent en ROM. Les échantillons référencés qui ne figurent dans aucun manifeste sont communs à toutes les banques et sont disponibles dès l’initialisation. Un même WAV peut appartenir à plusieurs banques. Le numéro de chaque échantillon reste stable dans la ROM (255 WAV distincts maximum). Une entrée absente de la banque active produit du silence.

L’appel est synchrone. Le pilote standard reste en RAM audio. Le SDK transfère les entrées de répertoire nécessaires et les échantillons BRR par paquets de trois octets. Prévoir le transfert pendant une transition. Les volumes de groupe reprennent leur valeur initiale. Après le retour de la méthode, réappliquer les réglages souhaités et appeler `Music.Play` pour démarrer la musique de la scène. Avec la ROM PAL de test, Mesen mesure environ 30 ms pour la banque contenant un WAV de 1 152 octets BRR et 112 ms pour celle contenant un WAV de 4 608 octets BRR, entre l’appel et son retour. Le bilan de compilation affiche séparément la banque initiale et chaque banque de scène.

### Volume de la musique et des bruitages

Après `Audio.Initialize()`, `Music.SetVolume(level)` règle les voix musicales. `SoundEffects.SetVolume(level)` règle la ou les voix réservées aux effets. Les deux groupes démarrent à 128. Les valeurs sont bornées entre 0 (muet) et 128 (volume initial). À 64, chaque canal reçoit la moitié de son amplitude initiale, arrondie vers le bas. Le réglage conserve le panoramique et agit sur les notes en cours et les suivantes. La lecture continue même à zéro.

Appelez ces méthodes au changement de volume. Le pilote SPC700 standard applique le gain sans mise à jour par image. Le compilateur inclut le mixeur quand la ROM utilise cette API. Les écritures DSP directes par `Audio.WriteRegister` contournent le mixeur.

Dans la ROM PAL de test, Mesen mesure environ 0,72 ms pour atténuer trois voix musicales, 0,38 ms pour couper une voix de bruitage et 0,59 ms pour rétablir les trois voix musicales. Sur un test de déclenchement séparé, le même bruitage à plein volume coûte 0,542 ms avec le pilote standard. Avec le mixeur, il coûte 0,583 ms avec la musique à 100 % et 0,579 ms avec la musique à 50 %, soit environ 0,04 ms de surcoût par déclenchement. Ces mesures incluent l’attente de la réponse du SPC700.

### Enveloppe matérielle par note

`Audio.PlayWithEnvelope(path, voice, attack, decay = 0, sustainLevel = 7, sustainRate = 0, pitch = 4096, volume = 80)` lance un WAV. Le DSP applique l’enveloppe dès le début de la note. Les valeurs sont des indices matériels. Une valeur d’enveloppe hors plage ou une ressource reconnue d’un autre type fait renvoyer `false` avant tout déclenchement.

| Paramètre | Plage | Effet |
|---|---:|---|
| `attack` | 0–15 | Vitesse de montée. 15 donne l’attaque la plus rapide. |
| `decay` | 0–7 | Vitesse de décroissance après le pic, jusqu’au seuil de maintien. |
| `sustainLevel` | 0–7 | Seuil de maintien, du plus bas au plus haut. |
| `sustainRate` | 0–31 | À zéro, le niveau se maintient. Au-dessus de zéro il décroît, plus vite pour les grands indices. |

`Audio.StopVoice(voice)` déclenche le relâchement matériel à vitesse fixe. La durée audible dépend aussi de la longueur et de la boucle du WAV. Le DSP fait évoluer le volume de manière autonome. Le jeu peut régler une attaque à chaque déclenchement sans appeler de méthode de mise à jour par image.

Mesure Mesen PAL avec le pilote standard, même voix, même WAV bouclé, même hauteur et même volume : 0,48 ms au déclenchement pour chacune des deux attaques (`attack = 15` : 10 198 cycles maîtres, `attack = 4` : 10 250), contre 0,53 ms avec `Audio.Play` en gain fixe (11 370 cycles). Avec les valeurs par défaut de décroissance et de maintien, le pilote standard transmet l’attaque et l’échantillon dans la même commande. Le déclenchement nécessite deux échanges avec le SPC700. Les autres réglages ADSR utilisent un troisième échange.

### Panoramique par voix

`Audio.PlayPanned(path, voice, pan, pitch = 4096, volume = 80)` déclenche le WAV sur une voix explicite (0 à 7). Les deux volumes sont appliqués avant le démarrage du son. `pan` va de −128 (gauche) à +128 (droite). Au centre (0), chaque canal reçoit le volume demandé. Entre le centre et un bord, le canal opposé est atténué linéairement, avec arrondi à l’entier le plus proche. Les valeurs au-delà des bords sont saturées. La méthode renvoie `false` pour une ressource reconnue d’un autre type.

`Audio.SetPan(voice, pan, volume = 80)` ajuste les volumes d’une voix en cours sans relancer la note. `Audio.StopVoice(voice)` envoie un key-off à cette seule voix. Utiliser une voix réservée aux effets pour conserver le mixage pendant un morceau. La prochaine attaque MIDI ou demande arbitrée sur la même voix réécrit ses volumes. Ces appels manuels ne modifient pas les priorités ni les demandes de `SoundEffects`.

Dans le test PAL avec musique active et deux voix réservées, les deux appels à `PlayPanned` prennent ensemble 0,78 ms au centre et 0,87 ms aux bords gauche et droit avec le pilote standard (16 674 et 18 414 cycles maîtres dans Mesen). La mesure inclut le déclenchement des sons. Un panoramique fixe ne nécessite aucun appel supplémentaire pendant leur lecture.

### Arbitrage des bruitages

Après `Audio.Initialize()`, appeler `SoundEffects.Request(path, priority = 0, protectFrames = 0, pitch = 4096, volume = 80)` pour chaque bruitage demandé, puis `SoundEffects.Update()` une fois en fin de logique de jeu, y compris les images sans demande. Par défaut, la voix 7 joue au plus une attaque par appel à Update. La plus haute priorité gagne, la première demande départage les égalités. Les demandes écartées sont abandonnées.

`protectFrames` réserve la voix pendant ce nombre d’appels suivants à Update. Seule une priorité strictement supérieure peut interrompre cette protection. Zéro autorise un nouveau son dès la prochaine image. La protection mesure une durée choisie par le jeu, indépendamment de la durée du WAV. À son expiration, le son continue jusqu’à sa fin ou son remplacement. `SoundEffects.Stop()` coupe toutes les voix réservées aux effets et annule la demande en attente et la protection. `Music.Stop()` libère les voix musicales. Les appels directs à `Audio.Play` et `Audio.StopVoices` gardent le contrôle matériel immédiat et contournent cet arbitrage.

Pour réserver deux voix, définir `<SnesSoundEffectVoices>2</SnesSoundEffectVoices>` dans le `PropertyGroup` du projet, ou compiler avec `-p:SnesSoundEffectVoices=2`. Le jeu conserve les mêmes appels. Les voix DSP 7 et 6 peuvent chacune démarrer un son par image. Le séquenceur MIDI utilise exclusivement les voix 0 à 5. Un accord de sept notes simultanées déclenche une erreur de compilation avec le chemin du MIDI et l’image concernée. La valeur par défaut est 1. `SoundEffects.VoiceCount` indique le nombre choisi à la compilation.

En mode deux voix, une demande occupe de préférence une voix disponible. Lorsque les deux sont protégées ou déjà attribuées dans l’image, seule une demande plus prioritaire que la plus faible peut la remplacer. Pour garder un son en cours pendant plusieurs images, spécifier `protectFrames`.

Mesures de référence dans Mesen sur la ROM de test PAL avec le pilote audio standard. Les durées incluent les appels à `Request`, l’appel à `Update` et, lorsqu’un son est retenu, son déclenchement sur le DSP.

| Travail effectué dans une image | Temps mesuré |
|---|---:|
| Un appel à `Update` au repos | 0,014 ms |
| Une demande et un déclenchement | 0,40 ms |
| Trois demandes de priorités 1, 3 et 2, un déclenchement | 0,60 ms |

Avec la musique active, sur la séquence PAL « saut + pièce, puis impact », le coût mesuré des seuls appels aux bruitages est de 0,028 ms au repos après initialisation, 0,82 ms pour lancer les deux sons et 0,47 ms pour remplacer le moins prioritaire. Sur le même trajet en mode une voix, les mesures sont respectivement de 0,014 ms, 0,53 ms (seule la pièce démarre) et 0,41 ms.

## Music

- `bool Play(string fileName, bool loop)` — Sélectionne le MIDI par son chemin relatif au projet, arrête la séquence précédente et prépare la lecture. repeter active la boucle. Renvoie true pour une séquence reconnue et false si le descripteur est d’un autre type.
- `void Stop()` — Coupe les voix actives de la séquence et remet la lecture à l’arrêt.
- `void Update()` — Envoie aux voix musicales (0 à 6 par défaut, 0 à 5 avec deux voix de bruitage) les événements arrivés à échéance selon l’horloge du SPC700. Appeler après chaque `WaitForFrame()`. Un appel tardif rattrape le temps écoulé, mais les attaques sont émises au moment de cet appel. Le compteur matériel du pilote standard boucle après 2,56 secondes. Pour une suspension prolongée, arrêter puis relancer la musique. Avec un pilote personnalisé `AudioDriver.spc`, le séquenceur conserve une avance d’une image par appel.

### Banque d’instruments MIDI

À côté de `theme.mid`, le fichier facultatif `theme.bank.json` associe les canaux MIDI aux échantillons. Le tableau contient de 1 à 16 objets dans l’ordre des canaux, à partir du canal 1. Chaque canal qui joue une note doit avoir une entrée. `Wave` est le chemin du WAV relatif au dossier du MIDI, dans le projet. `Root` est le numéro de note MIDI (0 à 127) qui joue le WAV à sa fréquence d’origine. En l’absence de banque, le séquenceur utilise l’onde intégrée. Le canal MIDI détermine le timbre. Le séquenceur attribue séparément une voix matérielle à chaque note, dans la limite de sept notes simultanées (six avec deux voix de bruitage) pour l’ensemble du morceau. Les changements de programme MIDI doivent conserver la valeur 0.

```json
[{"Wave":"instruments/flute.wav","Root":72}]
```

Le compilateur accepte un point de boucle WAV au format RIFF `smpl` (une boucle avant, entière et infinie). Il adapte les bornes à la fréquence du DSP et aux blocs BRR de 16 échantillons. La fin de note MIDI libère la voix. Les paramètres de synthèse et de relâchement propres à un éditeur musical restent distincts des données PCM du WAV.

Si la boucle ne conserve aucun bloc BRR complet après alignement, le diagnostic indique le fichier WAV, les deux indices source (fin incluse), la fréquence source et la longueur à 32 kHz avant alignement. Ajuster les bornes pour conserver au moins un bloc de 16 échantillons.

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

Chaque constante est une adresse entière en banque 00. Les noms figurent dans l’ordre des adresses. Pour un registre de DMA du canal n, ajoute `n << 4` à l’adresse du canal 0. Consulte le manuel matériel pour le sens de chaque bit et les restrictions de lecture et d’écriture. [Couverture et références matérielles](HARDWARE-COVERAGE.md)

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

## Tilemap

Carte de BG1 en mode 1. Les instances partagent BG1 et la même zone de VRAM. Les identifiants suivent l’ordre des dessins du PNG, de gauche à droite puis de haut en bas. Le premier dessin a l’identifiant 1. La valeur 0 désigne une case vide.

| Taille | Cases dans un écran de 256 pixels de large | Dimensions d’une page matérielle de 32 × 32 entrées | Capacité de la planche dans le SDK |
|---|---:|---|---:|
| 8 × 8 pixels | 32 | 256 × 256 pixels | 416 dessins |
| 16 × 16 pixels | 16 | 512 × 512 pixels | 96 dessins |

| Membre | Fonction |
|---|---|
| `Tilemap(int tileSize)` | Taille d’une tuile carrée en pixels, 8 ou 16. |
| `bool Load(string png, int screenCount)` | Charge l’atlas pendant le blanking et réserve de 1 à 16 écrans de 256 pixels de large. Les dimensions du PNG doivent être multiples de la taille de tuile. Renvoie `false` pour une configuration incompatible. |
| `void Draw(byte[,] map)` | Efface les pages réservées et écrit les identifiants du tableau en VRAM. L’ordre des indices est `[ligne, colonne]`. Chaque entrée en VRAM occupe deux octets. |
| `void SetTile(int col, int row, int id)` | Écrit une case en VRAM pendant le blanking. Accepte les identifiants de l’atlas, y compris ceux supérieurs à 255 en mode 8 × 8. |
| `void SetCamera(int pixels)` | Règle le défilement horizontal en pixels pendant le retour vertical. |
| `void SetCamera(int x, int y)` | Déplace BG1 en pixels sur les deux axes. La vue verticale de 224 pixels reste dans la hauteur du calque. La surcharge à un argument revient en haut. |
| `void ShowPage(int page)` | Sélectionne un écran de 256 pixels de large, numéroté à partir de zéro. |
| `bool LoadFont(string png)` | Charge pendant le blanking une police de 96 glyphes de 8 × 8 pixels commençant par un espace transparent. Renvoie `false` si la configuration est incompatible. En mode 16 × 16, la police utilise BG2 et limite la carte à dix écrans. |
| `void WriteText(int column, int row, string text)` | Écrit sur une grille de caractères de 8 pixels jusqu’au bord droit de la page. En mode 16 × 16, BG2 suit le défilement de BG1. |

## EditableTilemap

Une carte modifiable conserve ses tuiles en RAM ou associe une table de modifications à un calque en ROM. On peut la lire et la modifier avant son premier affichage, pendant son affichage ou pendant qu’une autre carte occupe BG1.

Les appels utilisent des coordonnées en tuiles dans l’ordre `(colonne, ligne)`. La première tuile de l’atlas porte l’identifiant 1. Avec un tableau `byte[,]`, les identifiants sont limités à 255. Avec LDtk, les remplacements peuvent utiliser les identifiants de l’atlas que l’importateur a conservés pour le calque.

| Membre | Fonction |
|---|---|
| `new EditableTilemap(png, tileSize, cells)` | Utilise directement le tableau C# `byte[ligne, colonne]` fourni. Les cases mesurent 8 ou 16 pixels de côté. La carte résidente accepte 1 à 32 lignes et jusqu’à 4096 pixels de large. |
| `new EditableTilemap(layer, capacity)` | Utilise un `LdtkLayer` comme source et réserve `capacity` entrées en RAM (entier positif ou nul). Chaque entrée représente une case distincte. |
| `bool SetTile(col, row, id)` | Enregistre l’identifiant de tuile, ou zéro pour effacer. Si la carte est affichée, met aussi à jour la case résidente en VRAM. Dans ce cas, appeler pendant le retour vertical ou le blanking forcé. Renvoie `false` pour une case ou un identifiant invalide, ou si une nouvelle case dépasse la capacité. |
| `int GetTile(col, row)` | Lit l’identifiant courant, modifications incluses. Renvoie zéro pour une case vide ou hors limites. |
| `bool Draw()` | Pendant le blanking forcé, charge la carte sur BG1 à l’origine et affiche son état courant. Renvoie `false` si le chargement échoue. |
| `SetCamera(x, y = 0)` | Fait défiler la carte affichée et restaure les modifications des bandes entrantes. Appeler au début du retour vertical ou pendant le blanking forcé. |

Pour une carte C#, chaque modification écrit dans le tableau fourni. Pour LDtk, chaque entrée réservée utilise 16 octets hors en-tête. Modifier à nouveau une case réutilise son entrée. La recherche parcourt les entrées utilisées. Le défilement les parcourt quand la fenêtre de tuiles change et réécrit celles des bandes nouvellement affichées. Les modifications restent disponibles pendant la durée de vie de la carte en RAM.

Pour une collision dépendant d’une case modifiable, lire `GetTile(col, row)` ou mettre à jour la grille de collision après une écriture réussie. Les tags de `LdtkLayer.HasTag` décrivent le calque d’origine.

Redessiner la même instance avec `Draw()` conserve ses modifications. Au redémarrage de la ROM, le jeu retrouve ses données initiales. Une conservation entre deux parties nécessite une sauvegarde gérée par le jeu.

## ActiveArea

Index de rectangles en coordonnées monde. Un objet devient actif dès qu’il recouvre au moins un pixel de la fenêtre. Les bords droit et inférieur sont exclus. Une fenêtre de largeur ou de hauteur inférieure ou égale à zéro est vide.

- `new ActiveArea(capacity)` réserve les tableaux en RAM une fois. Les identifiants disponibles vont de 0 à `capacity - 1`.
- `Set(id, x, y, width, height)` enregistre ou déplace un rectangle de dimensions positives. `Remove(id)` le retire. La sélection courante reste lisible jusqu’au prochain appel à `SetActiveArea`.
- `SetActiveArea(x, y, width, height)` applique les changements en attente et calcule la sélection pour cette fenêtre, en pixels. Une marge autour de l’écran permet d’activer les objets avant leur apparition.
- `ActiveCount` et `GetActiveId(i)` donnent les identifiants actifs. Les indices vont de zéro à `ActiveCount - 1`. Leur ordre peut changer entre deux requêtes. Utiliser l’identifiant pour retrouver l’état de l’objet.
- `ExitedCount` et `GetExitedId(i)` donnent les identifiants qui étaient actifs et ont quitté la sélection, y compris après un retrait. Les indices vont de zéro à `ExitedCount - 1`. Chaque requête remplace la liste des sorties. Le jeu décide quand dessiner ou masquer les sprites correspondants.

Les requêtes réutilisent les tableaux réservés à la construction. Le SDK maintient quatre listes triées, une par bord des rectangles. Le suivi vertical ajoute deux listes et leurs deux tableaux d’indices, soit 16 octets par identifiant de capacité, hors en-têtes. Quand un bord change de position, seuls les voisins qu’il dépasse changent de rang.

Entre deux fenêtres de même taille qui se recouvrent, le SDK suit les bords franchis sur les deux axes. En diagonale, il teste les entrées contre la fenêtre finale. Après un changement des bornes verticales d’un objet, le défilement suivant sur cet axe retrouve ses positions de recherche dans les listes triées. Une nouvelle inscription, un changement de taille de la fenêtre ou un déplacement vers une fenêtre disjointe entraîne un recalcul de la sélection.

Les coordonnées couvrent toute la plage des entiers signés de 32 bits. Si un rectangle ou la fenêtre dépasse `int.MaxValue` sur un axe, la requête parcourt les identifiants enregistrés pour comparer leurs bornes.

## Import LDtk

Le compilateur lit le fichier `.ldtk` et le PNG référencé par le tileset pendant `dotnet build`. Le niveau doit être inclus dans le fichier projet LDtk. Les chemins sont relatifs au projet C# et les identifiants respectent la casse.

### LdtkBackground

Compose à la compilation un ou plusieurs calques sur un BG du mode 1. La clé littérale suit la forme `chemin.ldtk#niveau/BG1:CalqueA,CalqueB`. Choisir BG1, BG2 ou BG3. Les noms sélectionnent les calques. Leur ordre dans LDtk détermine la superposition. Chaque calque peut utiliser sa propre planche. Le compilateur applique les retournements et les décalages de calque aux tuiles peintes ou générées par les règles, puis assemble leurs pixels visibles dans les limites du niveau. La transparence des PNG est binaire. Les tuiles et calques dessinés utilisent une opacité de 100 %.

| Membre | Fonction |
|---|---|
| `LdtkBackground(string resource)` | Ouvre le groupe visuel décrit par la clé. |
| `Width`, `Height` | Dimensions du niveau en pixels. |
| `bool Draw()` | Charge graphismes, palette et fenêtre initiale pendant le blanking forcé. Charger BG1 en premier, puis les autres plans. Activer les plans souhaités avec `Ppu.SetMainScreenLayers`. Renvoie `false` en cas de conflit avec l’allocation du terrain ou de la police. |
| `SetCamera(int x, int y = 0)` | Positionne ce groupe indépendamment en pixels. Les coordonnées sont bornées au niveau. Les transferts de bords utilisent le canal DMA 1. Appeler au VBlank, ou pendant le blanking forcé pour un saut de plusieurs écrans. |

Chaque BG possède une fenêtre de 64 × 32 caractères matériels de 8 × 8 pixels. Les motifs identiques du résultat final partagent une entrée graphique. La carte en ROM utilise deux ordres de lecture pour le défilement, soit quatre octets par case de 8 × 8 plus les index, dans la limite de la cartouche. La taille maximale du niveau est de 8 192 pixels par axe.

| Plan | Caractères distincts hors case vide | Couleurs opaques par groupe | Graphismes / carte (adresses VRAM en mots) |
|---|---:|---:|---|
| BG1 | 511 | 6 palettes de 15 | `$2000` / `$4000` |
| BG2 | 127 | 15 | `$6000` / `$6800` |
| BG3 | 127 | 3 | `$7800` / `$7000` |

Sur BG1, le compilateur attribue une palette à chaque case finale de 8 × 8 pixels. Deux planches peuvent utiliser chacune 15 couleurs différentes. En cas de superposition, le compilateur compte les couleurs au format SNES encore visibles dans la case, après application de tous les calques. Les pixels masqués et la transparence ne consomment aucune des 15 couleurs opaques. Le SDK réserve les palettes 1 et 3 à 7 à BG1.

Un dépassement bloque la compilation avec `SNES001`. Le diagnostic indique le fichier LDtk, le niveau, le fond, les noms des calques du groupe, la case matérielle de 8 × 8 et son coin supérieur gauche en pixels depuis l’origine du niveau. Par exemple, la case `(5,3)` commence au pixel `(40,24)`, même pour un calque LDtk en 16 × 16. Le message précise le nombre de couleurs visibles et la limite. Pour corriger la case, réduire le nombre de teintes visibles à cet endroit ou modifier le recouvrement.

Le compilateur distingue également les limites du groupe entier. Sur BG1, il signale la case qu’il ne parvient pas à ranger dans les six palettes disponibles. Sur BG2 et BG3, le groupe partage une palette de respectivement 15 ou 3 couleurs opaques. Le diagnostic localise la case qui fait dépasser ce total lors du parcours de gauche à droite et de haut en bas.

Un plan matériel affiche un seul groupe à la fois. Les couleurs et les caractères sont des budgets communs à tous les calques du groupe. Les tags et les identifiants de tuiles restent accessibles sur le calque source avec `LdtkLayer`, selon les limites de cet import.

### LdtkIntGrid

Pour `TagGrid`, les calques `Tiles` fournissent les tuiles peintes et les calques `IntGrid` ou `AutoLayer` fournissent les tuiles générées par les règles LDtk. La limite est de 1 024 cases par axe. Le compilateur signale tout tag demandé qui est absent des planches sélectionnées. Un tag comme `PassThrough` sert de filtre lors de l’import. Le jeu choisit sur quels axes et dans quel sens il interroge la grille.

`new LdtkIntGrid("chemin.ldtk#niveau/TagGrid:Terrain,Deco:Solid,PassThrough")` ouvre une grille binaire préparée à la compilation. Une case vaut 1 si la tuile supérieure d’au moins un des calques sélectionnés porte un des tags demandés. Les autres cases valent 0. Les calques doivent partager les mêmes dimensions et la même taille de case, avec un décalage nul. Cette grille peut être passée directement à `CollisionGrid`.

`new LdtkIntGrid("chemin.ldtk#niveau/IntGrid:Calque")` ouvre les valeurs entières d’un calque IntGrid, y compris sans tileset. `Rows` et `Columns` donnent les dimensions de la grille. `CellSize` donne le côté d’une case en pixels (zéro si la métadonnée est absente). `GetValue(row, column)` lit la valeur LDtk de la case en ROM et renvoie zéro pour une case vide ou hors limites. Les valeurs de 0 à 255 utilisent un octet par case. Au-delà, la grille utilise deux octets par case, jusqu’à 65 535. Les coordonnées sont locales au calque.

### LdtkLayer

Importe un calque **Tiles** peint à la main (`gridTiles`) ou le résultat des règles d’un calque **IntGrid** ou **AutoLayer** associé à un tileset (`autoLayerTiles`). LDtk applique les règles à l’enregistrement du projet. Le compilateur utilise les tuiles ainsi obtenues, y compris leurs retournements horizontaux et verticaux. Une cellule IntGrid dont les règles ne produisent aucune tuile reste vide pour `GetTile` et `HasTag`.

La grille accepte des tuiles de 8 ou 16 pixels et un atlas sans marge ni espacement. Le décor peut atteindre 8 192 pixels sur chaque axe, dans la limite de la capacité de la cartouche. Les tuiles doivent être alignées sur la grille et leur opacité réglée à 100 %. En cas de superposition, la tuile supérieure doit couvrir tous les pixels visibles des tuiles inférieures après retournement. C’est son identifiant et ses tags que lit le SDK. Les diagnostics localisent les cases en pixels depuis l’origine du calque.

Le compilateur extrait du PNG les tuiles placées dans le calque après application des règles et résolution des superpositions. BG1 peut en charger 96 distinctes en 16 × 16 ou 416 en 8 × 8, avec une palette commune de 15 couleurs opaques et une couleur transparente. Les répétitions et les retournements réutilisent le même emplacement en VRAM. Les autres cases du PNG ne consomment ni emplacement ni couleur pour ce calque. Le PNG source peut contenir jusqu’à 16 777 216 pixels.

| Membre | Fonction |
|---|---|
| `LdtkLayer(string resource)` | Ouvre un calque avec la clé `chemin.ldtk#niveau/calque`. |
| `Rows`, `Columns`, `TileSize` | Nombre de lignes et de colonnes en tuiles, puis côté d’une tuile en pixels. |
| `Map` | Instance de `Tilemap` associée au calque. |
| `bool Draw()` | Charge les graphismes utilisés par ce calque et initialise BG1 pendant le blanking forcé. Renvoie `true` si le chargement réussit. |
| `Map.SetCamera(x, y)` | Positionne la vue de 256 × 224 pixels dans le monde. Les coordonnées sont en pixels. Appeler au début du VBlank pour le défilement, ou pendant le blanking forcé pour une téléportation. La surcharge `SetCamera(x)` utilise `y = 0`. |
| `int GetTile(int row, int column)` | Renvoie le numéro de la tuile dans la planche LDtk, augmenté de 1. Une case vide ou hors limites renvoie 0. La grille en ROM utilise un octet par case jusqu’à 255 tuiles distinctes, puis deux octets. |
| `Map.SetTile(col, row, id)` | Réutilise une tuile chargée par le calque avec le même identifiant que `GetTile`. La valeur 0 efface la case. Un identifiant absent du calque est ignoré. Les collisions continuent de lire les données du niveau en ROM. |
| `bool HasTag(int row, int column, string tag)` | Indique si la tuile porte la valeur d’énumération `tag`. Renvoie `false` pour un tag inconnu ou une case vide ou hors limites. |

Les indices de ligne et de colonne commencent à zéro. Les tags proviennent de l’énumération locale associée au tileset dans **Enum for tile marking**. Les associations sont stockées en ROM par tuile du tileset. Une tuile peut porter plusieurs tags.

Un calque de 32 rangées ou moins et de 4 096 pixels de large au maximum réside en VRAM. Au-delà de cette largeur, le SDK charge les colonnes entrantes. Au-delà de 32 rangées, il garde une fenêtre circulaire en VRAM sur les deux axes. Quand la caméra franchit une limite de tuile, seules les cases qui entrent dans la vue sont transférées. Un déplacement diagonal transfère les coins une seule fois. Un déplacement de plusieurs écrans recharge la vue de destination. Pour un grand saut, activer le blanking forcé avant l’appel, puis réafficher le décor au VBlank suivant.

Pour une carte haute, le compilateur prépare les entrées BG1 en ROM par lignes et par colonnes (quatre octets par case au total pour ces deux copies, en plus de la grille logique et des index). Le SDK utilise le canal DMA 1. `Map.SetTile` conserve les modifications visuelles lors des allers-retours. Les lignes et colonnes modifiées sont copiées en RAM à la première écriture, avec deux octets par entrée et un index de quatre octets par ligne ou colonne. Un calque qui défile uniquement par colonnes réserve seulement l’index et les copies de colonnes. Rappeler `Draw()` pendant le blanking forcé restaure le terrain d’origine et réutilise cette mémoire. `GetTile` et `HasTag` lisent toujours le niveau LDtk en ROM. `Map.LoadFont` renvoie `false` pour ce mode de chargement.

### LdtkEntities

La collection regroupe les instances de tous les calques **Entities** d’un niveau, dans l’ordre importé. Les coordonnées désignent le pivot en pixels depuis l’origine du niveau, décalage du calque inclus. Les indices commencent à zéro.

| Membre | Résultat |
|---|---|
| `LdtkEntities(string level)` | Ouvre la collection du niveau avec la clé `chemin.ldtk#niveau`. |
| `int Count` | Nombre total d’instances. |
| `Get(string identifier)` | Première instance de la définition nommée, ou `null`. |
| `GetAll(string identifier)` | Nouveau tableau `LdtkEntity[]` des instances de la définition nommée, vide si aucune ne correspond. |
| `GetAll()` | Nouveau tableau `LdtkEntity[]` de toutes les instances, vide si le niveau n’en contient aucune. |
| `GetAt(int index)` | Instance à l’indice indiqué, ou `null` hors limites. |
| `Find(string identifier, int startIndex = 0)` | Indice de la première correspondance à partir de `startIndex` inclus, ou −1. |
| `GetX(int index)`, `GetY(int index)` | Coordonnée du pivot lue en ROM, ou 0 hors limites. |
| `GetPosition(string identifier, int fallbackX = 0, int fallbackY = 0)` | Objet `LdtkPosition` contenant `X` et `Y` de la première correspondance, ou les coordonnées de repli. |
| `Resolve(LdtkEntityRef reference)` | Instance désignée dans cette collection, ou `null` si la référence est nulle ou la cible absente. |

Chaque appel à `GetAll` alloue le tableau et les objets retournés en WRAM. Les lectures par indice avec `Find`, `GetX` et `GetY` accèdent directement aux placements en ROM.

### LdtkEntity

Les champs publics `X` et `Y` contiennent les coordonnées du pivot en pixels. Les accesseurs identifient les champs personnalisés par leur nom exact (`name`). Le paramètre facultatif `index` vaut −1 pour un champ scalaire et commence à zéro pour un élément de tableau. En cas de champ absent, de valeur nulle, de type incompatible ou d’indice invalide, les méthodes qui acceptent `fallback` renvoient cette valeur. Les autres accesseurs d’objets renvoient `null`.

| Type LDtk | Signature | Valeur |
|---|---|---|
| Integer | `int GetInt(string name, int fallback = 0, int index = -1)` | Entier signé de 32 bits. |
| Boolean | `bool GetBool(string name, bool fallback = false, int index = -1)` | Booléen. |
| Float | `int GetFloatBits(string name, int fallback = 0, int index = -1)` | Bits IEEE 754 simple précision. |
| Float | `int GetFixed16(string name, int fallback = 0, int index = -1)` | Virgule fixe signée Q16.16. Renvoie le repli en cas de dépassement. |
| String, Multilines | `string GetString(string name, string fallback = null, int index = -1)` | Texte UTF-8 conservant les sauts de ligne. |
| Color | `int GetColor(string name, int fallback = 0, int index = -1)` | Entier RVB au format `0xRRGGBB`. |
| Enum | `string GetEnum(string name, string fallback = null, int index = -1)` | Identifiant de la valeur. |
| File path | `string GetFilePath(string name, string fallback = null, int index = -1)` | Chemin enregistré dans LDtk. |
| Point | `LdtkPoint GetPoint(string name, int index = -1)` | `X`, `Y` en cases de grille. |
| Tile | `LdtkTile GetTile(string name, int index = -1)` | `TilesetUid` et rectangle `X`, `Y`, `Width`, `Height` en pixels dans le tileset. |
| Entity ref | `LdtkEntityRef GetEntityRef(string name, int index = -1)` | Identifiants `EntityIid`, `LayerIid`, `LevelIid`, `WorldIid`. |
| Array | `int GetArrayLength(string name)` | Nombre d’éléments, valeurs nulles comprises. Renvoie 0 pour un champ scalaire ou absent. |

## Ressources

Les PNG sont référencés par leur chemin relatif au projet. Un PNG situé à la racine ou directement dans `Resources` est également accessible par son nom de fichier.

Les projets existants peuvent conserver les dossiers `Ressources`, `Assembleur`, `Programmes` et `Cartouches`. Le compilateur les lit comme leurs équivalents `Resources`, `Assembly`, `Programs` et `Cartridges`. Il accepte aussi les anciens noms de fichiers `ProgrammeAudio.spc` et `DonneesPuce.bin`. Si les deux versions d’un même fichier facultatif sont présentes à la racine du jeu, `AudioDriver.spc` et `ChipData.bin` ont priorité.

| Fichier du projet | Préparation et utilisation |
|---|---|
| `Resources/*.png` | PNG non entrelacé, RGB/RGBA 8 bits ou indexé. Largeur et hauteur multiples de 8, au plus 65 536 pixels. Utilise une transparence binaire et jusqu’à 15 couleurs opaques après conversion en couleur 15 bits. Un PNG à la racine du jeu est aussi accepté. |
| `Resources/*.txt` | Jusqu’à 32 lignes de 32 caractères ASCII imprimables. Produit un fichier `.map` de même nom, une carte de 2 048 octets. Charge séparément les tuiles de la police, dans l’ordre ASCII à partir de l’espace, et configure la couche de fond pour afficher la carte. |
| `Resources/*.bin` | Données brutes de 1 à 32 768 octets inclus. Au-delà, le diagnostic indique le fichier, sa taille en octets, la limite par ressource ROM et le dépassement exact. Obtiens leur adresse avec `[RomResource(fileName)]` et lis-les avec `Bus.Read8`, ou transfère-les par DMA. |
| `*.wav` | WAV PCM mono 16 bits à 22 050, 32 000 ou 44 100 Hz. Le compilateur rééchantillonne les sources à 22 050 et 44 100 Hz vers 32 000 Hz avant l’encodage BRR. Les WAV directement sous `Audio/` conservent leurs indices à partir de 1 dans l’ordre ordinal des noms. Les WAV des autres dossiers sont inclus sur référence et accessibles par chemin. L’instrument 0 est réservé à l’onde intégrée. L’ensemble doit tenir en RAM audio. |
| `*.mid`, `*.midi` | MIDI 0 ou 1 en ticks par noire. Exporte les notes et le tempo avec le programme 0, au plus sept notes simultanées (six avec deux voix de bruitage) et des fins de notes explicites. Le compilateur convertit les durées pour la région choisie. |

## Attributs

Ces deux attributs décrivent une méthode au compilateur de ROM. Leur argument est un littéral de chaîne.

| Déclaration | Effet dans la ROM |
|---|---|
| `[RomResource(string fileName)]` sur une méthode `static int` sans paramètre | Un appel fournit l’adresse de la ressource sur le bus. Le nom est accessible dans la propriété en lecture seule `FileName` de `RomResourceAttribute`. |
| `[Routine65816(string symbol)]` sur une méthode `static void` sans paramètre | Un appel exécute la routine assembleur portant ce symbole. La propriété en lecture seule `Symbol` appartient à `Routine65816Attribute`. |

Les ressources PNG génèrent les suffixes `.tiles` (tuiles) et `.pal` (palette).

Les fichiers `Assembly/*.asm` sont liés au code 65816. Une routine appelée par attribut entre et sort avec A, X et Y sur 16 bits, DBR et page directe à zéro, et retourne par RTS. Un gestionnaire d’interruption doit préserver les registres et retourner par RTI. Les programmes destinés à un autre processeur vont sous `Programs/*.asm` et sont assemblés séparément avec Asar. [Interruptions et modes vidéo](../Examples/VideoModes) · [Programme pour le Super FX](../Tests/Hardware/SuperFXCartridge)

## Compilation

Le compilateur reconnaît les suites d’opérations courantes sur les `int` et génère directement les instructions 65C816 pour copier, additionner, soustraire ou comparer leurs valeurs. Il peut aussi lire ou écrire directement le champ d’une propriété simple. Un accesseur qui exécute du code supplémentaire conserve ce comportement. Les calculs et les comparaisons conservent leur précision de 32 bits.

Lorsqu’une condition teste si un champ entier vaut zéro, le compilateur peut tester directement ses deux mots de 16 bits. De même, une valeur lue dans un tableau d’entiers de 32 bits peut servir directement à une affectation ou à une comparaison. Ces deux cas évitent un aller-retour par la pile. La lecture du tableau conserve les contrôles de référence et d’indice.

Pour une incrémentation ou une décrémentation de champ reconnue, le compilateur réécrit le mot de poids fort uniquement en cas de retenue ou d’emprunt. Par exemple, passer de 65 535 à 65 536 modifie les deux mots, tandis que passer de 10 à 11 modifie seulement le mot de poids faible.

Pour les conversions entre pixels et cellules, le compilateur utilise des décalages ou des masques dans les cas courants de multiplication, de division ou de reste par 8 ou 16. Ces optimisations s’appliquent aussi quand la taille de cellule est connue seulement à l’exécution.

Dans le fichier `.csproj` du jeu, les propriétés suivantes vont dans `<PropertyGroup>`. Le paquet NuGet ajoute lui-même la cible qui génère la ROM après la compilation C#.

| Propriété | Valeur par défaut | Utilisation |
|---|---|---|
| `SnesTitle` | `SNESCS` | Titre ASCII dans l’en-tête, jusqu’à 21 caractères. Le nom du fichier de sortie suit le nom de l’assembly du projet. |
| `SnesRegion` | `NTSC` | Choisis `PAL` ou `NTSC`. Un déplacement exprimé en pixels par image dépend de la cadence de la console. |
| `SnesCartridge` | `Standard` | Choisit le profil de cartouche. La liste présente les cartes mémoire, les coprocesseurs et les opérations effectivement testées pour chacun. [Profils et couverture matérielle](HARDWARE-COVERAGE.md) |
| `SnesCode` | Sélection automatique | `MultiBanque` force le placement du code sur plusieurs banques. Une méthode individuelle doit tenir dans 32 Kio. |

### Choisir entre Standard et FastROM

`Standard` est le profil LoROM par défaut. Utilisez-le si la vitesse de lecture prise en charge par la cartouche est inconnue. Le profil facultatif `LoROM-FastROM` convient aux émulateurs qui reproduisent les accès FastROM, comme Mesen, et aux cartouches physiques dont le fabricant confirme la compatibilité FastROM pour le modèle utilisé.

Pour essayer FastROM sur une compilation, depuis le dossier du jeu :

```sh
dotnet build -p:SnesCartridge=LoROM-FastROM
```

Pour conserver ce choix, ajoutez la propriété au groupe `<PropertyGroup>` du projet :

```xml
<SnesCartridge>LoROM-FastROM</SnesCartridge>
```

Supprimez la propriété ou donnez-lui la valeur `Standard` pour retrouver le réglage par défaut. Pour comparer les deux ROM, copiez la première sous un autre nom avant de compiler la seconde : la sortie conserve le même nom.

Le choix se fait à la compilation et s'applique au jeu entier. Le compilateur renseigne l'en-tête LoROM rapide et génère le code de démarrage qui active `MEMSEL` et transfère l'exécution vers le miroir rapide de la ROM. Les lectures du processeur dans cette zone prennent moins de temps. Le gain dépend de la part de ces lectures dans le travail de chaque image. La RAM et les limites d'affichage des sprites gardent leurs caractéristiques habituelles.

### Erreurs de compilation

Quand ton code utilise une construction C# que la Super NES ne peut pas exécuter, par exemple `System.Console.WriteLine` ou un `float`, l'erreur indique le fichier et la ligne concernés :

```text
Enemy.cs(9,13): error SNES010: Fonction .NET non disponible sur Super NES : Console.WriteLine (Enemy.Update, IL_0019, call)
```

VS Code, Rider et Visual Studio soulignent la ligne et ouvrent le fichier au clic. La fin du message, entre parenthèses, donne la méthode et la position de l'instruction dans le code compilé. Chaque famille d'erreurs a son code :

| Code | Cause | Solution habituelle |
| --- | --- | --- |
| `SNES010` | Fonction .NET : `Console`, `Math`, `File`… | Outils du SDK, ou calcul écrit avec un `if` |
| `SNES011` | `float`, `double`, `decimal`, `long`, `ulong` | `int`, et [Subpixel](#subpixel) pour les déplacements fins |
| `SNES012` | Type non disponible : `List<T>`, `Random`, `char`, `struct`, interface… | Tableau de taille fixe, [GameRandom](#gamerandom), classe, méthode `virtual` |
| `SNES013` | Lambda, `Func`, `Action`, événement | Appel direct d'une méthode |
| `SNES014` | `try`, `catch`, `finally`, `using` | Vérifier les cas d'erreur avec des `if` |
| `SNES015` | Méthode qui s'appelle elle-même | Boucle `for` ou `while` |
| `SNES016` | Texte construit pendant le jeu : `+`, `$"…"`, `ToString()` | Texte fixe, puis `WriteNumber` ([Affichage numérique](#affichage-numérique)) |
| `SNES017` | Autre opération C# non traduite | Découper la ligne en étapes plus simples |
| `SNES018` | `Main` avec paramètres ou valeur de retour | `static void Main()` |
| `SNES002` | Autre construction refusée | Lire le message |

L'extension SnesCS pour VS Code explique chacun de ces codes au survol de la ligne soulignée et avec l'action rapide « Pourquoi cette erreur ? ».

Pour retrouver la ligne, le compilateur SnesCS lit les symboles de débogage du jeu. Ils sont produits par défaut en configuration Debug. Si le projet les désactive avec `<DebugSymbols>false</DebugSymbols>`, l'erreur `SNES001` donne seulement la méthode et la position dans le code compilé. Ce réglage peut produire un code légèrement plus compact : avec les symboles, le compilateur C# conserve certaines variables locales qu'il supprimerait sinon.

Les autres erreurs, comme une ressource introuvable ou trop grande, restent signalées par `SNES001` sur le fichier `.csproj` du jeu.

## Mémoire

Les tableaux à une ou deux dimensions de `byte`, `ushort` et `int` utilisent respectivement 1, 2 et 4 octets par élément. Un tableau rectangulaire ajoute huit octets de métadonnées. Les indices commencent à zéro. `GetLength(dimension)` renvoie la longueur de la dimension indiquée et `Length` le nombre total d’éléments. Les éléments numériques sont initialisés à zéro en l’absence d’initialiseur.

Après chaque compilation réussie, le compilateur écrit `snes-budget.json` dans le dossier intermédiaire du projet, par exemple `obj/Debug/net10.0/`. Toutes les tailles sont en octets :

| Champ | Contenu |
| --- | --- |
| `rom.used`, `rom.size`, `rom.limit` | Octets occupés dans la cartouche, taille de la ROM produite, taille maximale du profil de cartouche |
| `rom.parts` | Répartition de `rom.used` : `code`, `graphics`, `levels` (LDtk), `audio`, `text`, `other` |
| `variables` | Champs statiques, paramètres et variables locales en WRAM basse, et leur limite |
| `stack` | Pile matérielle de la chaîne d'appels la plus profonde depuis `Main`, et sa limite |
| `audio` | RAM audio de la banque la plus remplie sur 65 536 octets, et nombre de banques. Absent sans pilote audio |

Le tas des objets et la mémoire vidéo dépendent de ce que le jeu charge pendant la partie : le rapport ne les mesure pas. L'extension SnesCS pour VS Code affiche ce rapport sous forme de jauges.

Les objets et tableaux sont alloués sur le tas en WRAM à partir de `$7E2000`, sans ramasse-miettes. Un dépassement de capacité ou un indice hors limites déclenche l’arrêt de sécurité du runtime. La copie OAM occupe les adresses `$0200` à `$041F` de la WRAM basse. Les canaux DMA utilisés par le SDK sont le 0 pour l’OAM, le 1 pour la vidéo et le 3 pour S-DD1. [Profil C# et mémoire](../README.md#profil-c-et-mémoire)
