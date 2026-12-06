# Couverture matérielle de SnesCS 0.4.0

État des essais au 4 décembre 2026. **Mesen** désigne Mesen 2 sous Windows. **Snes9x** désigne le cœur libretro Snes9x 1.63 révision 204ea1c. Les résultats portent sur les opérations précisées dans les tableaux.

## Console standard

| Domaine | Fonction disponible | Preuve et portée |
|---|---|---|
| BG1 et défilement LDtk | Calque LDtk jusqu’à 8 192 pixels par axe selon la capacité de la cartouche. Transfert des rangées et colonnes entrantes et rechargement de la vue après un saut de caméra. | Sur un parcours PAL de 32 écrans avec tuiles de 16 pixels, Mesen a mesuré 2 960 mises à jour consécutives sans rafraîchissement manqué, demi-tours et réapparition compris. Le test NTSC en tuiles de 8 pixels contrôle aussi les entrées de VRAM et la fin des transferts pendant le VBlank. Sur deux cartes de 200 × 200 tuiles (8 × 8 et 16 × 16), le test Mesen contrôle les cases visibles et les registres de défilement pendant 1 000 déplacements par carte, puis vérifie la restauration de la carte. |
| CPU 5A22 / 65816 | 256 opcodes, modes d'adressage, branchements courts et longs, appels entre banques | 256 vecteurs d'encodage avec leurs opérandes. Les ROM exercent un sous-ensemble des instructions. Les timings de chaque opcode, les états M/X et les différences de révision demandent une campagne distincte. |
| Bus et mémoire | Accès C# huit bits à une adresse 24 bits, deux banques de WRAM accessibles, allocation d'objets, accès registre sans cache | Les tests échangent des données entre le C#, la WRAM, la PPU et les puces de cartouche. La WRAM basse est partagée avec l'allocateur et la pile. |
| Interruptions | Vecteurs natifs et d'émulation configurables, routines assembleur | Le banc PAL observe une IRQ verticale et un NMI répétés. Les autres vecteurs sont construits mais ne disposent pas tous d'un test d'exécution. |
| PPU | Modes 0 à 7, accès VRAM/CGRAM/OAM, sprites, matrices Mode 7, tuiles, scrolling, mosaïque, fenêtres et accès aux registres de mélange | **VideoModes** change réellement de mode avec R. Le test vérifie les huit valeurs, un motif rendu et deux bandes de luminosité distinctes dans chaque mode. **TheCrossing** utilise BG1 et OBJ ensemble. Les combinaisons de priorités, de fenêtres, de color math, d'entrelacement et de tailles OBJ ne sont pas toutes couvertes. |
| DMA et HDMA | Configuration des huit canaux, sélection du port B, sens, mode d'adressage et banque indirecte | DMA vers VRAM, CGRAM et OAM. HDMA direct sur la luminosité avec mesure de pixels. Les timings limites et les conflits de canaux restent à caractériser. |
| Audio | Chargement sur SPC700, source assembleur modifiable, communication, écriture des registres du S-DSP, huit voix adressables, import WAV en BRR, séquenceur MIDI 0/1 avec tempo, hauteurs et volumes | **TheCrossing** programme deux voix. Mesen observe les commandes KEY ON de la musique et de l'effet. Snes9x mesure une sortie PCM non silencieuse. Les réglages d'écho et tous les profils d'enveloppe ne disposent pas de tests acoustiques dédiés. |
| Manettes | 12 boutons, deux ports, quatre registres automatiques, strobe et lignes série brutes | Déplacements séparés, Start et R injectés dans Mesen. La lecture série est disponible pour écrire les protocoles d'accessoires. Les parcours souris, multitap, Super Scope et Justifier restent à valider avec leurs périphériques. |
| Régions | En-têtes NTSC et PAL, attente du rafraîchissement matériel | Le jeu fonctionne en NTSC. **VideoModes** fonctionne avec son en-tête PAL. Une durée exprimée en images varie avec la région. |
| ROM / SRAM | LoROM, HiROM, ExHiROM, ressources réparties en banques, appels longs, SRAM des profils concernés | Jeu sur plusieurs banques exécuté. Un projet de 55 méthodes a déclenché automatiquement le placement multibanque et renvoyé la valeur attendue dans Mesen. Bancs de lecture après écriture par deux miroirs SRAM LoROM et HiROM. En-tête étendu utilisé dans la sonde S-RTC. La persistance sur batterie réelle reste à vérifier. |
| Jeu complet | Titre, ennemis, collisions, son, victoire, défaite et redémarrage | Test automatisé de 1 800 images et mesure du tas. Les objets sont réutilisés entre deux parties. |

## Puces de cartouche

Le nom de la colonne **Profil** s'utilise comme valeur de la propriété MSBuild **SnesCartridge**. Les puces présentes dans le circuit d'une cartouche ont leurs propres protocoles. Les titres, cartes mémoire et micrologiciels reconnus varient entre émulateurs. Les sondes Snes9x utilisent son émulation haut niveau et le kit ne fournit aucun micrologiciel commercial.

| Profil | Vérification réalisée | Émulateur |
|---|---|---|
| SA1 | Le S-CPU installe le vecteur de reset, libère le SA-1 et lit le message 7 écrit par le second processeur. Le résultat fixe la position du sprite. | Mesen |
| SuperFX | Un programme assemblé pour le GSU charge 42 dans R0 et s'arrête. Le S-CPU attend en WRAM, récupère R0 et affiche le sprite à X = 106. | Mesen |
| OBC1 | Écriture dans l'objet 7 via le port OBC1, puis lecture à l'adresse calculée par la puce. | Mesen |
| CX4 | Écriture dans un registre du Cx4 et relecture via son miroir. La sonde porte sur l'interface registre. | Mesen |
| SDD1 | Sélection de banque et décompression par DMA vers la WRAM. Les 16 octets obtenus sont comparés entre Mesen et Snes9x. | Mesen |
| SPC7110, SPC7110-RTC | La puce calcule 6 × 7 et décompresse un bloc en mode 0. La ROM contrôle les 16 octets du résultat. Le second profil déclare aussi la RTC-4513. Les commandes de l'horloge et les autres modes de décompression restent à tester. | Mesen |
| DSP1 | Multiplication fractionnaire donnant 42. | Snes9x |
| DSP2 | Multiplication de deux mots. | Snes9x |
| DSP3 | Conversion d'une coordonnée 2D en index linéaire après réglage des dimensions. | Snes9x |
| DSP4 | Multiplication par le protocole de commande sur deux octets. | Snes9x |
| ST010 | Commande de multiplication et lecture du résultat en RAM partagée. | Snes9x |
| ST011 | Réaction de la RAM de réponse à la commande 4 dans le modèle haut niveau de Snes9x. | Snes9x |
| ST018 | Réponse $81 à une séquence de commande. Le modèle haut niveau de Snes9x peut également renvoyer $81 au repos. Cet essai ne prouve pas l'exécution du micrologiciel ARM. | Snes9x |
| SRTC | Protocole de lecture de l'horloge, délimiteur et chiffre des secondes. | Snes9x |

Le profil **Standard** désigne la LoROM de base. Le profil facultatif **LoROM-FastROM** active les accès ROM rapides. Le test SDK vérifie l’en-tête et exécute la ROM dans Mesen. Voir [le réglage FastROM et le matériel compatible](SDK.md#choisir-entre-standard-et-fastrom). Les autres profils sans coprocesseur sont **HiROM**, **ExHiROM**, **LoROM-SRAM** et **HiROM-SRAM**. Le kit sait produire les en-têtes et appeler les interfaces ci-dessus. Il reste à écrire des tests par commande et des exemples plus poussés, notamment le tracé de polygones du Super FX, les opérations du Cx4, les transferts SA-1, les autres flux de décompression S-DD1/SPC7110 et les variantes des DSP. Les systèmes Super Game Boy, Satellaview, les accessoires spécialisés et les cartes non officielles n'ont pas de chaîne de validation dans cette version.

## Refaire une mesure

Pour le SA-1, compile [Tests/Hardware/SA1Cartridge](../Tests/Hardware/SA1Cartridge) et passe la ROM et **verify.lua** à Mesen, ou utilise `Scripts\Run.cmd suite` depuis la racine du dépôt. Pour le jeu, la même suite vérifie le contenu de la VRAM, l'OAM, les écritures audio du SPC700 et la stabilité du tas. Dans [Tests/Hardware/CartridgeTests](../Tests/Hardware/CartridgeTests), le résultat brut de la sonde est écrit à $7F2004 et sa signature à $7F2005. La valeur attendue est 42 suivie de $A7. Les profils testés dans Mesen vérifient également la position résultante du sprite.

Pour refaire une sonde dans Snes9x sous PowerShell :

```powershell
dotnet build Tests/Hardware/CartridgeTests -p:SnesCartridge=DSP3
python Tests/Libretro.py $env:SNESCS_SNES9X Tests/Hardware/CartridgeTests/bin/Debug/net10.0/Cartridge-DSP3.sfc
```

La référence pour les registres, les cartes mémoire et les protocoles est [Fullsnes](https://problemkaputt.de/fullsnes.htm). Les vecteurs d'encodage ont été recoupés avec [la table 65816 de bass](https://github.com/ARM9/bass/blob/master/bass/data/architectures/wdc65816.arch). Les différences de détection et d'émulation des cartouches sont consultables dans les projets [Mesen](https://github.com/SourMesen/Mesen2) et [Snes9x](https://github.com/snes9xgit/snes9x).

