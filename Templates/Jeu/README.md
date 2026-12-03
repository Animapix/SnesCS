# JeuSnes

Dans ce dossier, lance `dotnet build`, puis ouvre `bin/Debug/net10.0/JeuSnes.sfc` dans Mesen. La croix déplace le premier champignon. Maintiens **B** pour déplacer le second.

| Fichier | Ce que tu peux modifier |
| --- | --- |
| [Game.cs](Game.cs) | Le démarrage du jeu et la boucle qui lit la manette à chaque image. |
| [Player.cs](Player.cs) | La vitesse des champignons et les limites de leurs déplacements. |
| [Ressources/champignon.png](Ressources/champignon.png) | Le dessin des champignons. Pour le remplacer, garde son nom, ses dimensions de 32 × 32 pixels, un fond transparent et jusqu’à 15 couleurs opaques. |

**Premier exercice.** Dans `Player.cs`, passe `Speed` de `2` à `4`. Enregistre, relance `dotnet build` et rouvre la ROM dans Mesen pour essayer le déplacement.
