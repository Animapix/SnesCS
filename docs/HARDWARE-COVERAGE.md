# SnesCS 0.4.0 hardware coverage

Test status as of December 4, 2026. **Mesen** means Mesen 2 on Windows. **Snes9x** means the Snes9x 1.63 libretro core, revision 204ea1c. The results cover the operations given in the tables.

## Standard console

| Area | Available feature | Evidence and scope |
|---|---|---|
| BG1 and LDtk scrolling | LDtk layer up to 8,192 pixels per axis, within the cartridge capacity. Transfer of incoming rows and columns, and reload of the view after a camera jump. | On a 32-screen PAL path with 16-pixel tiles, Mesen measured 2,960 consecutive updates without a missed refresh, U-turns and respawn included. The NTSC test with 8-pixel tiles also checks the VRAM entries and the end of the transfers during VBlank. On two maps of 200 × 200 tiles (8 × 8 and 16 × 16), the Mesen test checks the visible cells and the scroll registers over 1,000 moves per map, then checks that the map is restored. |
| 5A22 / 65816 CPU | 256 opcodes, addressing modes, short and long branches, calls across banks | 256 encoding vectors with their operands. The ROMs exercise a subset of the instructions. The timings of each opcode, the M/X states and the revision differences need a separate campaign. |
| Bus and memory | Eight-bit C# access to a 24-bit address, two accessible WRAM banks, object allocation, uncached register access | The tests exchange data between C#, WRAM, the PPU and the cartridge chips. Low WRAM is shared with the allocator and the stack. |
| Interrupts | Configurable native and emulation vectors, assembly routines | The PAL bench observes a repeated vertical IRQ and NMI. The other vectors are built but not all of them have a run test. |
| PPU | Modes 0 to 7, VRAM/CGRAM/OAM access, sprites, Mode 7 matrices, tiles, scrolling, mosaic, windows and access to the blending registers | **VideoModes** really changes mode with R. The test checks the eight values, a rendered pattern and two distinct brightness bands in each mode. **TheCrossing** uses BG1 and OBJ together. The combinations of priorities, windows, color math, interlace and OBJ sizes are not all covered. |
| DMA and HDMA | Configuration of the eight channels, B-bus port selection, direction, addressing mode and indirect bank | DMA to VRAM, CGRAM and OAM. Direct HDMA on brightness with pixel measurement. Edge-case timings and channel conflicts are still to be characterized. |
| Audio | Loading on the SPC700, editable assembly source, communication, S-DSP register writes, eight addressable voices, WAV import to BRR, MIDI 0/1 sequencer with tempo, pitches and volumes | **TheCrossing** programs two voices. Mesen observes the KEY ON commands of the music and the sound effect. Snes9x measures non-silent PCM output. Echo settings and all envelope profiles do not have dedicated acoustic tests. |
| Controllers | 12 buttons, two ports, four automatic registers, strobe and raw serial lines | Separate moves, Start and R injected in Mesen. Serial reading is available to write accessory protocols. Multitap: five players through `Multitap`, checked in Mesen with its multitap and a scripted one. The mouse, multitap, Super Scope and Justifier paths are still to be validated with their devices. |
| Regions | NTSC and PAL headers, wait for the hardware refresh | The game runs in NTSC. **VideoModes** runs with its PAL header. A duration expressed in frames varies with the region. |
| ROM / SRAM | LoROM, HiROM, ExHiROM, resources spread over banks, long calls, SRAM of the relevant profiles | Multi-bank game run. A project with 55 methods automatically triggered multi-bank placement and returned the expected value in Mesen. Read-after-write benches through two LoROM and HiROM SRAM mirrors. Extended header used in the S-RTC probe. Persistence on a real battery is still to be checked. |
| Full game | Title, enemies, collisions, sound, victory, defeat and restart | Automated 1,800-frame test and heap measurement. Objects are reused between two rounds. |

## Cartridge chips

The name in the **Profile** column is used as the value of the **SnesCartridge** MSBuild property. The chips on a cartridge board have their own protocols. The recognized titles, memory maps and firmware vary between emulators. The Snes9x probes use its high-level emulation, and the kit provides no commercial firmware.

| Profile | Check performed | Emulator |
|---|---|---|
| SA1 | The S-CPU installs the reset vector, releases the SA-1 and reads the message 7 written by the second processor. The result sets the sprite position. | Mesen |
| SuperFX | A program assembled for the GSU loads 42 into R0 and stops. The S-CPU waits in WRAM, gets R0 and shows the sprite at X = 106. | Mesen |
| OBC1 | Write to object 7 through the OBC1 port, then read at the address computed by the chip. | Mesen |
| CX4 | Write to a Cx4 register and read back through its mirror. The probe covers the register interface. | Mesen |
| SDD1 | Bank selection and decompression by DMA to WRAM. The 16 bytes obtained are compared between Mesen and Snes9x. | Mesen |
| SPC7110, SPC7110-RTC | The chip computes 6 × 7 and decompresses a block in mode 0. The ROM checks the 16 bytes of the result. The second profile also declares the RTC-4513. The clock commands and the other decompression modes are still to be tested. | Mesen |
| DSP1 | Fractional multiplication giving 42. | Snes9x |
| DSP2 | Multiplication of two words. | Snes9x |
| DSP3 | Conversion of a 2D coordinate to a linear index after setting the dimensions. | Snes9x |
| DSP4 | Multiplication through the two-byte command protocol. | Snes9x |
| ST010 | Multiplication command and reading of the result in shared RAM. | Snes9x |
| ST011 | Reaction of the response RAM to command 4 in the Snes9x high-level model. | Snes9x |
| ST018 | Response $81 to a command sequence. The Snes9x high-level model can also return $81 when idle. This run does not prove that the ARM firmware runs. | Snes9x |
| SRTC | Clock read protocol, delimiter and seconds digit. | Snes9x |
| MSU-1 (any profile) | Detection by identifier, track missing, looped and one-shot tracks, stop, volume, data stream read byte by byte and by DMA to WRAM and VRAM; without the files, every call refused. A run on an FXPak is still to be done. | Mesen |

The **Standard** profile is the base LoROM. The optional **LoROM-FastROM** profile enables fast ROM accesses. The SDK test checks the header and runs the ROM in Mesen. See [the FastROM setting and compatible hardware](sdk/build.md#choosing-between-standard-and-fastrom). The other profiles without a coprocessor are **HiROM**, **ExHiROM**, **LoROM-SRAM** and **HiROM-SRAM**. The kit can produce the headers and call the interfaces above. Per-command tests and more advanced examples are still to be written, in particular Super FX polygon drawing, Cx4 operations, SA-1 transfers, the other S-DD1/SPC7110 decompression streams and the DSP variants. Super Game Boy, Satellaview, specialized accessories and unofficial boards have no validation chain in this version.

## Repeat a measurement

For the SA-1, build [Tests/Hardware/SA1Cartridge](../Tests/Hardware/SA1Cartridge) and pass the ROM and **verify.lua** to Mesen, or use `Scripts\Run.cmd suite` from the root of the repository. For the game, the same suite checks the content of VRAM, the OAM, the SPC700 audio writes and the stability of the heap. In [Tests/Hardware/CartridgeTests](../Tests/Hardware/CartridgeTests), the raw result of the probe is written at $7F2004 and its signature at $7F2005. The expected value is 42 followed by $A7. The profiles tested in Mesen also check the resulting sprite position.

To repeat a probe in Snes9x from PowerShell:

```powershell
dotnet build Tests/Hardware/CartridgeTests -p:SnesCartridge=DSP3
python Tests/Libretro.py $env:SNESCS_SNES9X Tests/Hardware/CartridgeTests/bin/Debug/net10.0/Cartridge-DSP3.sfc
```

The reference for registers, memory maps and protocols is [Fullsnes](https://problemkaputt.de/fullsnes.htm). The encoding vectors were cross-checked with [the bass 65816 table](https://github.com/ARM9/bass/blob/master/bass/data/architectures/wdc65816.arch). The differences in cartridge detection and emulation can be looked up in the [Mesen](https://github.com/SourMesen/Mesen2) and [Snes9x](https://github.com/snes9xgit/snes9x) projects.
