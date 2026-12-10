# SnesCS for VS Code

Program a Super Nintendo game in C#, then play it in one click. This extension works with [SnesCS](https://github.com/Animapix/SnesCS), which compiles C# into a Super NES ROM.

- **Play**: build the game and open it in the emulator of your choice.
- **Understand errors**: every line the console cannot run gets an explanation and an example.
- **Check your images** and see them as the Super NES shows them.
- **Watch the cartridge fill up**: code, graphics, levels, sound and memory.
- **Switch between PAL and NTSC**, export the ROM, keep SnesCS up to date.

## Requirements

- the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0);
- a Super NES emulator, such as [Mesen](https://www.mesen.ca/).

Node.js is not needed. The **Get started** guide helps you install both.

## Get started

On first launch, the **Get started** walkthrough opens. Its steps check themselves: install .NET 10, install an emulator, create a first game, run it, then understand an error. A finished step is ticked, shows a big green check and tells you what it unlocked, and a message tells you which step comes next. To open it again, use **SnesCS: Get started** from the Command Palette or the SnesCS panel.

**SnesCS: Create a new game…** creates a playable game from the latest SnesCS template, downloaded from NuGet. The extension keeps its own copy of the template, so a template installed earlier on the computer does not get in the way.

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

## Write code faster

Type **snes** in a C# file: VS Code lists ready-made pieces of code for a first game. Pick one with Enter, then press Tab to go from one value to change to the next.

| Type | To get |
|---|---|
| `snes-game` | A whole Game.cs: load a sprite, then move it with the controller, 50 times a second. |
| `snes-loop` | The game loop: wait for the next picture, read the controller, update the game. |
| `snes-sprite-load` | Loads a PNG as a sprite, before the game loop. The game stops if the picture cannot be loaded. |
| `snes-sprite-draw` | Shows the loaded sprite at a position, in the game loop. Each sprite on screen needs its own slot, from 0 to 127. |
| `snes-move` | Moves a position with the arrows of the controller. |
| `snes-screen-limit` | Keeps a sprite inside the 256 × 224 screen. Give the size of the sprite. |
| `snes-button` | Does something as long as a button is held. |
| `snes-button-pressed` | Does something once when a button is pressed, not on every frame while it is held. Needs a Controller. |
| `snes-collision` | Tests whether two rectangles touch: x, y of the top-left corner, then width and height. |
| `snes-text` | Loads a font and writes text on screen, before the game loop. The font is a PNG of 96 characters of 8 × 8 pixels, in ASCII order from the space. |
| `snes-score` | Writes a number, like a score, with the font loaded by snes-text. In the game loop, right after SnesConsole.WaitForFrame(). |
| `snes-sound` | Plays a WAV file of the project. Call Audio.Initialize() once before the game loop. |
| `snes-sound-init` | Starts the sound chip, once, before the game loop. |
| `snes-random` | Draws a random number. Create the GameRandom once, before the game loop. |
| `snes-animation` | Loads a sheet of frames and an animation that loops over them, before the game loop. |
| `snes-animation-draw` | Moves the animation one frame forward and draws it, in the game loop. |
| `snes-class` | A class for a thing of the game, with its position and an Update to call once per frame. |

The pictures and sounds they name by default (`mushroom.png`, `font.png`, `hero.png`, `Sounds/jump.wav`) are examples: replace them with the files of your game.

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

## Time per frame

The Super NES shows 50 pictures per second in PAL and 60 in NTSC. Your game loop has 20 ms (PAL) or 16.7 ms (NTSC) to prepare each one. If it takes longer, the console shows the same picture twice and the game slows down.

Click **Measure** in the **Time per frame** section of the SnesCS panel, or run **SnesCS: Measure where my game spends its time** from the Command Palette. The extension builds the game and runs it in Mesen without a window, for about 20 seconds. The game plays by itself: after 2 seconds, it measures 300 frames while Start is pressed now and then, the right arrow is held, and B and A are pressed in turn.

The section then shows:

- **Frame used**: the share of each frame your game uses. It turns yellow at 75% and red at 100%.
- **Most expensive methods**: the methods of your game that take the most time, in milliseconds per frame. The pale part of each bar is the time spent in the SnesCS functions the method calls, such as `Graphics.DrawSprite`. Click a name to open its code.

The measure needs [Mesen](https://www.mesen.ca/). Your games can still open in another emulator.

## Export my game

**SnesCS: Export my game (.sfc ROM)…**, or the **Export** button of the SnesCS panel, builds the game in the Release configuration, in the chosen region, then copies the ROM to the place and name you choose. The file is ready to share, to open in another emulator or to copy to a flash cartridge.

## Keep SnesCS up to date

When a newer SnesCS is on NuGet, the SnesCS panel says so and shows the version the game uses. **Update the game**, or **SnesCS: Update the game to the latest SnesCS**, changes the version in the `.csproj`; the next build downloads it. **What's new** opens the list of changes. A game created with **SnesCS: Create a new game…** always starts on the latest version. Without an Internet connection, nothing is shown.

## Learn more

- [SnesCS SDK reference](https://github.com/Animapix/SnesCS/blob/main/docs/SDK.md)
- [Report a problem](https://github.com/Animapix/SnesCS/issues)
- [Developing the extension](https://github.com/Animapix/SnesCS/blob/main/Extension/DEVELOPMENT.md)
