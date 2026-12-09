## My first Super NES game

Install the **.NET 10 SDK** for your system. On a Mac, choose **Arm64** for an Apple Silicon Mac (M1, M2 or later) or **x64** for an Intel Mac. On Linux x64 or ARM64, follow the instructions for your distribution. The same template also works on Windows. [Download the SDK](https://dotnet.microsoft.com/download/dotnet/10.0) · [Install .NET on Linux](https://learn.microsoft.com/dotnet/core/install/linux)

Open the **Terminal** application on a Mac, or a terminal on Linux. Type `dotnet --list-sdks` and check that one line starts with `10.`. Then install the template once on your computer:

```sh
dotnet new install SnesCS.Templates
```

Go to the folder where you keep your games. The following commands create the `MyGame` folder, download SnesCS from NuGet on the first build and generate the ROM:

```sh
dotnet new snes -n MyGame
cd MyGame
dotnet build
```

The ROM is in `bin/Debug/net10.0/MyGame.sfc`, inside the `MyGame` folder. To play, open this file in a Super NES emulator that runs on your system, for example [Mesen 2](https://github.com/SourMesen/Mesen2/releases). The D-pad moves the first mushroom. Hold **B** to move the second one.

**Your first change.** In `Player.cs`, change `Speed` from `2` to `4`. Save, run `dotnet build` again and reopen the ROM in your emulator. You can then replace `Resources/mushroom.png` with your own 32 × 32 pixel drawing, with a transparent background and up to 15 opaque colors.
