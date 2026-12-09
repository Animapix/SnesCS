# SnesCS

**Your first Super NES game?** Start with [SnesCS.Templates](https://www.nuget.org/packages/SnesCS.Templates). The template creates a playable project with two mushrooms and a guide to change it.

## Install .NET

Install the **.NET 10 SDK** for your system. On a Mac, choose **Arm64** for an Apple Silicon Mac (M1, M2 or later) or **x64** for an Intel Mac. On Linux x64 or ARM64, follow the instructions for your distribution. SnesCS also works on Windows. [Download the SDK](https://dotnet.microsoft.com/download/dotnet/10.0) · [Install .NET on Linux](https://learn.microsoft.com/dotnet/core/install/linux)

Open the **Terminal** application on a Mac, or a terminal on Linux. Type `dotnet --list-sdks` and check that one line starts with `10.`.

## Add SnesCS to your project

In the folder of your .NET 10 console project, run:

```sh
dotnet add package SnesCS
```

Replace the content of `Program.cs` with this example. The background flashes red.

```csharp
using SuperNes;

static class Game
{
    static void Main()
    {
        SnesConsole.Initialize();
        int frame = 0;
        while (true)
        {
            SnesConsole.WaitForFrame();
            Video.SetBrightness(15);
            Palette.SetColor(0, frame < 30 ? 31 : 0, 0, 0);
            frame++;
            if (frame == 60) frame = 0;
        }
    }
}
```

Run `dotnet build`, then open the ROM from the `bin/Debug/net10.0` folder in Mesen. The Super NES compiler accepts a subset of C#. Use an explicit `static void Main()` entry point. Put your PNG, WAV, MIDI and LDtk files in the folders of your choice and reference them by their path relative to the project.

## Levels and objects

An LDtk tile layer can be up to 8,192 × 256 pixels. Beyond 4,096 pixels wide, `LdtkLayer.Map.SetCamera(x)` loads the columns that come into view. `ActiveArea` selects the objects inside an area, `CollisionGroup` finds contacts between rectangles and `FrameCadence` spreads some updates over several frames. [SDK technical reference](https://github.com/Animapix/SnesCS/blob/main/docs/SDK.md)

## License and sources

[SDK sources and contributions](https://github.com/Animapix/SnesCS). Animapix files are under the MPL 2.0. The Asar notices are included under `tools/Tools/Asar`.
