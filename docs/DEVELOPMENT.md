# Developing from the sources

Install the .NET 10 SDK and open a terminal at the root of the `SnesCS` repository. [Install .NET](../NuGet/README.md#install-net)

## Build the demo

```sh
dotnet build Templates/Game/SnesGame.csproj
```

Open `Templates/Game/bin/Debug/net10.0/SnesGame.sfc` in your Super NES emulator. The demo uses the SDK sources of the current branch.

## Create a game with the local sources

1. Create a folder for your game. For example, put `MyGame` next to the `SnesCS` repository.
2. In this folder, create `MyGame.csproj` with the following content. If you keep your game somewhere else, adjust the path in `Import`.

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <Import Project="../SnesCS/SDK/SnesCS.targets" />
   </Project>
   ```

3. Next to the `.csproj`, create `Game.cs` with a `static void Main()` entry point. For a first try, copy the C# code block from the [getting started guide](../NuGet/README.md#add-snescs-to-your-project).
4. From the game's folder, run `dotnet build`, then open `bin/Debug/net10.0/MyGame.sfc`. Build again after each change to the game or the SDK.

To choose the region, the title or the cartridge type, set the properties in the `.csproj`. [Build options](sdk/build.md#compilation)

If you would rather start from the two-player demo with the NuGet package, follow the [template guide](../Templates/README.md).

## Try The Crossing

From the root of the repository, build the example.

```sh
dotnet build Examples/TheCrossing/TheCrossing.csproj
```

Open `Examples/TheCrossing/bin/Debug/net10.0/TheCrossing.sfc`. Press **Start**, then use the D-pad to reach the right edge while avoiding the obstacles.

To try **TheCrossing** or **VideoModes** outside the repository, copy the whole example folder with its resources. Open a terminal in this folder and run `dotnet build`. The project uses the SDK sources in the repository, and restores the SnesCS NuGet package when it is copied on its own.

![The Crossing running in an emulator](images/TheCrossing.png)

## Run a game in Mesen on Windows

From the root of the repository, pick the command that matches the game. Each one builds the project, then opens the ROM in Mesen 2.

| Game | PowerShell command |
|---|---|
| Two-player demo | `.\Scripts\Run.cmd` |
| Project next to the repository | `.\Scripts\Run.cmd project "..\MyGame"` |
| The Crossing | `.\Examples\TheCrossing\Run.cmd` |
| Pose sheets | `.\Examples\PoseSheets\Run.cmd` |

If the launcher cannot find Mesen, set the full path of `Mesen.exe` in the `MESEN_EXE` environment variable.

## Browse the SDK reference

- Show a sprite and move it with the controller. [Graphics](sdk/video.md#graphics) · [Controllers](sdk/console-and-input.md#controller)
- Build the scenery or load a level. [Tilemap](sdk/video.md#tilemap) · [LDtk import](sdk/levels.md#ldtk-import)
- Prepare the game's files and play sounds. [Resource formats](sdk/build.md#resources) · [Sound effects](sdk/audio.md#audio) · [Music](sdk/audio.md#music)
- Access the registers, call an assembly routine or manage RAM. [Registers](sdk/hardware.md#registers) · [Attributes](sdk/build.md#attributes) · [Memory](sdk/build.md#memory)

## Check sprites in Mesen

1. Open the ROM in Mesen 2.
2. In the debugger's script window, open and run `Tools/Mesen/SpriteLoad.lua` from the repository. In the NuGet package, the file is under `tools/Mesen/SpriteLoad.lua`.
3. Play the section again. Watch `Range` and `Time` for the PPU limits, and how `No SDK update` changes for the pace of sprite transfers. [Reading the indicators](sdk/video.md#sprite-load-monitor)

## Run the tests

On Windows, with Mesen 2 installed, run these commands from the root of the repository.

```powershell
.\Scripts\Run.cmd test
.\Scripts\Run.cmd suite
```

`test` checks the SDK and the compiler diagnostics. It is made of named sections, and each one prints its duration. While working on one area, run only its sections by adding words of their names, then the whole set before a commit:

```powershell
.\Scripts\Run.cmd test labels sprites
```

A word picks every section whose name contains it. An unknown word lists the available sections. Each section is a file of `Tests/Sections`: [how the tests work and which files each section uses](../Tests/README.md).

The full `test` runs the sections in parallel, each in its own copy of the template and with its own Mesen, up to 16 at a time or half the processor threads. Each section prints its line when it ends, and a failed section prints the end of its log. On a 32-thread machine, the whole set takes about 1 minute instead of 7 one after another; the `ldtk` section, the longest, sets the total. To run the sections one after another, call `Tests\TestSdk.ps1` with `-Serial`.

`suite` checks the encoding of the 256 opcodes of the 65816, then builds the examples and the cartridge tests one after another, since the cartridge profiles share one project folder. Their Mesen runs start as soon as each ROM is built and are checked at the end. To include the Snes9x runs, install 64-bit Python, make the `python` command available and set `SNESCS_SNES9X` to the path of the 64-bit Snes9x libretro core before running `suite`. [Results and scope of the runs](HARDWARE-COVERAGE.md)

## Measure the generated code

Before and after a change to the compiler or the SDK, measure its cost with the bench. From the root of the repository:

```powershell
.\Scripts\Run.cmd bench
.\Scripts\Run.cmd bench "..\Mushroom Quest"
```

The bench builds two kinds of projects with the local sources and runs them in Mesen:

- `Bench/Patterns` runs common shapes of game code once each: an `int` loop, `byte` and `ushort` arrays, object fields, static and virtual calls, multiplications and divisions, comparisons, sprites. For each one, it gives the CPU cycles and the code bytes.
- The Crossing, plus the game folders given after `bench` and separated by `;`, play by themselves for 600 frames: Start every 150 frames, right held and a jump every 40 frames. For each game, the bench gives the average and the worst CPU time per frame spent outside `WaitForFrame`, the length of a frame, the number of frames that took longer than a frame, the code bytes and the static variable bytes.

Each line is compared with `Bench/baseline.json`. The measurements are deterministic: an unchanged ROM gives a 0.0 % change. After a change you keep, save the new baseline and commit it with the change:

```powershell
.\Scripts\Run.cmd bench "..\Mushroom Quest" -Save
```

A game that the bench does not cover (Mushroom Quest is outside this repository) keeps its last saved values. The frame measurement looks for the SDK wait routine in the first 32 KB of the ROM, so it works with LoROM games.

### Find where a game spends its time

The bench gives the total. To see which methods use it, profile a game folder:

```powershell
.\Bench\Profile.ps1 -Game "..\Mushroom Quest"
```

The game plays by itself as in the bench, for 120 frames after 120 frames of warm-up. Mesen counts the cycles of each instruction, then the script groups them by C# method or native routine, with the addresses that the compiler writes in `snes-code.json`. The table gives the milliseconds per frame and the share of the total. The SDK wait routine, `blank_wait`, is the time left until the next refresh. A large game takes about 3 minutes.

## Build the NuGet packages

```sh
dotnet pack NuGet/SnesCS.csproj -c Release -o dist
dotnet pack Templates/SnesCS.Templates.csproj -c Release -o dist
```

You will find the two `.nupkg` files in `dist/`, one for the SDK and the other for the template. The SDK includes the Asar assembler. [Asar sources and licenses](../Tools/Asar)

## Publish a release

Work goes on the `dev` branch, which never publishes anything. A release goes through `main`:

1. **Prepare the version on `dev`.** Write the new number everywhere the SDK version appears: `<Version>` in `NuGet/SnesCS.csproj` and `Templates/SnesCS.Templates.csproj`, the `SnesCS` package reference of `Templates/Game/SnesGame.csproj` and of the examples. Rename the `## Unreleased` section of `CHANGELOG.md` to the version, and update the `PackageReleaseNotes` of both packages.
2. **Open a pull request from `dev` into `main`.** The CI runs on it. Its `version` job fails when files that go into a package changed while their version is already on NuGet, so a release is never forgotten; it passes for changes to the docs or the extension only. Merge with **Create a merge commit**.
3. **Publish.** In the **Actions** tab, open **Publish to NuGet** and click **Run workflow** on `main`. The workflow checks the version (the same everywhere, not yet on NuGet, with its CHANGELOG section and no tag yet) and runs the whole CI. The publish job then waits in the `nuget` environment: open the run, click **Review deployments**, tick `nuget` and **Approve and deploy**. It pushes the two tested packages to nuget.org, then creates the `v<version>` tag and a GitHub release with the packages and the CHANGELOG section.

`Scripts/CheckRelease.ps1` makes these checks; run it with `-Publish` to check a version before the pull request.

nuget.org trusts the workflow with [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): no API key is stored. One-time setup:

- On GitHub, **Settings > Environments > New environment** named `nuget`: tick **Required reviewers** with the maintainer, untick **Allow administrators to bypass configured protection rules**, and under **Deployment branches and tags** choose **Selected branches and tags** with the rule `main`.
- On nuget.org, under the account name, **Trusted Publishing**: add a policy for the repository owner `Animapix`, the repository `SnesCS`, the workflow file `publish.yml` and the environment `nuget`, for the packages `SnesCS` and `SnesCS.Templates`.
- On GitHub, **Settings > Secrets and variables > Actions > Variables**: add the variable `NUGET_USER` with the nuget.org account name (the name, not the e-mail address).
