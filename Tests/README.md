# SnesCS tests

The tests build small games with the SDK of this repository and run them in Mesen 2. A Lua script reads the console memory and stops Mesen with code 0 when the result is right.

## Run them

From the root of the repository, with Mesen 2 installed (or its path in `MESEN_EXE`):

```powershell
.\Scripts\Run.cmd test              # every section, several at a time
.\Scripts\Run.cmd test audio sram   # only the sections whose name contains these words
.\Scripts\Run.cmd suite             # the examples in Examples/
```

A failed section prints the end of its log and keeps its work folder for diagnosis.

## How a section works

[TestSdk.ps1](TestSdk.ps1) copies the demo of `Templates/Game`, the SDK and the compiler into a temporary folder, then runs each file of [Sections](Sections) in that copy of the demo. A section usually:

1. replaces `Game.cs` with a test program, a `.cs.txt` file;
2. copies its resources and its Lua check next to it;
3. calls `Build-Rom` (or `dotnet build` with options), then `Test-Rom 'check.lua'`.

The test programs, Lua checks and resources are grouped by area: [Audio](Audio), [Compiler](Compiler), [Debugger](Debugger), [Gameplay](Gameplay), [Graphics](Graphics), [Hardware](Hardware), [LDtk](LDtk), [Storage](Storage) and [Shared](Shared) for the files several sections use. [TestExamples.ps1](TestExamples.ps1) builds and checks the games of `Examples/`. [Libretro.py](Libretro.py) is an optional check with the Snes9x core for the cartridge chips.

## Add a test

Create `Sections/<name>.ps1`, put its files in the folder of its area, and add the name to `$order` in TestSdk.ps1 if it must run at a given place. A full run finds the new file by itself.

## Sections and their files

| Section | Files |
|---|---|
| [resources](Sections/resources.ps1) | [ResourceSize.ps1](Compiler/ResourceSize.ps1) |
| [players](Sections/players.ps1) | [two-players.lua](Gameplay/two-players.lua) |
| [mode7](Sections/mode7.ps1) | [mode7-board.bin](Graphics/mode7-board.bin), [mode7-camera.lua](Graphics/mode7-camera.lua), [Mode7Camera.cs.txt](Graphics/Mode7Camera.cs.txt), [mode7-perspective.lua](Graphics/mode7-perspective.lua), [Mode7Perspective.cs.txt](Graphics/Mode7Perspective.cs.txt) |
| [packed-vram](Sections/packed-vram.ps1) | [packed-vram.bin](Graphics/packed-vram.bin), [packed-vram.lua](Graphics/packed-vram.lua), [PackedVram.cs.txt](Graphics/PackedVram.cs.txt) |
| [unpack](Sections/unpack.ps1) | [unpack.bin](Graphics/unpack.bin), [unpack-one.bin](Graphics/unpack-one.bin), [unpack.lua](Graphics/unpack.lua), [Unpack.cs.txt](Graphics/Unpack.cs.txt) |
| [transfer-queue](Sections/transfer-queue.ps1) | [TransferQueue.cs.txt](Graphics/TransferQueue.cs.txt), [transfer-queue.lua](Graphics/transfer-queue.lua) |
| [dynamic-sprites](Sections/dynamic-sprites.ps1) | [DynamicSprite.cs.txt](Graphics/DynamicSprite.cs.txt), [dynamic-sprite.lua](Graphics/dynamic-sprite.lua), [dynamic-frames.png](Graphics/dynamic-frames.png) |
| [labels](Sections/labels.ps1) | [MesenLabels.cs.txt](Debugger/MesenLabels.cs.txt), [mesen-labels.lua](Debugger/mesen-labels.lua) |
| [integers](Sections/integers.ps1) | [Integers.cs.txt](Compiler/Integers.cs.txt), [integers.lua](Compiler/integers.lua), [RamArrays.cs.txt](Compiler/RamArrays.cs.txt), [ram-arrays.lua](Compiler/ram-arrays.lua) |
| [structs](Sections/structs.ps1) | [Structs.cs.txt](Compiler/Structs.cs.txt), [success-marker.lua](Shared/success-marker.lua) |
| [fixed-list](Sections/fixed-list.ps1) | [FixedList.cs.txt](Compiler/FixedList.cs.txt), [success-marker.lua](Shared/success-marker.lua), [FixedListFault.cs.txt](Compiler/FixedListFault.cs.txt), [fault-marker.lua](Shared/fault-marker.lua) |
| [tilemap](Sections/tilemap.ps1) | [Tilemap.cs.txt](Graphics/Tilemap.cs.txt), [tilemap.lua](Graphics/tilemap.lua) |
| [text](Sections/text.ps1) | [TextNumber.cs.txt](Graphics/TextNumber.cs.txt), [text-number.lua](Graphics/text-number.lua), [window-font.png](Graphics/window-font.png), [text-window.lua](Graphics/text-window.lua), [TextWindow.cs.txt](Graphics/TextWindow.cs.txt), [latin.charset](Graphics/latin.charset), [latin-font.png](Graphics/latin-font.png), [latin-window.lua](Graphics/latin-window.lua), [LatinWindow.cs.txt](Graphics/LatinWindow.cs.txt), [story.messages.json](Graphics/story.messages.json), [message-catalog.lua](Graphics/message-catalog.lua), [MessageCatalog.cs.txt](Graphics/MessageCatalog.cs.txt), [progressive-text.lua](Graphics/progressive-text.lua), [ProgressiveText.cs.txt](Graphics/ProgressiveText.cs.txt), [choice.messages.json](Graphics/choice.messages.json), [latin-bold.png](Graphics/latin-bold.png), [dialogue-choice.lua](Graphics/dialogue-choice.lua), [DialogueChoice.cs.txt](Graphics/DialogueChoice.cs.txt) |
| [bus-access](Sections/bus-access.ps1) | [BusAccess.cs.txt](Hardware/BusAccess.cs.txt), [bus-access.lua](Hardware/bus-access.lua) |
| [msu1](Sections/msu1.ps1) | [Msu1.cs.txt](Hardware/Msu1.cs.txt), [msu1.lua](Hardware/msu1.lua), [Msu1Files.ps1](Hardware/Msu1Files.ps1) |
| [memory-view](Sections/memory-view.ps1) | [memory-view.bin](Storage/memory-view.bin), [MemoryView.cs.txt](Storage/MemoryView.cs.txt) |
| [sram](Sections/sram.ps1) | [TestSram.ps1](Storage/TestSram.ps1) |
| [screen-fade](Sections/screen-fade.ps1) | [ScreenFade.cs.txt](Graphics/ScreenFade.cs.txt), [screen-fade.lua](Graphics/screen-fade.lua) |
| [color-math](Sections/color-math.ps1) | [ColorMath.cs.txt](Graphics/ColorMath.cs.txt), [color-math.lua](Graphics/color-math.lua) |
| [raster-effect](Sections/raster-effect.ps1) | [RasterEffect.cs.txt](Graphics/RasterEffect.cs.txt), [raster-effect.lua](Graphics/raster-effect.lua) |
| [ownership](Sections/ownership.ps1) | [Ownership.cs.txt](Graphics/Ownership.cs.txt), [ownership.lua](Graphics/ownership.lua) |
| [game-math](Sections/game-math.ps1) | [GameMath.cs.txt](Gameplay/GameMath.cs.txt), [game-math.lua](Gameplay/game-math.lua) |
| [game-clock](Sections/game-clock.ps1) | [GameClock.cs.txt](Gameplay/GameClock.cs.txt), [game-clock.lua](Gameplay/game-clock.lua) |
| [input](Sections/input.ps1) | [ButtonRepeat.cs.txt](Gameplay/ButtonRepeat.cs.txt), [button-repeat.lua](Gameplay/button-repeat.lua), [InputActions.cs.txt](Gameplay/InputActions.cs.txt), [input-actions.lua](Gameplay/input-actions.lua), [Multitap.cs.txt](Gameplay/Multitap.cs.txt), [multitap.lua](Gameplay/multitap.lua), [SnesMouse.cs.txt](Gameplay/SnesMouse.cs.txt), [snes-mouse.lua](Gameplay/snes-mouse.lua) |
| [gameplay](Sections/gameplay.ps1) | [Camera2D.cs.txt](Gameplay/Camera2D.cs.txt), [camera2d.lua](Gameplay/camera2d.lua), [ActiveArea.cs.txt](Gameplay/ActiveArea.cs.txt), [GameRandom.cs.txt](Gameplay/GameRandom.cs.txt), [IndexPool.cs.txt](Gameplay/IndexPool.cs.txt), [CollisionGroup.cs.txt](Gameplay/CollisionGroup.cs.txt), [CollisionGrid.cs.txt](Gameplay/CollisionGrid.cs.txt), [CollisionGrid.ldtk](Gameplay/CollisionGrid.ldtk), [SpecializedCollisions.cs.txt](Gameplay/SpecializedCollisions.cs.txt), [Slopes.cs.txt](Gameplay/Slopes.cs.txt), [Subpixel.cs.txt](Gameplay/Subpixel.cs.txt) |
| [sprites](Sections/sprites.ps1) | [SpriteLoad.cs.txt](Graphics/SpriteLoad.cs.txt), [sprite-load.lua](Graphics/sprite-load.lua), [VideoScene.cs.txt](Graphics/VideoScene.cs.txt), [video-scene.lua](Graphics/video-scene.lua), [SpriteTileMemory.cs.txt](Graphics/SpriteTileMemory.cs.txt), [SpriteFrames.cs.txt](Graphics/SpriteFrames.cs.txt) |
| [ldtk](Sections/ldtk.ps1) | [LdtkFields.cs.txt](LDtk/LdtkFields.cs.txt), [LdtkFields.ldtk](LDtk/LdtkFields.ldtk), [LdtkTiles.ldtk](LDtk/LdtkTiles.ldtk), [SparseAtlas.png](LDtk/SparseAtlas.png), [ldtk-fields.lua](LDtk/ldtk-fields.lua), [Composition.json](LDtk/Composition.json), [ComposeBase.png](LDtk/ComposeBase.png), [ComposeTop.png](LDtk/ComposeTop.png), [Composition.cs.txt](LDtk/Composition.cs.txt), [composition.lua](LDtk/composition.lua), [PaletteOchre.png](LDtk/PaletteOchre.png), [PaletteBlue.png](LDtk/PaletteBlue.png), [PaletteGroup.cs.txt](LDtk/PaletteGroup.cs.txt), [palette-group.lua](LDtk/palette-group.lua), [PaletteDiagnostics.ps1](LDtk/PaletteDiagnostics.ps1), [TiledCompare.ldtk](LDtk/TiledCompare.ldtk), [TiledCompare.tmj](LDtk/TiledCompare.tmj), [tiled.lua](LDtk/tiled.lua), [Tiled.cs.txt](LDtk/Tiled.cs.txt), [TiledDiagnostics.ps1](LDtk/TiledDiagnostics.ps1), [WideCells.cs.txt](LDtk/WideCells.cs.txt), [WideCells.ldtk](LDtk/WideCells.ldtk), [wide-cells.lua](LDtk/wide-cells.lua), [WideCells.png](LDtk/WideCells.png), [Stream.cs.txt](LDtk/Stream.cs.txt), [Stream.ldtk](LDtk/Stream.ldtk), [stream.lua](LDtk/stream.lua), [EditableTilemap.cs.txt](Gameplay/EditableTilemap.cs.txt), [editable-tilemap.lua](Gameplay/editable-tilemap.lua), [Map2D.cs.txt](LDtk/Map2D.cs.txt), [Map2D.ps1](LDtk/Map2D.ps1), [map-2d.lua](LDtk/map-2d.lua) |
| [audio](Sections/audio.ps1) | [AudioWav.cs.txt](Audio/AudioWav.cs.txt), [audio-wav.lua](Audio/audio-wav.lua), [Chord.mid](Audio/Chord.mid), [MusicChord.cs.txt](Audio/MusicChord.cs.txt), [music-chord.lua](Audio/music-chord.lua), [SoundEffects.cs.txt](Audio/SoundEffects.cs.txt), [sound-effects.lua](Audio/sound-effects.lua), [TwoEffects.cs.txt](Audio/TwoEffects.cs.txt), [two-effects.lua](Audio/two-effects.lua), [Panning.cs.txt](Audio/Panning.cs.txt), [panning.lua](Audio/panning.lua), [envelope-tone.wav](Audio/envelope-tone.wav), [envelope.lua](Audio/envelope.lua), [Envelope.cs.txt](Audio/Envelope.cs.txt), [WavLoop.ps1](Audio/WavLoop.ps1), [wav-loop.lua](Audio/wav-loop.lua), [GroupVolume.cs.txt](Audio/GroupVolume.cs.txt), [group-volume.lua](Audio/group-volume.lua), [Echo.cs.txt](Audio/Echo.cs.txt), [echo.lua](Audio/echo.lua), `Audio/scene-$($room.ToLowerInvariant(`, [scene-banks.lua](Audio/scene-banks.lua), [SceneBanks.cs.txt](Audio/SceneBanks.cs.txt) |
| [diagnostics](Sections/diagnostics.ps1) | — |
