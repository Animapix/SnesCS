# SnesCS

SnesCS compile un jeu écrit en C# et ses ressources en une ROM Super NES (`.sfc`). Le SDK prend en charge un sous-ensemble de C# et fonctionne avec .NET 10 sous Windows, macOS et Linux.

## Utiliser le SDK

Dans un projet console .NET 10, installe le paquet de base.

```sh
dotnet add package SnesCS
```

Écris le point d’entrée de ton jeu, puis lance `dotnet build`. En configuration Debug, la ROM porte le nom de ton projet et se trouve dans `bin/Debug/net10.0/`. [Premier programme et installation de .NET](NuGet/README.md)

## Essayer la démo

Le modèle facultatif crée un jeu à deux joueurs avec son code et son sprite.

```sh
dotnet new install SnesCS.Templates
dotnet new snes -n MyGame
cd MyGame
dotnet build
```

Ouvre `bin/Debug/net10.0/MyGame.sfc` dans ton émulateur. [Fichiers et commandes de la démo](Templates/Game/README.md)

## Documentation

- [Référence du SDK](docs/SDK.md), fonctions, paramètres et formats de ressources.
- [Couverture matérielle](docs/HARDWARE-COVERAGE.md), fonctions SNES et cartouches testées.
- [Développer depuis les sources](docs/DEVELOPMENT.md), projet local, exemples, Mesen et fabrication des paquets.
- [Contribuer](CONTRIBUTING.md), signaler un problème ou proposer un changement sur `dev`.

Le code et les exemples d’Animapix sont distribués sous [MPL 2.0](LICENSE). Asar est fourni avec [ses propres licences](Tools/Asar/LICENSE).
