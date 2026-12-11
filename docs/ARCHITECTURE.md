# How SnesCS is built

This page is a map of the repository for people who want to read or change SnesCS. To write a game, start with the [README](../README.md) and the [SDK reference](SDK.md).

## From C# to a ROM

`dotnet build` on a game project does three things:

1. **MSBuild compiles the game and the SDK together.** The game's `.cs` files and every file of `SDK/` become one ordinary .NET assembly. Nothing runs on .NET: the assembly only carries the IL code and the metadata.
2. **`CompileRom.targets` starts the SnesCS compiler** on that assembly, with the cartridge settings of the `.csproj` (region, title, cartridge type).
3. **The compiler writes the ROM.** It starts from `Main`, follows every method it calls and translates their IL into 65816 assembly. It converts the resources the code names (PNG, LDtk, Tiled, text, WAV, MIDI), adds the hand-written routines of `Native/`, assembles everything and writes the `.sfc` file, with `snes-budget.json`, `snes-code.json` and Mesen labels (`.mlb`) next to it.

Errors are reported at the line of the game's `.cs` file, with a `SNES0xx` code ([list](sdk/build.md#compilation-errors)).

## Folders

| Folder | Content |
|---|---|
| `SDK/` | The C# API used by games, one folder per area: `Console`, `Input`, `Video`, `Sprites`, `Tilemaps`, `Text`, `Levels`, `Gameplay`, `Collections`, `Audio`, `Storage`, `Hardware`. Also `SnesCS.targets` and `CompileRom.targets`, the build files used with the local sources. |
| `Compiler/` | The SnesCS compiler, a .NET console program. `Program.cs` drives a build. |
| `Compiler/Translation/` | IL to 65816: `Translator.cs` reads each method, the other `Translator.*.cs` files handle arrays, structs, locals, integers and in-place updates. `SourceLocations.cs` turns refusals into errors at the C# line. |
| `Compiler/Translation/SdkFastPaths/` | Direct 65816 code for SDK methods that would be too slow once translated from C#: collisions, sprites, text, music, random numbers… The C# version in `SDK/` stays the reference and the fallback. |
| `Compiler/Rom/` | `LoRom.cs` and `Cpu65816.cs` assemble the generated code, `Peephole.cs` removes useless stack round trips, `Asar.cs` calls the Asar assembler, `Budget.cs` and `MesenLabels.cs` write the reports. |
| `Compiler/Resources/` | Conversion of images, LDtk and Tiled levels, text and fonts, packed files, MIDI and the audio bank. |
| `Native/` | Hand-written 65816 routines (`console.asm` is the start-up code and the memory map) and the SPC700 audio driver (`driver.spc`; the three other `driver-*.spc` files only switch its options). |
| `Tools/` | Asar for Windows, macOS and Linux with its sources and licenses, and a Mesen script that shows the sprite load. |
| `Templates/` | The `dotnet new snes` template: a two-player demo. |
| `NuGet/` | The `SnesCS` package: its project, its README and its own `SnesCS.targets`. |
| `Extension/` | The VS Code extension, in JavaScript without a build step: play button, emulator choice, explanations of the `SNES0xx` errors, image preview, budget gauges, time per frame (from `snes-code.json` and Mesen), StudioSNES for music and sound effects (`media/studio/studio.html`). `test/sdk.js` checks it against the compiler and the docs. |
| `Examples/` | Two complete games used as checks, The Crossing and VideoModes, and PoseSheets, a short sample of PNG pose sheets. |
| `Tests/` | The tests in Mesen 2, one file per section. [How they work](../Tests/README.md). |
| `Bench/` | Cost measurements of the generated code and a profiler. [How to use them](DEVELOPMENT.md#measure-the-generated-code). |
| `Scripts/Run.cmd` | One entry point on Windows: build and play the demo, run the tests, the examples or the bench. |
| `docs/` | The SDK reference (`SDK.md` and `sdk/`), the hardware coverage, the development guide and this page. |

## Two `SnesCS.targets` files

A game gets the SDK in one of two ways, and each has its own build file:

- **From the sources of this repository:** the `.csproj` imports `SDK/SnesCS.targets`, which compiles `SDK/**/*.cs` and builds the compiler from `Compiler/`. The examples, the bench, the tests and the demo in `Templates/Game` work this way.
- **From the NuGet package:** `NuGet/SnesCS.targets` is copied into the package. It compiles the SDK sources shipped in the package and runs the compiler shipped with them.

Both import the same `SDK/CompileRom.targets`, so a game builds the same ROM either way. The CI checks it on the template.

## Where to make a change

- **A new SDK function:** write it in C# in the right folder of `SDK/`. If it is too slow, measure it first ([writing fast code](sdk/build.md#writing-fast-code)), then add direct code in `Compiler/Translation/SdkFastPaths/` or a routine in `Native/`.
- **A C# construct the compiler refuses:** look in `Compiler/Translation/`; the refusal message names the method and the IL instruction.
- **A new resource format:** `Compiler/Resources/`, plus the SDK class that reads it.
- **A change to `SnesConsole.WaitForFrame` (labels `frame`, `pad_wait`, `upload` in `Native/console.asm`) or to `snes-code.json`:** check the extension's time measure (`Extension/src/profiler.js`, `test/profile`).
- **A new error code, a moved documentation page or a new field in `snes-budget.json`:** update `Extension/` in the same change; its `test/sdk.js` fails otherwise.
- **Every change:** document it in the page of its area in `docs/sdk/`, add or extend a section in `Tests/Sections/`, and run `.\Scripts\Run.cmd test` (all sections) and `.\Scripts\Run.cmd suite` (the examples). A change to the compiler or to a frequent SDK method also goes through `.\Scripts\Run.cmd bench`.
