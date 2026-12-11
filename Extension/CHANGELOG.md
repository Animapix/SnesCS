# Changes

## Unreleased

- **Sound effects without a music**: **SnesCS: New sound effect…**, or **New sound** in the new **Sound effects** section of the SnesCS panel, creates `Sounds/<name>.studiosnes.json` and opens StudioSNES on one instrument, without the sequencer. **Sound effect to the game** writes `Sounds/<name>.wav`, and each save writes it again. The section lists the WAV files of the game's `Sounds` folders; one made by the studio opens again with its settings, even without its project.

## 0.3.2

- **PAL or NTSC region**: the switch of the SnesCS panel and the status bar button now save the region in the `.csproj` file (`<SnesRegion>`), so `dotnet build` and every computer get the same region. A region chosen with an older version, kept in the VS Code settings, is removed at the next click.

## 0.3.1

- **Get started guide**: a new last step, "Add music to your game", shows how to compose a music in StudioSNES and play it from `Game.cs`. The first export of a music ticks it.

## 0.3.0

- **StudioSNES**: compose music and sound effects for the Super NES in VS Code. **SnesCS: New music…** creates a `.studiosnes.json` file in your game and opens it in the studio: tracks, patterns, instruments with loops. **Export to the game** writes the MIDI, one looped WAV per instrument and the `.bank.json`, so the game plays the music with the studio's instruments; each save exports again. The SnesCS panel has a **Music** section: the musics of the game, to open in one click, and a **New music** button. Round trip: the exported MIDI holds the studio project, so **Open in StudioSNES** on a `.mid` file brings the project back; the notes of other MIDI files are imported too. The studio follows the colour theme of VS Code, light, dark or high contrast. **Sound effect to the game** saves the sound of an instrument in `Sounds/`, and never replaces a WAV the studio did not make without asking. The studio sounds like the game: it plays the samples after the same BRR compression as the compiler, and ends notes in 8 ms as the console does. It shows the audio memory the instruments take, counted as the compiler does.

## 0.2.1

- **Time per frame** is much faster on busy games: about 6 seconds instead of 2 minutes for a full platformer, with the same figures.
- **Get started guide**: a finished step no longer shows a second check mark next to the one VS Code draws.
- **Snippets** are removed.
- **Image preview**: the colors of the Super NES palette show again when you hover a PNG file name.

## 0.2.0

- **Time per frame**: a new section of the SnesCS panel measures, in Mesen, the share of each frame your game uses and its most expensive methods. Click a method to open its code.
- **Snippets**: type `snes` in a C# file to insert ready-made code for a first game: game loop, sprites, D-pad, buttons, collisions, text, score, sounds, random numbers, animations.
- **Get started guide**: a finished step now shows a big green check and tells you what comes next. Understanding an error also ticks the last step.
- **Create a new game** always uses the latest SnesCS template, even if an older template is installed on the computer.

## 0.1.1

- The guide explains how to open Mesen on macOS the first time.

## 0.1.0

- First version: Play button, emulator choice, explanations of SnesCS errors, image preview, PAL or NTSC region, cartridge budget, export, SnesCS update notice and Get started guide.
