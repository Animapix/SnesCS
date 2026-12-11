# Developing the SnesCS extension

The extension is written in JavaScript, with no build step. It lives in the SnesCS repository because it follows the compiler: error codes, documentation pages, image rules and the budget report. [README.md](README.md) is the page shown on the Visual Studio Marketplace.

Logic tests, without VS Code. On Windows, the VS Code runtime can stand in for Node:

```powershell
$env:ELECTRON_RUN_AS_NODE = 1; & "$env:LOCALAPPDATA\Programs\Microsoft VS Code\Code.exe" test/unit.js
```

`test/sdk.js` checks that the extension still matches the rest of the repository: an explanation for each error code of the compiler, documentation links to existing pages and headings, and the gauges of the budget report written by a real build. Build `Templates/Game` once before running it. The CI runs both files and builds the `.vsix`.

Install it in VS Code, without Node.js: `Package.ps1` builds `snescs-<version>.vsix` from the files of this folder, without the tests.

```powershell
.\Package.ps1
code --install-extension snescs-<version>.vsix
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
- `test/profile`: on a game such as The Crossing, with Mesen found (for example through `MESEN_EXE`), measures the time per frame, checks the figures and the panel, then opens the most expensive method;
- `test/start`: in an empty folder, checks the walkthrough on first launch, creates a game in the folder given by `SNESCS_TEST_PARENT` with the latest SnesCS, ticks the error step, then builds the game (the music step is ticked in `test/studio`, by the first export);
- `test/studio`: on a copy of a game in a temporary folder, such as `Templates/Game` (it writes `Music/`), creates a music, checks that it opens in StudioSNES and that the page starts, changes the file from outside, opens a file that is not a project, checks that the panel lists the musics and opens one, then exports a music to the game on save and checks the bank and the loop of the WAV on 16-sample blocks, deletes the project and gets it back from the MIDI through the panel, then saves a sound effect in `Sounds/` and checks that a WAV the studio did not write is replaced only when the user agrees, creates a sound effect with "SnesCS: New sound effect", exports it under its file name and again on save, deletes its project and gets it back from the WAV through the panel. With `SNESCS_TEST_KEEP=1`, the `Music/Moon*` files stay, to build a game that plays them and listen in Mesen.

`media/studio/studio.html` is StudioSNES: one page, without any dependency, that also works alone in a browser. In VS Code, `src/studio.js` gives it the text of the `.studiosnes.json` file and writes back each edit; the page hides its New, Open and Save buttons there.

## Publish on the Visual Studio Marketplace

The extension is published by the `animapix` publisher, the `publisher` field of `package.json`.

1. Raise `version` in `package.json`: the Marketplace refuses a version it already has.
2. Build the package with `.\Package.ps1`. It adds the license of the repository and the icon `media/icon.png`, and leaves out the tests and this file.
3. On https://marketplace.visualstudio.com/manage, open the `animapix` publisher and upload `snescs-<version>.vsix`: **New extension**, then **Visual Studio Code** for the first version, **Update** on the extension for the next ones.

The README is the page of the extension on the Marketplace: it uses absolute links only, since relative links do not work there.
