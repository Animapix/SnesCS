# Hardware

[SDK reference](../SDK.md) · Hardware ownership, bus access, DMA, cartridge chips, MSU-1 and registers.

## Hardware ownership

Several parts of a game write to the same hardware: the SDK sends the sprite table by DMA, a raster effect runs on an HDMA channel, the game may have its own HDMA table. When two of them take the same channel, the same sprite slots or the same VRAM words, the picture breaks in ways that are hard to trace. The SDK keeps track of who holds what and reports an overlap as soon as it is declared.

### What each SDK operation uses

| Operation | DMA channel | Memory | When it writes |
|---|---|---|---|
| `SnesConsole.WaitForFrame` | 0 | OAM, from the copy at `$0200`–`$041F` of low WRAM | start of each vertical blank |
| `Video.Load…`, `Tilemap`, `VideoScene.Load` | 1 | VRAM, CGRAM | at once: during forced blank |
| [Transfer queue](video.md#transfer-queue), dynamic sprites | 1 | VRAM, CGRAM | vertical blank, right after the sprite table |
| [RasterEffect](video.md#raster-effects) | 7 down to 2, one per effect | its table on the WRAM heap | every line of the picture, once started |
| `Sdd1.Decompress` | 3, from its first call | WRAM | at once |
| `Graphics.ReserveSpriteTiles`, sprite loaders | — | OBJ tiles | at load time |
| `VideoScene` reservations | — | VRAM words, colors | at `Load` |
| `SpriteRange` | — | OAM slots of the copy | when drawing |

### DMA channels

- `int Dma.Reserve(int channel = -1)` reserves a channel for the game's own DMA or HDMA and returns it. With `-1`, it takes the first free channel from 7 down to 2. It returns `-1` when the channel is already held, or when the six channels are taken.
- `void Dma.Release(int channel)` stops a channel of the game and makes it free again.
- `int Dma.OwnerOf(int channel)` returns the holder of a channel: a `HardwareOwner` constant, `None`, `Sdk`, `Sdd1`, `RasterEffect` or `Game`. Channels 0 and 1 always belong to the SDK.
- `Dma.ConfigureHdma` on a free channel makes it the game's, as if the game had reserved it. On a channel held by the SDK, the S-DD1 or an effect, it reports an overlap and writes nothing.
- `Dma.EnableHdma(mask)` only switches the game's channels: a raster effect keeps running when the game calls `EnableHdma(0)`. A bit set for a channel of another holder reports an overlap.

A game that keeps its HDMA tables next to raster effects can therefore call `Dma.ConfigureHdma` and `Dma.EnableHdma` as before: the effects take the channels left free. `Dma.Configure`, `Dma.Transfer` and `Bus` writes to `$4300`–`$437F`, `$420B` or `$420C` are not checked: they stay under the caller's responsibility.

### Sprite slots and video memory

A `SpriteRange` claims its slots when it is created. A range that overlaps another one still draws, but the overlap is reported with its first slot. `range.Release()` hides the slots used by the range and gives them back, for example before a new level creates its own ranges. Declare a range for the slots the game fills by hand with `Ppu.SetSprite` or `SpriteImage.Draw`: the automatic ranges and the manual slots then cannot meet without a report.

`Graphics.ReserveSpriteTiles` and the reservations of a [VideoScene](video.md#video-memory-plan-and-scene-loads) already refuse an overlap and return `-1`. With an explicit base, the overlap is now also reported, with its first OBJ tile, VRAM word or color. An automatic placement that finds no room returns `-1` without a report: it is a lack of room, not an overlap.

### Reading the overlaps

| Member of `Ownership` | Value |
|---|---|
| `int ConflictCount` | Number of overlaps reported since the start or since `ClearConflicts()` |
| `int ConflictResource` | Kind of the last one: a `HardwareResource` constant, `DmaChannel`, `SpriteSlot`, `VramWord`, `SpriteTile` or `Color` |
| `int ConflictIndex` | Its channel, slot, VRAM word, OBJ tile or color |
| `int ConflictHolder` | For a channel, its holder: a `HardwareOwner` constant. `None` for the other resources |
| `void ClearConflicts()` | Forgets the overlaps reported so far |

In Mesen, these values are in the static variables of `SuperNes.Ownership`, named by the [debugging labels](build.md#debugging-in-mesen).

### Diagnostic builds

Set `<SnesDiagnostics>true</SnesDiagnostics>` in the project's `PropertyGroup`, or build with `-p:SnesDiagnostics=true`. The first overlap then stops the ROM on the safety stop: HDMA off, no layer, red screen. In Mesen, the call stack names the game method that declared the overlap, and `Ownership` gives what overlapped. The checks cost the same in both builds; only the stop changes. [Test](../../Tests/Graphics/Ownership.cs.txt)

### Cost

Measured in Mesen PAL: `Dma.Reserve` 0.32 ms, `Dma.ConfigureHdma` 0.60 ms, `Dma.EnableHdma` 0.29 ms, `Dma.OwnerOf` 0.20 ms, `Dma.Release` 0.31 ms. Creating a `SpriteRange` costs 1.6 to 1.9 ms whatever its size, and `Release` 1.4 ms: create the ranges at load time. Measured with Bench/Bench.ps1, Mushroom Quest keeps the same time per frame, 4.82 ms on average and 8.72 ms at worst; its code grows by about 900 bytes and its variables by 32 bytes. A game that only loads sprites, such as TheCrossing, takes 89 bytes of code and 16 bytes of variables more.

## Bus

- `int Read8(int address)` — Reads one byte at the given 24-bit address on the console bus. Returns an integer from 0 to 255. Reading a register can acknowledge an event or advance a device.
- `void Write8(int address, int value)` — Writes the low byte of value at the 24-bit address. Use the Registers constants to identify the hardware ports.
- `void WriteTwice(int port, int value)` — Low byte, then high byte, to the same port: the background scroll registers ($210D-$2114) and the Mode 7 matrix ($211B-$2120) latch two writes.
- `void Write16(int address, int value)` — Low byte at address, then high byte at address + 1: VMADDL/VMADDH, VMDATAL/VMDATAH with VMAIN bit 7 set, DMA registers.
- `int Read16(int address)` — Byte at address, then byte at address + 1, each read once, as a value from 0 to 65,535.
- `void SetVramAddress(int wordAddress)` — VMADDL then VMADDH. VRAM is addressed in words of two bytes: byte 0x4000 is word 0x2000. Bit 15 is dropped.

Each call is one 8-bit access per byte, in the order written: the compiler never merges, reorders or repeats them, which matters for registers that react to a read or count writes. When the address is a constant, `Read8` and `Write8` compile to one long access without the bank check that a variable address needs. Measured in Mesen, without the call around it: `Write8` of a constant to a constant address 58 master cycles instead of 368, a variable value 194, `Read8` 276 instead of 450. Mushroom Quest has 480 bytes less code.

Reading VRAM goes through a prefetch latch: writing VMADD loads the word at the new address, each read of RDVRAMH (with VMAIN bit 7 set) returns the latch, reloads it from the current address, then increments the address. After `SetVramAddress(a)`, the first two `Read16(Registers.RDVRAML)` both return word a, the third returns word a + 1. The [test](../../Tests/Hardware/BusAccess.cs.txt) traces every access in Mesen and checks addresses, values, order and this latch.

## MemoryView

A window on the bus with a start address, a length and a write permission. Reads outside the window return -1 and writes are refused, instead of reaching the next resource or a register.

```csharp
[RomResource("level.bin")] static int Level() => 0;

var level = new MemoryView(Level(), 300);         // read-only: ROM
var rooms = new byte[64];
level.CopyTo(10, MemoryView.Of(rooms), 0, 64);     // bytes 10 to 73 of the file
int first = level.Read8(0);                        // -1 past the end
```

| Member | Role |
|---|---|
| `MemoryView(int address, int length, bool writable = false)` | Opens a window. Work RAM ($7E0000-$7FFFFF) may be writable and may cross from $7E to $7F. Any other window is read-only, stays in one bank and, in banks $00-$3F and $80-$BF, in the ROM half $8000-$FFFF. An invalid window, such as a register range or a negative length, has a length of 0. |
| `MemoryView.Of(byte[] array)` | A writable window on the elements of an array. |
| `Address`, `Length`, `IsWritable` | Description of the window. |
| `int Read8(int index)`, `int Read16(int index)` | Byte, or little-endian word, at index; -1 outside the window. |
| `bool Write8(int index, int value)` | Writes a byte; false outside the window or on a read-only window. |
| `bool CopyTo(int index, MemoryView target, int targetIndex, int count)` | Copies count bytes, also inside one window: overlapping ranges are copied as through a buffer. False, with nothing copied, when a range leaves its window or the target is read-only. A count of 0 succeeds. |

The window uses the integers of the current profile; it is a class, not a `Span<T>`. Passing views by reference and `Span<T>` would be separate work.

Measured in Mesen PAL on 256 sequential bytes of work RAM: a loop of `Bus.Read8` 14.5 ms, a loop of `MemoryView.Read8` 27.4 ms (the bounds checks double the cost), `CopyTo` 2.3 ms (a 65816 byte loop). `new MemoryView` costs 0.34 ms. For sequential work, copy the bytes into an array once, then read the array. The [test](../../Tests/Storage/MemoryView.cs.txt) checks zero bytes, bank ends, overlapping copies both ways, read-only ROM and invalid addresses.

## Dma

- `void Configure(int channel, int mode, int portB, int address, int length)` — Prepares channel 0 to 7. mode contains the bits of the DMAP register (direction, step and transfer pattern). portB is the low byte of the destination or source register on bus B. address is the 24-bit address on bus A. length counts bytes on 16 bits. The hardware value 0 means 65536 bytes.
- `void Transfer(int mask)` — Starts the channels of the mask at once, one bit per channel. `Dma.Transfer(2)` starts channel 1.
- `void ConfigureHdma(int channel, int mode, int portB, int table, int indirectBank)` — Prepares a channel for a per-line transfer. table is the 24-bit address of the HDMA table. indirectBank is the bank number of the data in indirect mode. The table address, its content and the mode must match. A free channel becomes the game's; a channel of the SDK, the S-DD1 or a raster effect is left alone and the overlap is reported.
- `void EnableHdma(int mask)` — Enables the game's HDMA channels of the mask and disables its other ones. A zero mask disables them all. The channels of raster effects and of the S-DD1 keep their state.
- `int Reserve(int channel = -1)`, `void Release(int channel)` and `int OwnerOf(int channel)` reserve, free and identify the channels: see [Hardware ownership](#hardware-ownership).

## Sdd1

- `void Decompress(int source, int wramOffset, int length)` — With the SDD1 profile, decompresses a stream from a LoROM resource address to a WRAM offset (0 to 0x1FFFF). length is the number of output bytes. Uses DMA channel 3 and the chip's C0–CF window. The first call takes channel 3; if a raster effect or the game holds it, the call reports the overlap and decompresses nothing.

## Spc7110

- `void StartBlock(int directory, int index, int offset)` — Selects the chip's data directory (24-bit address), the entry index and the 16-bit start position. Waits until the decompressor is ready. Use an SPC7110 or SPC7110-RTC cartridge and data in the chip's format.
- `int ReadByte()` — Returns the next byte of the decompression stream started by StartBlock.

## Msu1

The MSU-1 adds recorded audio tracks and a large data file to any profile. It exists on modern flash cartridges (FXPak) and in emulators such as Mesen. Its files sit next to the ROM and share its name: `game.msu` for data, `game-1.pcm`, `game-2.pcm`… for tracks (44.1 kHz stereo 16-bit PCM after an 8-byte header "MSU1" + loop sample).

```csharp
if (!Msu1.Detect() || !Msu1.PlayTrack(1, loop: true))
    Music.Play("theme.mid", true);     // no MSU-1 or no track: standard driver
```

| Member | Role |
|---|---|
| `bool Detect()` | Looks for the identifier "S-MSU1" and remembers the answer. Reads nothing else, so the data stream stays untouched. |
| `bool IsPresent` | Answer of the last `Detect`. |
| `bool PlayTrack(int track, bool loop = true, int volume = 255)` | Loads and starts a track. False, without playing, without an MSU-1 or when the track file is missing. |
| `void Stop()`, `void SetVolume(int volume)` | Stops the track; changes its volume from 0 to 255. |
| `bool IsPlaying` | True while a track started by `PlayTrack` plays. A track without loop stops at its end. |
| `void Seek(int offset)` | Moves the data stream to a byte offset of `game.msu`. |
| `int ReadByte()` | Next byte of the stream, or -1 without an MSU-1. |
| `bool Read(byte[] destination, int offset, int count)` | Reads bytes into an array by DMA (channel 1). False when the range leaves the array. |
| `bool ReadToVram(int vramWordAddress, int count)` | Copies an even number of bytes of the stream to VRAM by DMA (channel 1), during forced blank or VBlank. |

Without an MSU-1, every call does nothing and returns false or -1. Call `Seek` before the first read: in Mesen, a read of the data port before any seek leaves the stream unreadable. The [test](../../Tests/Hardware/Msu1.cs.txt) runs in Mesen with a looped track, a short track, a missing track and a data file, then without any MSU-1 file. A run on an FXPak remains to be done (see [hardware coverage](../HARDWARE-COVERAGE.md)).

## Registers

Each constant is an integer address in bank 00. The names are listed in address order. For a DMA register of channel n, add `n << 4` to the address of channel 0. See the hardware manual for the meaning of each bit and the read and write restrictions. [Hardware coverage and references](../HARDWARE-COVERAGE.md)

| Addresses | Successive Registers constants |
|---|---|
| `0x2100` to `0x2104` | `INIDISP`, `OBSEL`, `OAMADDL`, `OAMADDH`, `OAMDATA` |
| `0x2105` to `0x210a` | `BGMODE`, `MOSAIC`, `BG1SC`, `BG2SC`, `BG3SC`, `BG4SC` |
| `0x210b` to `0x2110` | `BG12NBA`, `BG34NBA`, `BG1HOFS`, `BG1VOFS`, `BG2HOFS`, `BG2VOFS` |
| `0x2111` to `0x2114` | `BG3HOFS`, `BG3VOFS`, `BG4HOFS`, `BG4VOFS` |
| `0x2115` to `0x2119` | `VMAIN`, `VMADDL`, `VMADDH`, `VMDATAL`, `VMDATAH` |
| `0x211a` to `0x2120` | `M7SEL`, `M7A`, `M7B`, `M7C`, `M7D`, `M7X`, `M7Y` |
| `0x2121` to `0x2125` | `CGADD`, `CGDATA`, `W12SEL`, `W34SEL`, `WOBJSEL` |
| `0x2126` to `0x212b` | `WH0`, `WH1`, `WH2`, `WH3`, `WBGLOG`, `WOBJLOG` |
| `0x212c` to `0x2133` | `TM`, `TS`, `TMW`, `TSW`, `CGWSEL`, `CGADSUB`, `COLDATA`, `SETINI` |
| `0x2134` to `0x213a` | `MPYL`, `MPYM`, `MPYH`, `SLHV`, `RDOAM`, `RDVRAML`, `RDVRAMH` |
| `0x213b` to `0x213f` | `RDCGRAM`, `OPHCT`, `OPVCT`, `STAT77`, `STAT78` |
| `0x2140` to `0x2143` | `APUIO0`, `APUIO1`, `APUIO2`, `APUIO3` |
| `0x2180` to `0x2183` | `WMDATA`, `WMADDL`, `WMADDM`, `WMADDH` |
| `0x4016` to `0x4017` | `JOYSER0`, `JOYSER1` |
| `0x4200` to `0x4201` | `NMITIMEN`, `WRIO` |
| `0x4202` to `0x4206` | `WRMPYA`, `WRMPYB`, `WRDIVL`, `WRDIVH`, `WRDIVB` |
| `0x4207` to `0x420d` | `HTIMEL`, `HTIMEH`, `VTIMEL`, `VTIMEH`, `MDMAEN`, `HDMAEN`, `MEMSEL` |
| `0x4210` to `0x4215` | `RDNMI`, `TIMEUP`, `HVBJOY`, `RDIO`, `RDDIVL`, `RDDIVH` |
| `0x4216` to `0x421b` | `RDMPYL`, `RDMPYH`, `JOY1L`, `JOY1H`, `JOY2L`, `JOY2H` |
| `0x421c` to `0x421f` | `JOY3L`, `JOY3H`, `JOY4L`, `JOY4H` |
| `0x4300` to `0x4304` | `DMAP0`, `BBAD0`, `A1T0L`, `A1T0H`, `A1B0` |
| `0x4305` to `0x430a` | `DAS0L`, `DAS0H`, `DASB0`, `A2A0L`, `A2A0H`, `NTRL0` |
