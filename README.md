# SnesCS

SnesCS compiles a game written in C# and its resources into a Super NES ROM (`.sfc`). The SDK supports a subset of C# and works with .NET 10 on Windows, macOS and Linux.

## Use the SDK

In a .NET 10 console project, install the base package.

```sh
dotnet add package SnesCS
```

Write your game's entry point, then run `dotnet build`. In the Debug configuration, the ROM is named after your project and is in `bin/Debug/net10.0/`. [First program and .NET installation](NuGet/README.md)

## Try the demo

The optional template creates a two-player game with its code and its sprite.

```sh
dotnet new install SnesCS.Templates
dotnet new snes -n MyGame
cd MyGame
dotnet build
```

Open `bin/Debug/net10.0/MyGame.sfc` in your emulator. [Demo files and commands](Templates/Game/README.md)

## Play from VS Code

The SnesCS extension for VS Code adds a play button that builds the game and opens it in the emulator of your choice, explains the compiler errors and shows how full the cartridge is. It is in [Extension](Extension/README.md).

## Documentation

- [SDK reference](docs/SDK.md): functions, settings and resource formats.
- [Hardware coverage](docs/HARDWARE-COVERAGE.md): SNES features and cartridges that are tested.
- [Changes](CHANGELOG.md): what each version adds.
- [How SnesCS is built](docs/ARCHITECTURE.md): map of the repository, from C# to the ROM, where to make a change.
- [Developing from the sources](docs/DEVELOPMENT.md): local project, examples, Mesen and package builds.
- [Contributing](CONTRIBUTING.md): report a problem or propose a change on `dev`.

Animapix code and examples are distributed under the [MPL 2.0](LICENSE). Asar comes with [its own licenses](Tools/Asar/LICENSE).
