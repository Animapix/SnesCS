# SnesCS SDK technical reference

Public types belong to the `SuperNes` namespace. Coordinates and sizes are in pixels unless stated otherwise. VRAM addresses are expressed in 16-bit words.

## Pages

- [Console and input](sdk/console-and-input.md): Start, frame loop, controllers, mouse and multitap.
- [Video](sdk/video.md): Sprites, backgrounds, palettes, PPU, color math, raster effects and tilemaps.
- [Text](sdk/text.md): Text windows, dialogues and number display.
- [Levels](sdk/levels.md): LDtk and Tiled import.
- [Gameplay](sdk/gameplay.md): Collisions, camera, subpixel movement, game math, random numbers and active areas.
- [Collections](sdk/collections.md): Fixed-capacity lists and slot pools.
- [Timing](sdk/timing.md): PAL/NTSC time base and frame cadence.
- [Audio](sdk/audio.md): Sound effects, echo, audio banks and MIDI music.
- [Saving](sdk/saving.md): Battery-backed saves.
- [Hardware](sdk/hardware.md): Hardware ownership, bus access, DMA, cartridge chips, MSU-1 and registers.
- [Build and compilation](sdk/build.md): Resource formats, packed files, attributes, compilation, structs, fast code and memory.

## Index

| Area | Types and topics |
|---|---|
| Initialization and input | [SnesConsole](sdk/console-and-input.md#snesconsole), [Controller](sdk/console-and-input.md#controller), [InputActions](sdk/console-and-input.md#inputactions), [Button](sdk/console-and-input.md#button), [Input](sdk/console-and-input.md#input), [SnesMouse](sdk/console-and-input.md#snesmouse), [Multitap](sdk/console-and-input.md#multitap) |
| Video | [Graphics](sdk/video.md#graphics), [Animation clips](sdk/video.md#animation-clips), [AnimationTransition](sdk/video.md#transitions-that-go-back), [Sprite ranges](sdk/video.md#sprite-ranges), [Pose sheets](sdk/video.md#pose-sheets), [LoadPoses](sdk/video.md#poses-of-several-sprites-with-loadposes), [Video](sdk/video.md#video), [Transfer queue](sdk/video.md#transfer-queue), [Palette](sdk/video.md#palette), [Ppu](sdk/video.md#ppu), [Color math and windows](sdk/video.md#color-math-and-windows), [Raster effects](sdk/video.md#raster-effects), [Text](sdk/text.md#text), [Tilemap](sdk/video.md#tilemap), [EditableTilemap](sdk/video.md#editabletilemap) |
| LDtk and Tiled import | [Format](sdk/levels.md#ldtk-import), [LdtkBackground](sdk/levels.md#ldtkbackground), [LdtkIntGrid](sdk/levels.md#ldtkintgrid), [LdtkLayer](sdk/levels.md#ldtklayer), [TiledLayer](sdk/levels.md#tiled-maps), [LdtkEntities](sdk/levels.md#ldtkentities), [LdtkEntity](sdk/levels.md#ldtkentity) |
| Geometry and spatial selection | [Camera2D](sdk/gameplay.md#camera2d), [Subpixel](sdk/gameplay.md#subpixel), [GameMath](sdk/gameplay.md#gamemath), [Collision](sdk/gameplay.md#collision), [CollisionGrid](sdk/gameplay.md#collisiongrid), [Platform queries](sdk/gameplay.md#platform-queries), [CollisionGroup](sdk/gameplay.md#collisiongroup), [ActiveArea](sdk/gameplay.md#activearea), [UniformActiveArea](sdk/gameplay.md#uniformactivearea), [Grid mode](sdk/gameplay.md#grid-mode) |
| Collections and slot management | [FixedList](sdk/collections.md#fixedlist), [IndexPool](sdk/collections.md#indexpool) |
| Pseudo-random numbers | [GameRandom](sdk/gameplay.md#gamerandom) |
| Timing | [GameClock](sdk/timing.md#gameclock), [FrameCadence](sdk/timing.md#framecadence) |
| Audio | [Audio](sdk/audio.md#audio), [Music](sdk/audio.md#music) |
| Hardware | [Hardware ownership](sdk/hardware.md#hardware-ownership), [Bus](sdk/hardware.md#bus), [MemoryView](sdk/hardware.md#memoryview), [Dma](sdk/hardware.md#dma), [Sdd1](sdk/hardware.md#sdd1), [Spc7110](sdk/hardware.md#spc7110), [Msu1](sdk/hardware.md#msu1), [Registers](sdk/hardware.md#registers) |
| Compilation and execution | [Resources](sdk/build.md#resources), [Packed files](sdk/build.md#packed-files), [Attributes](sdk/build.md#attributes), [Compilation](sdk/build.md#compilation), [Structs](sdk/build.md#structs), [Writing fast code](sdk/build.md#writing-fast-code), [Memory](sdk/build.md#memory), [Debugging in Mesen](sdk/build.md#debugging-in-mesen) |
