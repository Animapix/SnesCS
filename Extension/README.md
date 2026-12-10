# SnesCS for VS Code

Build your SnesCS game and open the ROM in your Super NES emulator, in one click.

## Get started

On first launch, the **Get started** walkthrough opens. Its steps check themselves: install .NET 10, install an emulator, create a first game, run it, then understand an error. To open it again, use **SnesCS: Get started** from the Command Palette or the SnesCS panel.

**SnesCS: Create a new game…** creates a playable game from the SnesCS template. The template is installed from NuGet the first time.

## Understand errors

A line the Super NES cannot run is underlined with its code, from `SNES010` to `SNES018`. Hover over it to read a summary, or click the **Why this error?** light bulb to open the full explanation with an example of how to fix it.

## Image preview

Hover over an image path in the code, such as `"Resources/Player.png"`, to see it enlarged with its colors as the Super NES shows them, and its palette. After the path, a small hint shows the number of colors, for example `10/15`.

The extension checks the same rules as the compiler: dimensions that are multiples of 8, 65,536 pixels at most, pixels that are either opaque or fully transparent, 15 opaque colors at most. An image that breaks them is underlined before you even build, and the faulty 8 × 8 tile is framed in red in the preview.

## PAL or NTSC region

The PAL/NTSC switch of the SnesCS panel and the 🌐 button of the status bar, next to **Play**, show the game's region: PAL (Europe, 50 frames per second) or NTSC (Japan and America, 60 frames per second). One click changes it, so you can compare the speed of the game on both consoles. The **Use the project's region** link goes back to the `<SnesRegion>` setting of the .csproj file.

The choice is saved in the `snescs.region` setting of the open folder and passed to `dotnet build` with `-p:SnesRegion`. The `.csproj` file is not changed. **The project's region** uses the project's `<SnesRegion>`, or NTSC by default. Emulators read the region from the ROM header.

## Cartridge budget

After each successful build, the **Cartridge budget** section of the SnesCS panel shows four gauges: the cartridge (with the share of code, graphics, levels, sound and text), variables, stack and audio RAM. A gauge turns yellow at 75% and red at 90%. Click it to learn what it measures. After a new build, the bars slide to their new size.

The figures come from the `snes-budget.json` file written by the SnesCS compiler in the `obj` folder. The panel also updates after a `dotnet build` run from the terminal.

## Export my game

**SnesCS: Export my game (.sfc ROM)…**, or the **Export** button of the SnesCS panel, builds the game in the Release configuration, in the chosen region, then copies the ROM to the place and name you choose. The file is ready to share, to open in another emulator or to copy to a flash cartridge.

## Keep SnesCS up to date

When a newer SnesCS is on NuGet, the SnesCS panel says so and shows the version the game uses. **Update the game**, or **SnesCS: Update the game to the latest SnesCS**, changes the version in the `.csproj`; the next build downloads it. **What's new** opens the list of changes. A game created with **SnesCS: Create a new game…** always starts on the latest version. Without an Internet connection, nothing is shown.

## Play

Open your game's folder in VS Code, that is the one that contains the `.csproj` file. You can run the game in three ways:

- **the SnesCS panel**: click the gamepad icon in the left bar, then the big **Play** button. During the build, the button is animated, then a line tells you whether it succeeded. If the folder contains several games, a list at the top of the panel lets you choose the game shown;
- **▷ Play** in the status bar, at the bottom left;
- the **▷** arrow at the top right of a `.cs` file, entry **Play in the emulator**.

The SnesCS panel also shows the emulator in use, with a **Change** link. At the bottom, buttons lead to the Get started walkthrough, to creating a new game, to the SDK reference and to the Mesen website. The panel is a small web page that follows the colors of the VS Code theme, light or dark.

The extension saves your files, builds the game, then opens the ROM in the emulator. If the build fails, the errors appear in the **Problems** panel and are underlined in the code.

If your folder contains several games, the extension runs the one of the open file. With no file open, it asks which one to run.

## Choose the emulator

The extension works with any Super NES emulator that accepts a ROM as a parameter. It looks in this order:

1. the **SnesCS › Emulator: Path** setting;
2. the `SNESCS_EMULATOR` environment variable, then `MESEN_EXE`;
3. Mesen, bsnes, Snes9x and ares, first in the `PATH`, then in their usual installation folders (`Program Files` on Windows, `Applications` on macOS).

If it finds nothing, it offers to choose the program or to download Mesen. You can also run **SnesCS: Choose the emulator…** from the Command Palette (Ctrl+Shift+P).

On macOS, select the `.app`, for example `/Applications/Mesen.app`.

### Emulators that need other parameters

The **SnesCS › Emulator: Arguments** setting describes the command line. `${rom}` is replaced by the path of the ROM. By default, it only contains `${rom}`.

Example for RetroArch with the Snes9x core, in `settings.json`:

```json
"snescs.emulator.path": "C:\\RetroArch\\retroarch.exe",
"snescs.emulator.arguments": ["-L", "cores/snes9x_libretro.dll", "${rom}"]
```

## Requirements

- the .NET 10 SDK, already needed to build a SnesCS game;
- a Super NES emulator.

Node.js is not needed.

## Developing the extension

The extension is written in JavaScript, with no build step.

Logic tests, without VS Code. On Windows, the VS Code runtime can stand in for Node:

```powershell
$env:ELECTRON_RUN_AS_NODE = 1; & "$env:LOCALAPPDATA\Programs\Microsoft VS Code\Code.exe" test/unit.js
```

`test/sdk.js` checks that the extension still matches the rest of the repository: an explanation for each error code of the compiler, documentation links to existing pages and headings, and the gauges of the budget report written by a real build. Build `Templates/Game` once before running it. The CI runs both files and builds the `.vsix`.

Install it in VS Code, without Node.js: `Package.ps1` builds `snescs-<version>.vsix` from the files of this folder, without the tests.

```powershell
.\Package.ps1
code --install-extension snescs-0.1.0.vsix
```

After a change, build and install the package again, then reload the VS Code window. Raise `version` in `package.json` when the package goes to other people.

Try the extension on a game, in a development window:

```powershell
code --extensionDevelopmentPath="$PWD" "..\Examples\TheCrossing"
```

Full test in VS Code (builds the game and starts the emulator):

```powershell
code --user-data-dir "$env:TEMP\snescs-test" --extensionDevelopmentPath="$PWD" --extensionTestsPath="$PWD\test\integration" "..\Examples\TheCrossing"
```

Other tests in VS Code, each with an empty profile (`--user-data-dir`):

- `test/errors`: on a game that uses a `float` on line 5 of `Enemy.cs`, checks the error code, the hover and the explanation;
- `test/images`: on a game whose `Game.cs` loads a correct image, a 16-color image and a missing image, checks the hover, the hints and the warnings;
- `test/region`: on a game without `<SnesRegion>`, with a fake emulator in the folder settings, chooses PAL, NTSC then the project's region and reads the region byte of the ROM produced;
- `test/budget`: on a game that has already been built, such as The Crossing, reads the panel gauges then checks that they follow a new report;
- `test/export`: on the same game, exports in PAL to the folder given by `SNESCS_TEST_EXPORT` and checks that the copy is the Release ROM, with the PAL region byte;
- `test/update`: on a game whose `.csproj` names an older SnesCS, checks the panel notice, updates the game from it and checks the `.csproj`; needs an Internet connection;
- `test/start`: in an empty folder, checks the walkthrough on first launch, creates a game in the folder given by `SNESCS_TEST_PARENT`, then builds it.
