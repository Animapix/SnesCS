## Mon premier jeu Super NES

Sur Windows, macOS (Intel ou Apple Silicon) ou Linux (x64 ou ARM64), installe le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Dans un terminal, installe le modèle une fois :

```powershell
dotnet new install SnesCS.Templates
```

Dans le dossier où tu ranges tes jeux, crée ton projet et compile-le :

```powershell
dotnet new snes -n MonJeu
cd MonJeu
dotnet build
```

Ouvre `bin/Debug/net10.0/MonJeu.sfc` dans [Mesen 2](https://github.com/SourMesen/Mesen2/releases). La croix déplace le premier champignon. Maintiens **B** pour déplacer le second.

**Ton premier changement.** Dans `Joueur.cs`, passe `Vitesse` de `2` à `4`. Enregistre, relance `dotnet build` et rouvre la ROM dans Mesen. Tu peux ensuite remplacer `Ressources/champignon.png` par ton dessin de 32 × 32 pixels, avec un fond transparent et jusqu’à 15 couleurs opaques.
