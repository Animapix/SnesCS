// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    string PlayVoiceRoutine => assets.UsesStandardAudioDriver ? "audio_play_note" : "audio_play_voice";

    // Both Draw overloads end in the same OAM writer. The sheet overload has
    // three extra Int32 stack slots for frame, flipX and flipY above x/y/slot.
    bool EmitSpriteDraw(MethodBase target, MethodBase caller)
    {
        var parameters = target.GetParameters().Select(p => p.ParameterType).ToArray();
        bool sheet = parameters.SequenceEqual(new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool) });
        // Draw(slot, x, y, frame, palette, flipX, flipY): the frame call with the palette bits of this draw.
        bool palette = parameters.SequenceEqual(new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool) });
        if (!sheet && !palette && !parameters.SequenceEqual(new[] { typeof(int), typeof(int), typeof(int) })) return false;
        var fields = Fields(target.DeclaringType!);
        int packed = Array.FindIndex(fields, field => field.Name == "firstTileAttributes");
        int large = Array.FindIndex(fields, field => field.Name == "large");
        int tiles = Array.FindIndex(fields, field => field.Name == "tiles");
        if (packed < 0 || large < 0 || (sheet && tiles < 0)) return false;

        InitializeType(target.DeclaringType!, caller);
        if (palette)
        {
            // Palette bits 9-11 of the packed word from the palette argument. Then the two booleans move up over it,
            // so that draw_sheet_frame finds the arguments of Draw(slot, x, y, frame, flipX, flipY) from S + 4.
            if (tiles < 0) return false;
            Code("lda $1d,s|tax"); Require("bne");
            Code($"lda.l ${0x7e0000 + 4 * packed:x6},x|and #$f1ff|sta $08|lda $09,s|and #$0007|xba|asl|ora $08|sta $08");
            Code($"lda.l ${0x7e0000 + 4 * large:x6},x|sta $0a|lda.l ${0x7e0000 + 4 * tiles:x6},x|sta $0c");
            Code("lda $05,s|sta $09,s|lda $07,s|sta $0b,s|lda $01,s|sta $05,s|lda $03,s|sta $07,s");
            Code("tsc|clc|adc #$0004|tax|jsr draw_sheet_frame|tsc|clc|adc #$0020|tcs");
            return true;
        }
        Code(sheet ? "lda $19,s|tax" : "lda $0d,s|tax"); Require("bne");
        Code($"lda.l ${0x7e0000 + 4 * packed:x6},x|sta $08|lda.l ${0x7e0000 + 4 * large:x6},x|sta $0a");
        if (sheet)
        {
            Code($"lda.l ${0x7e0000 + 4 * tiles:x6},x|sta $0c|tsx|jsr draw_sheet_frame|tsc|clc|adc #$001c|tcs");
        }
        else Code("tsx|jsr set_packed_sprite|tsc|clc|adc #$0010|tcs");
        return true;
    }

    string dynamicDraw;

    // DynamicSprite.Draw at the call site: one native routine checks the frame, queues the
    // block of a new frame, then writes the OAM entry with the one-frame SpriteImage.
    bool EmitDynamicDraw(MethodBase target, MethodBase caller)
    {
        var parameters = target.GetParameters().Select(p => p.ParameterType).ToArray();
        if (!parameters.SequenceEqual(new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool) })) return false;
        var fields = Fields(target.DeclaringType!);
        int Field(string name) => Array.FindIndex(fields, field => field.Name == name);
        var imageType = target.DeclaringType!.Assembly.GetType("SuperNes.SpriteImage");
        if (imageType == null) return false;
        var imageFields = Fields(imageType);
        int packed = Array.FindIndex(imageFields, field => field.Name == "firstTileAttributes");
        int large = Array.FindIndex(imageFields, field => field.Name == "large");
        int[] at = [Field("offsets"), Field("source"), Field("stride"), Field("side"), Field("tile"), Field("image"), Field("shown")];
        if (at.Any(index => index < 0) || packed < 0 || large < 0) return false;
        static string F(int index, int extra = 0) => $"${0x7e0000 + 4 * index + extra:x6},x";
        var (offsets, source, stride, side, tile, image, shown) = (at[0], at[1], at[2], at[3], at[4], at[5], at[6]);
        ReserveTransferQueue();
        InitializeType(target.DeclaringType!, caller);
        // X = the object, Y = the caller's stack: flipY +1, flipX +5, frame +9.
        dynamicDraw ??= string.Join("|",
            "dynamic_draw:",
            "lda $000b,y", "bne dynamic_done", "stx $0e",
            $"lda.l {F(offsets)}", "tax", "lda $0009,y", "cmp.l $7e0000,x", "bcs dynamic_done",
            "ldx $0e", $"cmp.l {F(shown)}", "beq dynamic_image",
            "sta $16", "asl", "asl", "clc", $"adc.l {F(offsets)}", "tax", "lda.l $7e0004,x",
            "ldx $0e", "clc", $"adc.l {F(source)}", "sta $18", $"lda.l {F(source, 2)}", "adc #$0000", "sta $1a",
            $"lda.l {F(tile)}", "asl", "asl", "asl", "asl", "sta $1c",
            $"lda.l {F(stride)}", "xba", $"ora.l {F(side)}", "sta $1e",
            "phy", "jsr queue_block", "ply", "ldx $0e", "bcc dynamic_image",
            "lda $16", $"sta.l {F(shown)}",
            "dynamic_image:",
            $"lda.l {F(image)}", "tax", $"lda.l {F(packed)}", "sta $08", $"lda.l {F(large)}", "sta $0a",
            "sty $0e", "jmp sheet_flips",
            "dynamic_done:", "rts");
        Code("lda $19,s|tax"); Require("bne");
        Code("tsc|tay|jsr dynamic_draw|tsc|clc|adc #$001c|tcs");
        return true;
    }

    // These complete native bodies only address arguments in the method frame.
    static bool UsesNativeAreaTraversal(MethodBase m) =>
        m.DeclaringType!.FullName == "SuperNes.ActiveArea" && m.IsPrivate &&
        (m.IsStatic ? m.Name == "MoveEdge" : m.Name is "Prune" or "Scroll" or "DropAll");

    // The complete tile reader uses direct-page scratch and frame arguments only.
    static bool UsesNativeTileLookup(MethodBase m)
    {
        if (m.DeclaringType!.FullName != "SuperNes.LdtkLayer" || m.Name is not ("GetPackedTile" or "HasTag")) return false;
        var fields = Fields(m.DeclaringType!).Select(field => field.Name);
        return new[] { "Columns", "Rows", "rowTable", "wideCells" }.All(fields.Contains);
    }

    bool EmitScreenFade(MethodBase method, Frame frame)
    {
        if (method.IsStatic || method.Name != "Advance" || method.GetParameters().Length != 0 ||
            method is not MethodInfo info || info.ReturnType != typeof(bool)) return false;
        var fields = Fields(method.DeclaringType!);
        int level = Array.FindIndex(fields, field => field.Name == "level" && field.FieldType == typeof(int));
        int target = Array.FindIndex(fields, field => field.Name == "target" && field.FieldType == typeof(int));
        if (level < 0 || target < 0) return false;

        // Start clamps both values to 0..15. Write only INIDISP's byte,
        // then keep the comparison and the next level in the accumulator.
        string brightness = $"${0x7e0000 + 4 * level:x6},x";
        string destination = $"${0x7e0000 + 4 * target:x6},x";
        string finished = Fresh(), increase = Fresh(), store = Fresh();
        // Video keeps a copy of INIDISP XOR $80.
        string display = Hex(DisplayStatic(method, "display"));
        Code($"ldx {Hex(frame.Base)}|lda.l {brightness}|sep #$20|sta $2100|rep #$20|eor #$0080|sta {display}|eor #$0080");
        Code($"cmp.l {destination}|beq {finished}|bcc {increase}|dec|bra {store}|{increase}:|inc");
        Code($"{store}:|sta.l {brightness}|stz $00|stz $02|rts");
        Code($"{finished}:|lda #$0001|sta $00|stz $02|rts");
        return true;
    }

    // Use the ordinary IL body when no specialized implementation applies.
    bool EmitSdkBody(MethodBase m, Frame f)
    {
        string type = m.DeclaringType!.FullName!;
        // Emit a complete fast path; other layouts fall through to the managed body.
        if (type == "SuperNes.Video" && m.Name is "Enqueue" or "EnqueueBlock" or "PendingTransfers" or "ClearTransfers" or "StoreTransferBudget")
        {
            int q = ReserveTransferQueue();
            Code(m.Name switch
            {
                "Enqueue" => $"ldx #{Hex(f.Base)}|jsr transfer_push|rts",
                "EnqueueBlock" => $"ldx #{Hex(f.Base)}|jsr transfer_push_block|rts",
                "PendingTransfers" => $"lda {Hex(q + 4)}|sta $00|stz $02|rts",
                "ClearTransfers" => $"stz {Hex(q)}|stz {Hex(q + 2)}|stz {Hex(q + 4)}|rts",
                _ => $"lda {Hex(f.Base)}|sta {Hex(q + 6)}|rts",
            });
            return true;
        }
        if (type == "SuperNes.MemoryView" && m.Name is "Copy" or "AddressOf")
        {
            Code($"ldx #{Hex(f.Base)}|jsr {(m.Name == "Copy" ? "memory_copy" : "memory_address_of")}|rts");
            return true;
        }
        if (type == "SuperNes.Multitap" && m.Name == "ReadSockets")
        {
            Code("jsr multitap_sockets|rts");
            return true;
        }
        if (type == "SuperNes.Packed" && m.Name == "Expand")
        {
            Code($"ldx #{Hex(f.Base)}|jsr unpack_expand|rts");
            return true;
        }
        if (type == "SuperNes.Video" && m.Name == "WritePackedBlocks")
        {
            Code($"ldx #{Hex(f.Base)}|jsr write_packed_blocks|rts");
            return true;
        }
        if (type == "SuperNes.Ppu" && m.Name == "BuildMode7Perspective")
        {
            Code($"ldx #{Hex(f.Base)}|jsr mode7_perspective|rts");
            return true;
        }
        if (type == "SuperNes.Ppu" && m.Name == "SetMode7Camera")
        {
            Code($"ldx #{Hex(f.Base)}|jsr mode7_camera|rts");
            return true;
        }
        if (type == "SuperNes.Metasprite" && m.Name == "TryDraw") EmitMetaspriteFastPath(m, f);
        if (type == "SuperNes.CollisionGrid" && m.Name is "MoveX" or "MoveY" or "MoveYOneWay") EmitShortGridMove(m, f);
        if (type == "SuperNes.CollisionGrid" && m.Name == "MoveYSlopes") EmitSlopesFastPath(m, f);
        if (type == "SuperNes.CollisionGrid" && m.Name == "CellValue" && m.IsPrivate)
        {
            EmitPathCellValue(m, f);
            return true;
        }
        if (type == "SuperNes.CollisionGrid" && m.Name == "HitsAlongPath") EmitShortPath(m, f);
        if (type == "SuperNes.CollisionGrid" && m.Name == "SegmentCell" && m.IsPrivate) EmitSegmentCell(m, f);
        if (type == "SuperNes.CollisionGrid" && m.Name == "WalkCells" && m.IsPrivate)
        {
            EmitPathTraversal(m, f);
            return true;
        }
        if (m == rangeDrawMethod) { EmitSpriteRangeDraw(m); return true; }
        if (type == "SuperNes.SpriteRange" && m.Name == "EndFrame") return EmitSpriteRangeEnd(m, f);
        if ((type is "SuperNes.Text" or "SuperNes.Tilemap") && EmitNumberTiles(m, f)) return true;
        if (type == "SuperNes.Text" && m.Name == "LayoutPage" && EmitLayoutPage(m, f)) return true;
        if (type == "SuperNes.Tilemap" && (m.Name is "WriteWindow" or "WriteWindowPage") && EmitWindow(m, f)) return true;
        if (type == "SuperNes.Tilemap" && m.Name == "WriteGlyph" && EmitFontGlyph(m, f)) return true;
        if (type == "SuperNes.MessageCatalog" && m.IsPrivate && m.IsStatic && m.Name == "Lookup")
        {
            EmitCatalogLookup(f);
            return true;
        }
        if (type == "SuperNes.ScreenFade" && EmitScreenFade(m, f)) return true;
        if (UsesNativeIndexPool(m)) { EmitIndexPool(m); return true; }
        if ((type is "SuperNes.Controller" or "SuperNes.InputActions") && EmitInputQuery(m, f)) return true;
        if (type == "SuperNes.GameRandom") return EmitGameRandom(m, f);
        if (type == "SuperNes.TilemapStream" && m.Name == "MoveWindow")
        {
            EmitTileWindow(m, f);
            return true;
        }
        if (type == "SuperNes.TilemapStream" && m.Name == "UploadRow")
        {
            EmitTileRow(m, f);
            return true;
        }
        if (type == "SuperNes.TilemapStream" && m.Name == "UploadStrip")
        {
            EmitTileStrip(m, f);
            return true;
        }
        if (type == "SuperNes.TilemapStream" && m.Name == "Move")
        {
            EmitTileColumns(m, f);
            return true;
        }
        if (type == "SuperNes.TilemapStream" && m.Name is "CopyColumn" or "CopyDirectory")
        {
            string loop = Fresh();
            Code($"lda {Hex(f.Base)}|sta $10|lda {Hex(f.Base + 2)}|sta $12|ldx {Hex(f.Base + 4)}");
            string scale = m.Name == "CopyDirectory" ? "asl|asl" : "asl";
            Code($"lda.l $7e0000,x|{scale}|sta $08|txa|clc|adc #$0004|sta $00|tax|lda #$007e|sta $02|ldy #$0000");
            Code($"{loop}:|lda [$10],y|sta.l $7e0000,x|inx|inx|iny|iny|cpy $08|bcc {loop}|rts");
            return true;
        }
        if (type == "SuperNes.GameMath" && m.Name is "Sqrt" or "Angle" or "Distance")
        {
            Code($"ldx #{Hex(f.Base)}|jsr game_{m.Name.ToLowerInvariant()}|rts");
            return true;
        }
        if (type == "SuperNes.GameMath" && m.Name is "VelocityX" or "VelocityY")
        {
            // The horizontal part is the sine a quarter turn later.
            Code($"ldx #{Hex(f.Base)}|lda #$00{(m.Name == "VelocityX" ? "40" : "00")}|jsr game_velocity|rts");
            return true;
        }
        if (type == "SuperNes.Ownership" && m.Name == "Stop")
        {
            // Diagnostic builds: an overlap stops the ROM like the other safety checks.
            Code("jmp fault");
            return true;
        }
        if (type == "SuperNes.RasterEffect" && m.Name is "WriteScroll" or "WriteShifts" or "WriteWave" or "WriteWindow" or "WriteCircle")
        {
            string routine = m.Name switch { "WriteScroll" => "raster_scroll", "WriteShifts" => "raster_shifts", "WriteWave" => "raster_wave", "WriteWindow" => "raster_rectangle", _ => "raster_circle" };
            Code($"ldx #{Hex(f.Base)}|jsr {routine}|rts");
            return true;
        }
        if (type == "SuperNes.RasterEffect" && m.Name == "Address")
        {
            // Heap arrays sit in bank $7E; the elements follow a 4-byte header.
            Code($"lda {Hex(f.Base)}|clc|adc #$0004|sta $00|lda #$007e|sta $02|rts");
            return true;
        }
        if (type == "SuperNes.CollisionGroup" && m.Name is "Set" or "Find" or "Remove")
            return EmitCollisionGroup(m, f);
        if (type == "SuperNes.FrameCadence" && m.Name == "IsDue")
        {
            var fields = Fields(m.DeclaringType!);
            int mask = Array.FindIndex(fields, field => field.Name == "phaseMask");
            int current = Array.FindIndex(fields, field => field.Name == "current");
            if (mask >= 0 && current >= 0)
            {
                string slow = Fresh(), miss = Fresh();
                // A power-of-two cycle only needs a mask. Compare both Int32 words.
                Code($"ldx {Hex(f.Base)}|lda.l ${0x7e0002 + mask * 4:x6},x|bmi {slow}");
                Code($"lda {Hex(f.Base + 6)}|bmi {miss}|and.l ${0x7e0002 + mask * 4:x6},x|cmp.l ${0x7e0002 + current * 4:x6},x|bne {miss}");
                Code($"lda {Hex(f.Base + 4)}|and.l ${0x7e0000 + mask * 4:x6},x|cmp.l ${0x7e0000 + current * 4:x6},x|bne {miss}");
                Code($"lda #$0001|sta $00|stz $02|rts|{miss}:|stz $00|stz $02|rts|{slow}:");
            }
        }
        if (UsesNativeTileLookup(m))
        {
            var fields = Fields(m.DeclaringType!);
            int columns = Array.FindIndex(fields, field => field.Name == "Columns");
            int rows = Array.FindIndex(fields, field => field.Name == "Rows");
            int table = Array.FindIndex(fields, field => field.Name == "rowTable");
            int wide = Array.FindIndex(fields, field => field.Name == "wideCells");
            int FieldAddress(int index) => 0x7e0000 + 4 * index;
            string empty = Fresh(), readByte = Fresh(), done = Fresh();
            Code($"ldx {Hex(f.Base)}"); Require("bne");
            // Row pointers and the cell payload may occupy different ROM banks.
            Code($"lda {Hex(f.Base + 6)}|ora {Hex(f.Base + 10)}|bne {empty}");
            Code($"lda {Hex(f.Base + 8)}|cmp.l ${FieldAddress(columns):x6},x|bcs {empty}");
            Code($"lda {Hex(f.Base + 4)}|cmp.l ${FieldAddress(rows):x6},x|bcs {empty}|asl|asl|tay");
            Code($"lda.l ${FieldAddress(table):x6},x|sta $10|lda.l ${FieldAddress(table) + 2:x6},x|sta $12");
            Code($"lda [$10],y|sta $08|iny|iny|lda [$10],y|sta $0a|ldy {Hex(f.Base + 8)}|lda.l ${FieldAddress(wide):x6},x|beq {readByte}");
            Code($"tya|asl|tay|lda [$08],y|bra {done}|{readByte}:|sep #$20|lda [$08],y|rep #$20|and #$00ff|bra {done}");
            Code($"{empty}:|stz $00|stz $02|rts");
            Place(done);
            if (m.Name == "HasTag") EmitTileTag(fields, f, empty);
            Code("sta $00|stz $02|rts");
            return true;
        }
        if (type == "SuperNes.Tilemap" && m.Name == "WriteMapEntry")
        {
            // VMAIN is byte-wide; VMADD and VMDATA each occupy a pair of adjacent ports.
            Code($"sep #$20|lda #$80|sta $2115|rep #$20|lda {Hex(f.Base)}|sta $2116|lda {Hex(f.Base + 4)}|sta $2118|rts");
            return true;
        }
        if (type == "SuperNes.SpriteBatch" && !m.IsStatic && !m.IsConstructor && EmitSpriteBatch(m, f)) return true;
        if (type == "SuperNes.PoseSheet" && !m.IsStatic && EmitPoseSheet(m, f)) return true;
        if (type == "SuperNes.SpriteRange" && m.Name == "TryDraw" && (EmitRangePoseDraw(m, f) || EmitRangeImagePaletteDraw(m, f) || EmitRangeImageDraw(m, f))) return true;
        if (type == "SuperNes.UniformActiveArea" && !m.IsStatic && !m.IsConstructor && EmitUniformArea(m, f)) return true;
        if (type == "SuperNes.Ppu" && m.Name == "SetSprite")
        {
            Code($"ldx #{Hex(f.Base)}|jsr set_sprite|rts");
            return true;
        }

        if (type == "SuperNes.SoundEffects" && m.Name is "Request" or "Update") return EmitSoundEffects(m, f) || EmitDualEffects(m, f);
        if (type == "SuperNes.Audio" && m.Name == "PlayWithEnvelope" && assets.UsesStandardAudioDriver)
        {
            // Validate all four Int32 arguments before dereferencing the resource.
            string invalid = Fresh(), wave = Fresh(), valid = Fresh();
            Code($"lda {Hex(f.Base+10)}|ora {Hex(f.Base+14)}|ora {Hex(f.Base+18)}|ora {Hex(f.Base+22)}|bne {invalid}");
            Code($"lda {Hex(f.Base+8)}|cmp #$0010|bcs {invalid}|lda {Hex(f.Base+12)}|cmp #$0008|bcs {invalid}");
            Code($"lda {Hex(f.Base+16)}|cmp #$0008|bcs {invalid}|lda {Hex(f.Base+20)}|cmp #$0020|bcc {valid}");
            Code($"{invalid}:|stz $00|stz $02|rts|{valid}:|lda {Hex(f.Base)}|ora {Hex(f.Base+2)}");
            Require("bne");
            Code($"lda {Hex(f.Base)}|sta $08|lda {Hex(f.Base+2)}|sta $0a|ldy #$0018|sep #$20|lda [$08],y|cmp #$06|beq {wave}|rep #$20|bra {invalid}");
            Code($"{wave}:|lda [$08]|ldx #{Hex(f.Base)}|jsr audio_start_wav_envelope|lda #$0001|sta $00|stz $02|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "PlayPanned" && assets.UsesStandardAudioDriver)
        {
            string wave = Fresh();
            Code($"lda {Hex(f.Base)}|ora {Hex(f.Base+2)}");
            Require("bne");
            Code($"lda {Hex(f.Base)}|sta $08|lda {Hex(f.Base+2)}|sta $0a|ldy #$0018|sep #$20|lda [$08],y|cmp #$06|beq {wave}");
            Code("rep #$20|stz $00|stz $02|rts");
            Code($"{wave}:|lda [$08]|rep #$20|and #$00ff|ldx #{Hex(f.Base)}|jsr audio_play_panned|lda #$0001|sta $00|stz $02|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "PlayStereo" && assets.UsesStandardAudioDriver)
        {
            Code($"ldx #{Hex(f.Base)}|jsr audio_play_stereo_note|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "SwitchBank")
        {
            if (!assets.UsesStandardAudioDriver) throw new NotSupportedException("Scene audio banks require the standard SPC700 driver.");
            Code($"lda {Hex(f.Base)}|jsr switch_audio_bank|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "SendGroupLevel")
        {
            if (!assets.UsesStandardAudioDriver) throw new NotSupportedException("Group volume requires the standard SPC700 audio driver.");
            Code($"ldx #{Hex(f.Base)}|jsr audio_group_volume|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "WritePanRegister" && assets.UsesStandardAudioDriver)
        {
            Code($"sep #$20|lda #$20|sta $2143|lda {Hex(f.Base)}|sta $2141|lda {Hex(f.Base+4)}|sta $2142|jsr audio_commit_register|stz $2143|rep #$20|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "WriteRegister")
        {
            // The port pair receives the DSP register and value before the token is published.
            Code($"sep #$20|lda {Hex(f.Base)}|sta $2141|lda {Hex(f.Base + 4)}|sta $2142|jsr audio_commit_register|rep #$20|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "Play" &&
            m.GetParameters() is { Length: 4 } parameters && parameters.All(p => p.ParameterType == typeof(int)))
        {
            Code($"ldx #{Hex(f.Base)}|jsr {PlayVoiceRoutine}|rts");
            return true;
        }
        if (type == "SuperNes.Music" && m.Name == "DispatchNotes" && assets.UsesStandardAudioDriver)
            return EmitMidiEvents(m.DeclaringType!);
        if (type == "SuperNes.Music" && m.Name == "ReadEventFrame")
        {
            // The sequence packer places the entire event in cartridge ROM. Two
            // consecutive word reads are safe here, including for unaligned events.
            Code($"lda {Hex(f.Base)}|sta $10|lda {Hex(f.Base + 2)}|sta $12|lda [$10]|sta $00|ldy #$0002|lda [$10],y|sta $02|rts");
            return true;
        }
        if (type == "SuperNes.Music" && m.Name == "PlayNote")
        {
            // The MIDI compiler packs each note inside a single ROM bank:
            // pitch (little endian), volume, instrument. Stage only the bytes the DSP reads.
            Code($"lda {Hex(f.Base)}|sta $0010|lda {Hex(f.Base + 4)}|sta $0008|lda {Hex(f.Base + 6)}|sta $000a");
            Code("lda [$08]|sta $0018|ldy #$0002|sep #$20|lda [$08],y|sta $001c|iny|lda [$08],y|sta $0014|rep #$20");
            Code($"ldx #$0010|jsr {PlayVoiceRoutine}|rts");
            return true;
        }
        if (type == "SuperNes.Graphics" && m.Name == "ReadInt32")
        {
            // ROM metadata is little endian; retain four sequential byte reads and the
            // original checked Bus.Read8 path if the range might leave the 24-bit bus.
            string fast = Fresh(), fallback = Fresh();
            Code($"lda {Hex(f.Base + 2)}|cmp #$00ff|bcc {fast}|bne {fallback}|lda {Hex(f.Base)}|cmp #$fffd|bcs {fallback}|{fast}:");
            Code($"lda {Hex(f.Base + 2)}|sta $0012|lda {Hex(f.Base)}|sta $0010|ldy #$0000|sep #$20");
            for (int offset = 0; offset < 4; offset++)
                Code($"lda [$10],y|sta {Hex(offset)}" + (offset < 3 ? "|iny" : ""));
            Code("rep #$20|rts");
            Place(fallback);
        }
        if (type == "SuperNes.Ppu" && m.Name == "SetScroll")
        {
            Code($"lda {Hex(f.Base)}|and #$0003|asl|tax|sep #$20");
            for (int axis = 0; axis < 2; axis++)
            {
                int value = f.Base + 4 + 4 * axis;
                string port = Hex(0x210d + axis);
                Code($"lda {Hex(value)}|sta {port},x|lda {Hex(value + 1)}|sta {port},x");
            }
            Code("rep #$20|rts");
            return true;
        }
        if (type == "SuperNes.Ppu" && m.Name == "SetTilemap")
        {
            Code($"lda {Hex(f.Base)}|and #$0003|tax|sep #$20|lda {Hex(f.Base + 5)}|and #$fc|sta $0000");
            Code($"lda {Hex(f.Base + 8)}|and #$03|ora $0000|sta $2107,x|rep #$20|rts");
            return true;
        }
        if (UsesNativeAreaTraversal(m))
        {
            if (m.IsStatic) EmitMoveAreaEdge(f);
            else EmitAreaTraversal(m, f);
            return true;
        }
        if (type == "SuperNes.ActiveArea" && m.IsPrivate && !m.IsStatic &&
            m.Name is "Activate" or "Deactivate" or "LowerBound")
            return EmitActiveAreaList(m, f);
        if (type == "SuperNes.ActiveArea" && m.Name == "Set" && !m.IsStatic &&
            m.GetParameters() is { Length: 5 } areaArgs && areaArgs.All(p => p.ParameterType == typeof(int)))
            EmitSmallActiveAreaMove(m, f);
        if (type == "SuperNes.ActiveArea" && m.Name == "SetActiveArea" && !m.IsStatic &&
            m.GetParameters() is { Length: 4 } queryArgs && queryArgs.All(p => p.ParameterType == typeof(int)))
            EmitCachedActiveAreaQuery(m, f);
        return false;
    }
}
