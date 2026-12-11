# Build and compilation

[SDK reference](../SDK.md) · Resource formats, packed files, attributes, compilation, structs, fast code and memory.

## Resources

PNGs are referenced by their path relative to the project. A PNG at the root or directly in `Resources` can also be reached by its file name.

The compiler reads the `Resources`, `Assembly`, `Programs` and `Cartridges` folders, and the optional `AudioDriver.spc` and `ChipData.bin` files at the root of the game.

The table below lists the files that `Resources` prepares by themselves. Any other file can live there too, such as an LDtk level, a Tiled map or a JSON file: the compiler reads it by its path only when the code uses it, for example `new LdtkLayer("Resources/Level.ldtk#Level_0/Ground")`.

| Project file | Preparation and use |
|---|---|
| `Resources/*.png` | Non-interlaced PNG, 8-bit RGB/RGBA or indexed. Width and height multiples of 8, at most 65,536 pixels. Uses binary transparency and up to 15 opaque colors after conversion to 15-bit color. A PNG at the root of the game is also accepted. |
| `Resources/*.txt` | Up to 32 lines of 32 printable ASCII characters. Produces a `.map` file with the same name, a 2,048-byte map, when the code asks for it with `[RomResource("name.map")]`. Other text files, such as notes, can stay in `Resources` as long as the code does not ask for their map. Load the font tiles separately, in ASCII order starting from the space, and configure the background layer to show the map. |
| `Resources/*.bin` | Raw data from 1 to 32,768 bytes inclusive. Beyond that, the diagnostic gives the file, its size in bytes, the limit per ROM resource and the exact overflow. Get their address with `[RomResource(fileName)]` and read them with `Bus.Read8`, or transfer them by DMA. |
| `*.wav` | 16-bit mono PCM WAV at 22,050, 32,000 or 44,100 Hz. The compiler resamples 22,050 and 44,100 Hz sources to 32,000 Hz before BRR encoding. WAVs directly under `Audio/` keep their indices from 1 in ordinal name order. WAVs in other folders are included when referenced and reached by path. Instrument 0 is reserved for the built-in wave. Everything must fit in audio RAM. |
| `*.mid`, `*.midi` | MIDI 0 or 1 in ticks per quarter note. Export the notes and the tempo with program 0, at most seven simultaneous notes (six with two sound effect voices) and explicit note ends. The compiler converts the durations for the chosen region. |

## Packed files

`Packed` keeps a file compressed in the ROM and expands it into a `byte[]` in WRAM when the game needs it: level descriptions, text, data tables, tiles to modify before sending them to VRAM. For data that goes straight to VRAM, such as tiles or a tilemap saved as a `.bin` of VRAM words, use [`Video.LoadPackedVram`](video.md#video), which needs no array.

```csharp
var room = new byte[Packed.Size("Levels/room2.bin")];
Packed.Unpack("Levels/room2.bin", room);
```

| Call | Result |
|---|---|
| `int Size(string fileName)` | Size of the file once expanded, read from the ROM. |
| `int Unpack(string fileName, byte[] destination, int offset = 0)` | Writes the whole file into the array from `offset` and returns its size, or returns 0 without writing anything when the file does not fit. |

Write the file name directly in the call: the compiler compresses the file at build time and reports an error for a name kept in a variable. A PNG gives its 4bpp tiles, as `Graphics.LoadBackground` loads them; any other file gives its bytes, from 1 to 65,535. Keep the file outside `Resources`, where every `.bin` file is also stored uncompressed. The build prints the size of the file and the size it takes in the ROM.

The compiler uses an LZ format: each token is either a run of 1 to 128 bytes stored as they are, or a copy of 3 to 130 bytes already written to the array, up to 65,535 bytes back. The file is cut into 8,192-byte chunks, so that each compressed chunk fits in one ROM bank, but copies can reach into earlier chunks. The 65816 routine copies the stored runs by words and the repeated runs with the `MVN` instruction. It uses $0C to $1F of the SDK direct page and takes about 190 bytes, plus 180 bytes for the C# methods, only in games that call `Packed`.

Measured in Mesen PAL, during forced blank:

| File | Raw → in ROM | `Unpack` |
|---|---|---|
| Test file: a tilemap, random bytes, zeros, text, a repeated pattern and a far copy | 28,549 → 7,662 bytes (27 %) | 114 ms |
| Mushroom Quest terrain tiles (`terrain_tileSheet.png`) | 10,752 → 3,985 bytes (37 %) | 67 ms |

The time grows with the number of tokens more than with the size: files with long repeats expand faster. Unpack during a transition, not during play. The work space is the destination array; the routine needs no buffer. [Test](../../Tests/Graphics/Unpack.cs.txt)

## Attributes

These two attributes describe a method to the ROM compiler. Their argument is a string literal.

| Declaration | Effect in the ROM |
|---|---|
| `[RomResource(string fileName)]` on a parameterless `static int` method | A call gives the address of the resource on the bus. The name is available in the read-only `FileName` property of `RomResourceAttribute`. |
| `[Routine65816(string symbol)]` on a parameterless `static void` method | A call runs the assembly routine with this symbol. The read-only `Symbol` property belongs to `Routine65816Attribute`. |

PNG resources generate the `.tiles` (tiles) and `.pal` (palette) suffixes.

The `Assembly/*.asm` files are linked with the 65816 code. A routine called through the attribute enters and leaves with A, X and Y in 16 bits, DBR and direct page at zero, and returns with RTS. An interrupt handler must preserve the registers and return with RTI. Programs for another processor go under `Programs/*.asm` and are assembled separately with Asar. [Interrupts and video modes](../../Examples/VideoModes) · [Super FX program](../../Tests/Hardware/SuperFXCartridge)

## Compilation

The compiler recognizes common sequences of operations on `int` values and directly generates the 65C816 instructions to copy, add, subtract or compare them. It can also read or write the field of a simple property directly. An accessor that runs extra code keeps that behavior. Calculations and comparisons keep their 32-bit precision.

When a condition tests whether an integer field is zero, the compiler can test its two 16-bit words directly. Likewise, a value read from a 32-bit integer array can be used directly in an assignment or a comparison. Both cases avoid a round trip through the stack. The array read keeps its reference and index checks.

For a recognized increment or decrement of a field, the compiler rewrites the high word only on carry or borrow. For example, going from 65,535 to 65,536 changes both words, while going from 10 to 11 only changes the low word.

For conversions between pixels and cells, the compiler uses shifts or masks in the common cases of multiplication, division or remainder by 8 or 16. These optimizations also apply when the cell size is only known at run time.

The compiler keeps C# values on the console's stack while it computes. A last pass removes the trips through the stack that are not needed: a value pushed then pulled a few instructions later is read directly from where it comes from, a local variable, a constant, a register or an object field. Labels are kept only where a branch arrives, so the pass also works across array and reference checks. The result, the registers and the flags that the following code reads stay the same. On the bench (`Run.cmd bench`), this pass saves 30% of the time on a loop over a `byte` array, 22% on calls to a static method, 25% on 32 sprite writes. In Mushroom Quest, the average time per frame goes from 6.51 to 5.65 ms and the code from 99,114 to 92,019 bytes.

The second translation also uses the label positions of the first one: a conditional jump to a nearby label becomes a short branch. Direct page addresses $28 to $FF hold the variables of the methods closest to `Main`, which stay active during the whole frame loop; a direct page access is one byte shorter. While it translates an expression, the compiler keeps the last constants and variables read aside instead of pushing them on the stack: an assignment or a call argument copies them directly to their destination. A local variable is cleared on entry only if a path can read it before writing it. A `bool`, `byte` or `ushort` variable always has a zero high word, so tests and comparisons on it read only the low word.

In the game's `.csproj` file, the following properties go in `<PropertyGroup>`. The NuGet package adds the target that builds the ROM after the C# compilation by itself.

| Property | Default value | Use |
|---|---|---|
| `SnesTitle` | `SNESCS` | ASCII title in the header, up to 21 characters. The output file name follows the project's assembly name. |
| `SnesRegion` | `NTSC` | Choose `PAL` or `NTSC`. A movement expressed in pixels per frame depends on the console's frame rate. |
| `SnesCartridge` | `Standard` | Chooses the cartridge profile. The list gives the memory maps, the coprocessors and the operations actually tested for each one. [Profiles and hardware coverage](../HARDWARE-COVERAGE.md) |
| `SnesCode` | Automatic selection | `MultiBank` forces the code to be placed over several banks. A single method must fit in 32 KB. |

### Structs

A `struct` declared in the game is a value: assigning it, passing it to a method or returning it copies its fields, and no memory is allocated on the heap.

```csharp
struct Position
{
    public int X, Y;
    public Position(int x, int y) { X = x; Y = y; }
    public void Move(int dx, int dy) { X += dx; Y += dy; }
}

var start = new Position(16, 32);
var current = start;      // a copy: start keeps 16, 32
current.Move(4, 0);
```

A struct can hold `int`, `bool`, `byte`, `ushort`, references (arrays, objects, strings) and other structs, up to 16 values in all. It can be a local variable, a parameter, a return value, a static field, a field of a class or an element of an array. Constructors, methods, properties and operators such as `+` or `==` work as in C#. `ref` and `out` parameters, interfaces, conversions to `object` and two-dimensional arrays of structs are not available.

```csharp
var enemies = new Position[8];     // 8 positions cleared to zero, 68 bytes of heap
enemies[2].X += 3;                 // changes the element in the array
var copy = enemies[2];             // a copy of the element
```

The compiler flattens the struct: each field takes the place of a separate `int` variable, in the frame of the method, in the static fields or inside the object. A field of a local or static struct is read and written like a variable. Measured in Mesen PAL, 100 additions to the two fields of a local struct take 3.73 ms, against 3.46 ms for two static `int` variables and 9.51 ms for the two fields of an object. A copy of a two-field struct takes 0.024 ms. 100 `new Position(i, y)` take 8.26 ms, against 13.34 ms for 100 objects, which also use up 800 bytes of heap. A call to a method of the struct, such as `Move`, passes the address of the struct and costs about as much as a method of an object. In an array, the elements follow each other, so an array of 10 two-field structs takes 84 bytes, against 44 bytes for an array of references plus 80 bytes for 10 objects. 100 additions to the two fields of an element take 5.84 ms, against 7.81 ms for an array of objects and 7.30 ms for two `int` arrays: the address of the element is computed once and kept for the fields that follow, as long as the array and index variables do not change. Reading or writing a whole element takes 0.046 ms. Games without a `struct` keep exactly the same code.

### Generic classes

A class declared with type parameters, such as `FixedList<T>` or a `Pool<T>` written in the game, is compiled once for each type used with it: `Pool<Shot>` and `Pool<Enemy>` become two separate classes, with no conversion to `object`. A generic class must derive directly from `object`; generic methods, generic structs and generic interfaces are not available.

### Writing fast code

The way a line is written changes its cost on the 65C816 more than on a PC. Measured in Mesen PAL, 100 loop iterations, loop cost removed:

| Code | Cost | Faster version | Cost |
|---|---:|---|---:|
| `mover.X += mover.Speed;` with object fields | 6.1 ms | `x += speed;` with local variables, written back once after the loop | 1.0 ms |
| `bool ok = i > 10 && i < 50; if (ok) …` | 3.4 ms | `if (i > 10 && i < 50) …` | 1.5 ms |
| `total += i;` with `byte` or `ushort` | 2.6 / 2.3 ms | the same with `int` | 1.0 ms |
| `i * 8 + i / 4` | 8.2 ms | `(i << 3) + (i >> 2)` costs the same | 8.2 ms |

- **Copy object fields into local variables** before a loop or a long calculation, then write them back once. Static fields cost almost as little as locals (1.2 ms in the same test).
- **Write the condition in the `if`.** A `bool` variable makes the compiler build the value 0 or 1, then test it again.
- **Keep `int`.** Every variable takes four bytes whatever its type, and C# turns `byte` and `ushort` arithmetic into `int` and cuts the result back at each write. `short` is not available (`SNES012`). Use `byte[]` to save memory in large tables.
- **Keep multiplications, divisions and shifts out of the code that runs every frame.** They cost about eight times an addition, and a shift is not faster than a multiplication by a power of two. Compute the value once and keep it, or add a step at each frame instead of multiplying.

To find the methods worth rewriting, measure before changing anything. In VS Code, the **Time per frame** section of the SnesCS extension plays the game by itself in Mesen for a few seconds and lists the methods of the game that take the most time. From a clone of the SnesCS repository, `.\Bench\Profile.ps1 -Game <game folder>` gives the same measure for every method and SDK routine, in more detail but more slowly.

### Choosing between Standard and FastROM

`Standard` is the default LoROM profile. Use it if the read speed supported by the cartridge is unknown. The optional `LoROM-FastROM` profile suits emulators that reproduce FastROM accesses, such as Mesen, and physical cartridges whose maker confirms FastROM support for the model used.

To try FastROM for one build, from the game's folder:

```sh
dotnet build -p:SnesCartridge=LoROM-FastROM
```

To keep this choice, add the property to the project's `<PropertyGroup>`:

```xml
<SnesCartridge>LoROM-FastROM</SnesCartridge>
```

Remove the property or set it to `Standard` to go back to the default setting. To compare the two ROMs, copy the first one under another name before building the second: the output keeps the same name.

The choice is made at compile time and applies to the whole game. The compiler fills in the fast LoROM header and generates the startup code that enables `MEMSEL` and moves execution to the fast mirror of the ROM. Processor reads in this area take less time. The gain depends on the share of these reads in the work of each frame. RAM and sprite display limits keep their usual characteristics.

### Compilation errors

When your code uses a C# construct that the Super NES cannot run, for example `System.Console.WriteLine` or a `float`, the error gives the file and the line:

```text
Enemy.cs(9,13): error SNES010: .NET function not available on the Super NES: Console.WriteLine (Enemy.Update, IL_0019, call)
```

VS Code, Rider and Visual Studio underline the line and open the file when you click. The end of the message, in parentheses, gives the method and the position of the instruction in the compiled code. Each family of errors has its own code:

| Code | Cause | Usual fix |
| --- | --- | --- |
| `SNES010` | .NET function: `Console`, `Math`, `File`… | SDK tools, or a calculation written with an `if` |
| `SNES011` | `float`, `double`, `decimal`, `long`, `ulong` | `int`, and [Subpixel](gameplay.md#subpixel) for fine movement |
| `SNES012` | Type not available: `List<T>`, `Random`, `char`, two-dimensional array of structs, interface… | [FixedList](collections.md#fixedlist) or fixed-size array, [GameRandom](gameplay.md#gamerandom), class, `virtual` method |
| `SNES013` | Lambda, `Func`, `Action`, event | Direct method call |
| `SNES014` | `try`, `catch`, `finally`, `using` | Check error cases with `if` |
| `SNES015` | Method that calls itself | `for` or `while` loop |
| `SNES016` | Text built during play: `+`, `$"…"`, `ToString()` | Fixed text, then `WriteNumber` ([Number display](text.md#number-display)) |
| `SNES017` | Other C# operation not translated | Split the line into simpler steps |
| `SNES018` | `Main` with parameters or a return value | `static void Main()` |
| `SNES002` | Other rejected construct | Read the message |

The SnesCS extension for VS Code explains each of these codes when you hover over the underlined line, and with the "Why this error?" quick action.

To find the line, the SnesCS compiler reads the game's debug symbols. They are produced by default in the Debug configuration. If the project turns them off with `<DebugSymbols>false</DebugSymbols>`, the `SNES001` error only gives the method and the position in the compiled code. This setting can produce slightly more compact code: with symbols, the C# compiler keeps some local variables it would otherwise remove.

Other errors, such as a missing or oversized resource, are still reported as `SNES001` on the game's `.csproj` file.

## Memory

One- and two-dimensional arrays of `byte`, `ushort` and `int` use 1, 2 and 4 bytes per element respectively. A rectangular array adds eight bytes of metadata. Indices start at zero. `GetLength(dimension)` returns the length of the given dimension and `Length` the total number of elements. Numeric elements are initialized to zero when there is no initializer.

After each successful build, the compiler writes `snes-budget.json` in the project's intermediate folder, for example `obj/Debug/net10.0/`. All sizes are in bytes:

| Field | Content |
| --- | --- |
| `rom.used`, `rom.size`, `rom.limit` | Bytes used in the cartridge, size of the produced ROM, maximum size of the cartridge profile |
| `rom.parts` | Breakdown of `rom.used`: `code`, `graphics`, `levels` (LDtk), `audio`, `text`, `other` |
| `variables` | Static fields, parameters and local variables in low WRAM, and their limit |
| `stack` | Hardware stack of the deepest call chain from `Main`, and its limit |
| `audio` | Audio RAM of the fullest bank out of 65,536 bytes, and number of banks. Missing without an audio driver |

The compiler also writes `snes-code.json` in the same folder. It lists each translated method, the bytes of its code and the bytes of its static variables (parameters and locals), largest code first. Use it to find the methods to simplify when the code takes too much ROM.

Two methods that are never running at the same time share the same bytes for their parameters and locals. The compiler translates the game twice: the first pass finds which methods call which, the second places each method's variables just above those of all its callers. The `variables` figure is therefore the deepest chain of calls, plus the static fields, and not the sum of all the methods. In Mushroom Quest it falls from 3,068 to 736 bytes, direct page included.

The object heap and video memory depend on what the game loads during play: the report does not measure them. The SnesCS extension for VS Code shows this report as gauges.

Objects and arrays are allocated on the WRAM heap from `$7E2000`, without a garbage collector. A capacity overflow or an out-of-range index triggers the runtime's safety stop. The OAM copy takes addresses `$0200` to `$041F` of low WRAM. The DMA channels used by the SDK are 0 for OAM, 1 for video and the transfer queue, 3 for S-DD1, and 7 down to 2 for [raster effects](video.md#raster-effects): see [Hardware ownership](hardware.md#hardware-ownership). [Supported C# and compilation errors](#compilation-errors)

### Debugging in Mesen

Each build also writes the debugger labels next to the ROM, for example `bin/Debug/net10.0/Game.mlb` beside `Game.sfc`. Mesen 2 loads this file with the ROM. Its disassembly then shows `Player_Update` instead of an address, a breakpoint can be set on a method by its name, and the memory viewer and the watch list show the variables by name. The ROM itself does not change: it is identical byte for byte with or without the file.

| Label | Memory | Example |
| --- | --- | --- |
| Each translated method, over all its bytes | PRG ROM | `Player_Update`, `Player_Update+12` inside it |
| SDK native routines | PRG ROM | `frame`, `frame_transfers`, `set_packed_sprite` |
| Static fields | Low WRAM | `Game_score` |
| Parameters and locals of a method | Low WRAM | `Game_Add_amount`, `Game_Add_total` |
| OAM copy and transfer queue | Low WRAM | `SuperNes_OamCopy`, `SuperNes_Video_TransferQueue` |

Mesen only accepts letters, digits and `_` in a label: the dots of the C# name become `_`, and the comment of each label keeps the exact C# name. A constructor becomes `Player__ctor`. Locals take their names from the PDB of the debug build. Without symbols, they are called `local0`, `local1` and so on.

Two methods that never run at the same time share the addresses of their variables (see [Memory](#memory)). Such an address takes a neutral label, for example `frame_0030`, and its comment lists every variable that uses it, such as `Player.StartAt.start` and `Coins.Place.locations`. In Mushroom Quest, 130 of the 182 low WRAM labels name a single variable or buffer.

Mesen reloads the file at each ROM load while the automatic loading of MLB files stays enabled in the integration settings of its debugger (`AutoLoadMlbFiles` in Mesen's `settings.json`). When the reset of labels on import is enabled as well (`ResetLabelsOnImport`), labels added by hand in Mesen for this ROM are replaced at each load. Writing the file takes about 25 ms in a Mushroom Quest build (50 KB, 492 labels). [Test](../../Tests/Debugger/MesenLabels.cs.txt)
