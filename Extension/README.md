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

On first launch, the **Get started** walkthrough opens. Its steps check themselves: install .NET 10, install an emulator, create a first game, run it, understand an error, then add music with StudioSNES. A finished step is ticked, shows a big green check and tells you what it unlocked, and a message tells you which step comes next. To open it again, use **SnesCS: Get started** from the Command Palette or the SnesCS panel.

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

## Understand errors

A line the Super NES cannot run is underlined with its code, from `SNES010` to `SNES018`. Hover over it to read a summary, or click the **Why this error?** light bulb to open the full explanation with an example of how to fix it.

## Image preview

Hover over an image path in the code, such as `"Resources/Player.png"`, to see it enlarged with its colors as the Super NES shows them, and its palette. After the path, a small hint shows the number of colors, for example `10/15`.

The extension checks the same rules as the compiler: dimensions that are multiples of 8, 65,536 pixels at most, pixels that are either opaque or fully transparent, 15 opaque colors at most. An image that breaks them is underlined before you even build, and the faulty 8 × 8 tile is framed in red in the preview.

## PAL or NTSC region

The PAL/NTSC switch of the SnesCS panel and the 🌐 button of the status bar, next to **Play**, show the game's region: PAL (Europe, 50 frames per second) or NTSC (Japan and America, 60 frames per second). One click changes it, so you can compare the speed of the game on both consoles.

The choice is saved in the `.csproj` file of the game, as `<SnesRegion>PAL</SnesRegion>` or `<SnesRegion>NTSC</SnesRegion>`, so `dotnet build` and the exported ROM use the same region. Without this property, a game is NTSC. Emulators read the region from the ROM header.

The `snescs.region` setting can still override the project without changing it. The panel then says so, with a **Use the project's region** link. A region chosen with an older version of the extension was kept in this setting: the next click on the switch removes it and saves the region in the `.csproj` file.

## Cartridge budget

After each successful build, the **Cartridge budget** section of the SnesCS panel shows four gauges: the cartridge (with the share of code, graphics, levels, sound and text), variables, stack and audio RAM. A gauge turns yellow at 75% and red at 90%. Click it to learn what it measures. After a new build, the bars slide to their new size.

The figures come from the `snes-budget.json` file written by the SnesCS compiler in the `obj` folder. The panel also updates after a `dotnet build` run from the terminal.

## Time per frame

The Super NES shows 50 pictures per second in PAL and 60 in NTSC. Your game loop has 20 ms (PAL) or 16.7 ms (NTSC) to prepare each one. If it takes longer, the console shows the same picture twice and the game slows down.

Click **Measure** in the **Time per frame** section of the SnesCS panel, or run **SnesCS: Measure where my game spends its time** from the Command Palette. The extension builds the game and runs it in Mesen without a window, for a few seconds. The game plays by itself: after 2 seconds, it measures 300 frames while Start is pressed now and then, the right arrow is held, and B and A are pressed in turn.

The section then shows:

- **Frame used**: the share of each frame your game uses. It turns yellow at 75% and red at 100%.
- **Most expensive methods**: the methods of your game that take the most time, in milliseconds per frame. The pale part of each bar is the time spent in the SnesCS functions the method calls, such as `Graphics.DrawSprite`. Click a name to open its code.

The measure needs [Mesen](https://www.mesen.ca/). Your games can still open in another emulator.

## Music and sound effects

Click **New music** in the SnesCS panel, or run **SnesCS: New music…** from the Command Palette: the extension creates `Music/Theme.studiosnes.json` in your game and opens it in **StudioSNES**, a small studio made for the Super NES. A `.studiosnes.json` file always opens there; to see its text, right-click its tab and choose **Reopen Editor With…**.

- **Sequencer**: up to 8 tracks. Click the grid to place a note, drag it to move it, drag its right edge to make it longer, right-click to erase it.
- **Patterns and arrangement**: a pattern is one bar of 16 steps. The arrangement plays patterns one after the other, such as A, A, B, A.
- **Instruments**: square, triangle, saw or noise, with attack, release, a pitch slide and a loop to hold long notes. The presets include a coin and a jump sound.
- **Play** plays the whole music. The counter shows how many notes play at once: a SnesCS game plays 7 at most.

The **Music** section of the SnesCS panel lists the musics of your game: click one to edit it, or click **New music**. It also tells whether each music is already in the game.

**Back from the game to the studio.** The MIDI file that the studio exports also holds the whole project, which SnesCS skips: the cartridge does not change. So if a `.studiosnes.json` is lost, the music is still listed as **MIDI only**: click it, or right-click any `.mid` file and choose **Open in StudioSNES**, and the project comes back as it was exported. A MIDI file from another program opens too: the studio takes its notes, its tempo and one track per channel, and gives each track a studio instrument you can then adjust.

**Ctrl+S** saves the project, **Ctrl+Z** undoes.

**Export to the game** writes, next to the project, everything your game needs to play the music with the studio's instruments: `Theme.mid`, one WAV per instrument (`Theme-Flute.wav`…) and `Theme.bank.json`, which tells SnesCS which WAV each track uses. Held notes keep their loop. After that, each **Ctrl+S** exports again. In your game:

```csharp
Audio.Initialize();
Music.Play("Music/Theme.mid", true);   // before the game loop
Music.Update();                        // in the game loop, after SnesConsole.WaitForFrame()
```

The studio refuses to export a music with more than 7 notes at once, or a note more than two octaves above the root note of its instrument: the console cannot play them.

Under the sequencer, the studio shows how much of the console's audio memory the instruments take, and refuses to export when they do not fit. That memory, about 62 KB, is shared with the sound effects of the game.

**What you hear is the game.** The studio plays the samples exactly as the game gets them, after the BRR compression of the SnesCS compiler, and ends notes as the console does, in 8 ms. The release only shapes the end of a sound played once and of a sound effect. The remaining difference is small: the console smooths the sound a little when it changes its pitch. **Sound effect to the game** saves the sound of the selected instrument in the `Sounds` folder of your game, for example `Sounds/Coin.wav`, played with `Audio.Play("Sounds/Coin.wav")`. Click it again after changing the sound. If a WAV of the same name that the studio did not make is already there, the studio asks before replacing it. See the [audio page](https://github.com/Animapix/SnesCS/blob/main/docs/sdk/audio.md) of the SDK reference.

**A sound effect without a music.** Click **New sound** in the **Sound effects** section of the SnesCS panel, or run **SnesCS: New sound effect…**: the extension creates `Sounds/Jump.studiosnes.json` and opens the studio on one instrument, without the sequencer. Start from a preset, click **Listen**, then **Sound effect to the game**: it writes `Sounds/Jump.wav`, named after the file, and each **Ctrl+S** saves it again. The section lists the sounds of the game. A WAV made by the studio keeps its settings, so clicking it, or right-clicking it and choosing **Open in StudioSNES**, brings its project back. A WAV made elsewhere is listed too, but only the game plays it.

## Export my game

**SnesCS: Export my game (.sfc ROM)…**, or the **Export** button of the SnesCS panel, builds the game in the Release configuration, in the chosen region, then copies the ROM to the place and name you choose. The file is ready to share, to open in another emulator or to copy to a flash cartridge.

## Keep SnesCS up to date

When a newer SnesCS is on NuGet, the SnesCS panel says so and shows the version the game uses. **Update the game**, or **SnesCS: Update the game to the latest SnesCS**, changes the version in the `.csproj`; the next build downloads it. **What's new** opens the list of changes. A game created with **SnesCS: Create a new game…** always starts on the latest version. Without an Internet connection, nothing is shown.

## Learn more

- [SnesCS SDK reference](https://github.com/Animapix/SnesCS/blob/main/docs/SDK.md)
- [Report a problem](https://github.com/Animapix/SnesCS/issues)
- [Developing the extension](https://github.com/Animapix/SnesCS/blob/main/Extension/DEVELOPMENT.md)
