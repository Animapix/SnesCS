// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // PoseSheet.ShowPose and PoseSheet.Write (see SDK/Sprites/PoseSheet.cs). ShowPose checks the pose, then
    // Native/pose-queue.asm finds the runs of the transition in the [PoseSheet] table and queues them.
    // Write fills the SpriteBatch commands as SpriteBatch.Write does (Translator.SpriteBatch.cs).
    // The receiver is at f.Base and the arguments follow, four bytes each.
    bool EmitPoseSheet(MethodBase m, Frame f)
    {
        var types = m.GetParameters().Select(p => p.ParameterType).ToArray();
        bool showPose = m.Name == "ShowPose" && types is [var only] && only == typeof(int);
        bool write = m.Name == "Write" && types.Length == 8 && types[0].FullName == "SuperNes.SpriteBatch" &&
            types[1..6].All(t => t == typeof(int)) && types[6..].All(t => t == typeof(bool));
        // Draw(slot, x, y, pose, [palette,] flipX, flipY).
        bool draw = m.Name == "Draw" && types.Length is 6 or 7 && types[..^2].All(t => t == typeof(int)) && types[^2..].All(t => t == typeof(bool));
        if (!showPose && !write && !draw) return false;

        static Func<string, int, string> FieldsOf(Type type)
        {
            var fields = Fields(type);
            return (name, extra) =>
            {
                int index = Array.FindIndex(fields, field => field.Name == name);
                if (index < 0) throw new NotSupportedException($"{type.Name} has no field {name}.");
                return "$" + (0x7e0000 + 4 * index + extra).ToString("x6") + ",x";
            };
        }
        var poses = FieldsOf(m.DeclaringType!);
        string Field(string name, int extra = 0) => poses(name, extra);
        string Arg(int i, int extra = 0) => Hex(f.Base + 4 * i + extra);
        string self = Arg(0);
        int poseArg = showPose ? 1 : draw ? 4 : 3;

        ReserveTransferQueue();
        string done = Fresh(), refused = showPose ? Fresh() : done;
        Code($"ldx {self}");
        Require("bne");
        Code($"lda {Arg(poseArg, 2)}");
        Require("beq", refused);
        Code($"lda {Arg(poseArg)}|cmp.l {Field("poseCount")}");
        Require("bcc", refused);

        // A LoadBlock sheet queues the tiles of the new pose. A Load sheet, or the same pose, queues nothing.
        string kept = Fresh();
        EmitPoseQueue(Field, Arg(poseArg), self, kept, showPose ? refused : kept);
        if (showPose)
        {
            Code("rts");
            Code($"{kept}:|lda #$0001|sta $00|stz $02|rts");
            Code($"{refused}:|stz $00|stz $02|rts");
            return true;
        }
        Code($"{kept}:");
        if (draw)
        {
            EmitPoseDraw(types.Length == 7, Field, Arg, self);
            Code($"{done}:|rts");
            return true;
        }

        // Write. Direct page: $14 first tile of the pose ($04 is the heap pointer), $06 OAM byte 3 without the tile bit,
        // $08/$0a/$0c the x, y and tile arrays, $0e sprites left, $10 element offset, $12 large,
        // $16 command, $18 x, $1a y, $1c commands, $1e command count.
        var batch = FieldsOf(types[0]);
        string Word(int k) => "$" + (0x7e0004 + 2 * k).ToString("x6") + ",x";
        string loop = Fresh(), next = Fresh(), small = Fresh(), sized = Fresh(), noFlipX = Fresh(), noFlipY = Fresh();
        Code($"lda {Arg(3)}|asl|asl|clc|adc.l {Field("poseTile")}|tax|lda.l $7e0004,x|sta $14|ldx {self}");
        Code($"lda.l {Field("palette")}|and #$0007|asl|sta $06|lda {Arg(6)}|and #$0003|asl|asl|asl|asl|tsb $06");
        Code($"lda.l {Field("spriteX")}|sta $08|lda {Arg(7)}|and #$00ff|beq {noFlipX}|lda #$0040|tsb $06|lda.l {Field("mirrorX")}|sta $08|{noFlipX}:");
        Code($"lda.l {Field("spriteY")}|sta $0a|lda {Arg(8)}|and #$00ff|beq {noFlipY}|lda #$0080|tsb $06|lda.l {Field("mirrorY")}|sta $0a|{noFlipY}:");
        Code($"lda.l {Field("spriteTile")}|sta $0c|lda.l {Field("spriteCount")}|sta $0e|lda.l {Field("large")}|and #$00ff|sta $12|stz $10");
        CompactPoseTiles(Field);
        Code($"lda {Arg(4)}|sta $18|lda {Arg(5)}|sta $1a|lda {Arg(2)}|sta $16");
        // Commands outside the batch are ignored, as SpriteBatch.Write ignores them.
        string indexOk = Fresh();
        Code($"lda {Arg(2, 2)}|beq {indexOk}|cmp #$ffff");
        Require("beq", done);
        Code($"lda $16");
        Require("bmi", done);
        Code($"{indexOk}:|ldx {Arg(1)}");
        Require("bne");
        Code($"lda.l {batch("commands", 0)}|sta $1c|lda.l {batch("count", 0)}|sta $1e");
        Code($"{loop}:|lda $16");
        Require("bpl", next);
        Code("cmp $1e");
        Require("bcc", done);
        Code("asl|asl|asl|asl|clc|adc $1c|sta $00");
        Code("lda $08|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $18|pha");
        Code("lda $0a|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $1a|pha");
        Code("lda $0c|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $14|sta $02");
        Code($"ldx $00|lda.l {Word(7)}|sta.l {Word(0)}|pla|sta.l {Word(2)}|pla|sta.l {Word(1)}");
        // OAM bytes 2 and 3: tile low byte, then vhoopppN.
        Code($"lda $02|and #$00ff|sta $00|lda $02|xba|and #$0001|ora $06|xba|ora $00|sta.l {Word(3)}");
        // Size bit in the high table, next to the x bit of the slot.
        Code($"lda.l {Word(6)}|and #$00ff|sta $00|lda.l {Word(5)}|and #$00ff|sta.l {Word(5)}|lda $12|beq {small}");
        Code($"lda $00|asl|xba|ora.l {Word(5)}|sta.l {Word(5)}|lda $00|ora #$0100|bra {sized}");
        Code($"{small}:|lda $00|{sized}:|sta.l {Word(6)}");
        Code($"{next}:|inc $16|lda $10|clc|adc #$0004|sta $10|dec $0e");
        Require("beq", loop);
        Code($"{done}:|rts");
        return true;
    }

    // For a LoadBlock sheet, queues the tiles from the pose in the block to the pose at address pose, and makes it the
    // pose of the block when the queue takes them. Jumps to kept for the same pose, to notShared for another sheet.
    // X is the sheet, at address self.
    void EmitPoseQueue(Func<string, int, string> field, string pose, string self, string kept, string notShared)
    {
        string Field(string name, int extra = 0) => field(name, extra);
        string queued = Fresh();
        Code($"lda.l {Field("shared")}|and #$00ff");
        Require("bne", notShared);
        Code($"lda {pose}|cmp.l {Field("pose")}|beq {kept}|sta $14");
        Code($"lda.l {Field("runs")}|sta $18|lda.l {Field("runs", 2)}|sta $1a");
        Code($"lda.l {Field("tiles")}|sta $1c|lda.l {Field("tiles", 2)}|sta $1e");
        Code($"lda.l {Field("firstTile")}|asl|asl|asl|asl|sta $16");
        Code($"lda.l {Field("pose")}|jsr pose_queue|ldx {self}|lda $00|beq {queued}");
        Code($"lda {pose}|sta.l {Field("pose")}|lda #$0000|sta.l {Field("pose", 2)}|{queued}:");
    }

    // SpriteRange.TryDraw(PoseSheet sheet, x, y, pose, [palette,] flipX, flipY) (see SDK/Sprites/SpriteRange.cs): checks the
    // pose, the room left in the range and the position, takes SpriteCount slots, queues a new pose of a LoadBlock sheet,
    // then draws as PoseSheet.Draw. A pose that crosses an edge of the screen hides the sprites that do not show.
    // The receiver is at f.Base and the arguments follow, four bytes each. The sheet then moves to the receiver's place and
    // the first slot to the sheet's, as PoseSheet.Draw has them; the high word of the receiver's place holds the sprite
    // size for a pose that crosses an edge, 0 otherwise.
    bool EmitRangePoseDraw(MethodBase m, Frame f)
    {
        var types = m.GetParameters().Select(p => p.ParameterType).ToArray();
        if (m.IsStatic || m is not MethodInfo info || info.ReturnType != typeof(bool) || types.Length is not (6 or 7) ||
            types[0].FullName != "SuperNes.PoseSheet" || !types[1..^2].All(t => t == typeof(int)) || !types[^2..].All(t => t == typeof(bool)))
            return false;
        var rangeFields = Fields(m.DeclaringType!);
        var sheetFields = Fields(types[0]);
        string Of(FieldInfo[] fields, string name, int extra = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new NotSupportedException($"No field {name}.");
            return "$" + (0x7e0000 + 4 * index + extra).ToString("x6") + ",x";
        }
        string Field(string name, int extra = 0) => Of(sheetFields, name, extra);
        string Range(string name) => Of(rangeFields, name);
        string Arg(int i, int extra = 0) => Hex(f.Base + 4 * i + extra);

        ReserveTransferQueue();
        string miss = Fresh(), kept = Fresh();
        Code($"ldx {Arg(1)}");
        Require("bne");
        Code($"lda {Arg(4, 2)}");
        Require("beq", miss);
        Code($"lda {Arg(4)}|cmp.l {Field("poseCount")}");
        Require("bcc", miss);
        Code($"lda.l {Field("spriteCount")}|sta $00|ldx {Arg(0)}");
        Require("bne");
        Code($"lda.l {Range("capacity")}|sec|sbc.l {Range("used")}|cmp $00");
        Require("bcs", miss);
        // $02: 0 while the pose lies inside the screen, the sprite size once it crosses an edge.
        Code("stz $02");
        void Axis(int arg, int limit, string size)
        {
            string negative = Fresh(), edge = Fresh(), done = Fresh();
            Code($"ldx {Arg(1)}|lda {Arg(arg, 2)}|bne {negative}|lda {Arg(arg)}|cmp #{Hex(limit)}");
            Require("bcc", miss);
            Code($"clc|adc.l {Field(size)}|cmp #{Hex(limit + 1)}|bcc {done}|bra {edge}|{negative}:|cmp #$ffff");
            Require("beq", miss);
            Code($"lda {Arg(arg)}|clc|adc.l {Field(size)}");
            Require("bcs", miss);
            Require("bne", miss);
            Code($"{edge}:|lda.l {Field("spriteSize")}|sta $02|{done}:");
        }
        Axis(2, 256, "poseWidth");
        Axis(3, 224, "poseHeight");
        // Slots: from first + used, then used += SpriteCount.
        Code($"ldx {Arg(0)}|lda.l {Range("used")}|pha|clc|adc $00|sta.l {Range("used")}|pla|clc|adc.l {Range("first")}|tay");
        Code($"lda {Arg(1)}|sta {Arg(0)}|lda $02|sta {Arg(0, 2)}|sty {Arg(1)}|stz {Arg(1, 2)}|ldx {Arg(0)}");
        // A LoadBlock sheet that cannot queue its new pose keeps showing the pose in its block, as Draw does.
        EmitPoseQueue(Field, Arg(4), Arg(0), kept, kept);
        Code($"{kept}:");
        EmitPoseDraw(types.Length == 7, Field, Arg, Arg(0), Arg(0, 2));
        Code($"lda #$0001|sta $00|stz $02|rts|{miss}:|stz $00|stz $02|rts");
        return true;
    }

    // SpriteRange.TryDraw(SpriteImage image, x, y): the checks of the other TryDraw, then frame 0 of the image, whose OAM
    // bytes 2 and 3 the image keeps ready in firstTileAttributes, such as an image that SpriteImage.Frame prepared.
    bool EmitRangeImageDraw(MethodBase m, Frame f)
    {
        var types = m.GetParameters().Select(p => p.ParameterType).ToArray();
        if (m.IsStatic || m is not MethodInfo info || info.ReturnType != typeof(bool) || types.Length != 3 ||
            types[0].FullName != "SuperNes.SpriteImage" || types[1] != typeof(int) || types[2] != typeof(int))
            return false;
        var rangeFields = Fields(m.DeclaringType!);
        var imageFields = Fields(types[0]);
        string Of(FieldInfo[] fields, string name)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new NotSupportedException($"No field {name}.");
            return "$" + (0x7e0000 + 4 * index).ToString("x6") + ",x";
        }
        string Image(string name) => Of(imageFields, name);
        string Range(string name) => Of(rangeFields, name);
        string Arg(int i, int extra = 0) => Hex(f.Base + 4 * i + extra);
        string miss = Fresh(), small = Fresh();
        Code($"ldx {Arg(0)}");
        Require("bne");
        Code($"lda.l {Range("used")}|cmp.l {Range("capacity")}");
        Require("bcc", miss);
        Code($"ldx {Arg(1)}");
        Require("bne");
        EmitImageAxes(Image, Arg, miss);
        Code($"lda.l {Image("firstTileAttributes")}|sta $1e|lda.l {Image("large")}|and #$00ff|beq {small}|lda #$0002|{small}:|sta $12");
        Code($"ldx {Arg(0)}|lda.l {Range("used")}|inc|sta.l {Range("used")}|dec|clc|adc.l {Range("first")}|asl|asl|tay");
        Code($"lda {Arg(2)}|sta $02|sep #$20|sta $0200,y|lda {Arg(3)}|sta $0201,y|rep #$20|lda $1e|sta $0202,y");
        Code("sep #$20|lda $03|and #$01|ora $12|sta $00|stz $01|jsr sprite_high_bits");
        Code($"lda #$0001|sta $00|stz $02|rts|{miss}:|stz $00|stz $02|rts");
        return true;
    }

    // x < 256, y < 224, x > -Size and y > -Size, in Int32. X is the image.
    void EmitImageAxes(Func<string, string> image, Func<int, int, string> arg, string miss)
    {
        foreach (var (index, limit) in new[] { (2, 256), (3, 224) })
        {
            string negative = Fresh(), done = Fresh();
            Code($"lda {arg(index, 2)}|bne {negative}|lda {arg(index, 0)}|cmp #{Hex(limit)}");
            Require("bcc", miss);
            Code($"bra {done}|{negative}:|cmp #$ffff");
            Require("beq", miss);
            Code($"lda {arg(index, 0)}|clc|adc.l {image("Size")}");
            Require("bcs", miss);
            Require("bne", miss);
            Code($"{done}:");
        }
    }

    // SpriteRange.TryDraw(SpriteImage image, x, y, frame, palette, flipX, flipY): the checks of the other TryDraw, then one
    // entry of the buffered sprite table with the palette argument, as SpriteImage.Draw with a palette writes it.
    bool EmitRangeImagePaletteDraw(MethodBase m, Frame f)
    {
        var types = m.GetParameters().Select(p => p.ParameterType).ToArray();
        if (m.IsStatic || m is not MethodInfo info || info.ReturnType != typeof(bool) || types.Length != 7 ||
            types[0].FullName != "SuperNes.SpriteImage" || !types[1..5].All(t => t == typeof(int)) || !types[5..].All(t => t == typeof(bool)))
            return false;
        var rangeFields = Fields(m.DeclaringType!);
        var imageFields = Fields(types[0]);
        string Of(FieldInfo[] fields, string name)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new NotSupportedException($"No field {name}.");
            return "$" + (0x7e0000 + 4 * index).ToString("x6") + ",x";
        }
        string Image(string name) => Of(imageFields, name);
        string Range(string name) => Of(rangeFields, name);
        string Arg(int i, int extra = 0) => Hex(f.Base + 4 * i + extra);
        string miss = Fresh(), small = Fresh(), noFlipX = Fresh(), noFlipY = Fresh();
        Code($"ldx {Arg(0)}");
        Require("bne");
        Code($"lda.l {Range("used")}|cmp.l {Range("capacity")}");
        Require("bcc", miss);
        Code($"ldx {Arg(1)}");
        Require("bne");
        EmitImageAxes(Image, Arg, miss);
        // The frame, then its tile.
        Code($"lda {Arg(4, 2)}");
        Require("beq", miss);
        Code($"lda.l {Image("tiles")}|tay|lda.l {Image("large")}|and #$00ff|beq {small}|lda #$0002|{small}:|sta $12|tyx|lda {Arg(4)}|cmp.l $7e0000,x");
        Require("bcc", miss);
        Code("sty $0e|asl|asl|clc|adc $0e|tax|lda.l $7e0004,x|sta $1e");
        // OAM byte 3 without the tile bit: flips, priority 3, palette.
        Code($"lda {Arg(5)}|and #$0007|asl|ora #$0030|sta $06");
        Code($"lda {Arg(6)}|and #$00ff|beq {noFlipX}|lda #$0040|tsb $06|{noFlipX}:");
        Code($"lda {Arg(7)}|and #$00ff|beq {noFlipY}|lda #$0080|tsb $06|{noFlipY}:");
        // Slot first + used, then used + 1.
        Code($"ldx {Arg(0)}|lda.l {Range("used")}|inc|sta.l {Range("used")}|dec|clc|adc.l {Range("first")}|asl|asl|tay");
        Code($"lda {Arg(2)}|sta $02|lda {Arg(3)}|sta $1c");
        Code("sep #$20|lda $02|sta $0200,y|lda $1c|sta $0201,y|lda $1e|sta $0202,y|lda $1f|and #$01|ora $06|sta $0203,y");
        Code("lda $03|and #$01|ora $12|sta $00|stz $01|jsr sprite_high_bits");
        Code($"lda #$0001|sta $00|stz $02|rts|{miss}:|stz $00|stz $02|rts");
        return true;
    }

    // A Graphics.LoadPoses sheet keeps the tile of each sprite of each pose in poseSprites, and poseTile holds the byte
    // offset of the pose in that table: $0c then points to the tiles of the pose and $14 becomes 0. Other sheets have no
    // poseSprites. Emitted only for a program that calls LoadPoses. X is the sheet.
    void CompactPoseTiles(Func<string, int, string> field)
    {
        if (!compactPoses) return;
        string plain = Fresh();
        Code($"lda.l {field("poseSprites", 0)}|beq {plain}|clc|adc $14|sta $0c|stz $14|{plain}:");
    }

    // PoseSheet.Draw after the pose check and the transfer: writes SpriteCount entries of the buffered sprite table from
    // the slot argument, as Ppu.SetSprite does, then their high-table bits through sprite_high_bits (Native/console.asm).
    // Direct page: $06 OAM byte 3 without the tile bit, $08/$0a/$0c the x, y and tile arrays, $0e sprites left,
    // $10 element offset, $12 size bit, $14 first tile of the pose, $16 slot, $18 x, $1a y, $02/$1c/$1e sprite x, y, tile.
    // With clip, the address of the sprite size when the pose crosses an edge of the screen, 0 otherwise: the sprites that
    // show no pixel are hidden instead.
    void EmitPoseDraw(bool palette, Func<string, int, string> field, Func<int, int, string> arg, string self, string clip = null)
    {
        string Field(string name, int extra = 0) => field(name, extra);
        string Arg(int i, int extra = 0) => arg(i, extra);
        int flipX = palette ? 6 : 5, flipY = flipX + 1;
        string loop = Fresh(), next = Fresh(), noFlipX = Fresh(), noFlipY = Fresh(), small = Fresh();
        Code($"lda {Arg(4)}|asl|asl|clc|adc.l {Field("poseTile")}|tax|lda.l $7e0004,x|sta $14|ldx {self}");
        Code(palette ? $"lda {Arg(5)}" : $"lda.l {Field("palette")}");
        Code($"and #$0007|asl|ora #$0030|sta $06");
        Code($"lda.l {Field("spriteX")}|sta $08|lda {Arg(flipX)}|and #$00ff|beq {noFlipX}|lda #$0040|tsb $06|lda.l {Field("mirrorX")}|sta $08|{noFlipX}:");
        Code($"lda.l {Field("spriteY")}|sta $0a|lda {Arg(flipY)}|and #$00ff|beq {noFlipY}|lda #$0080|tsb $06|lda.l {Field("mirrorY")}|sta $0a|{noFlipY}:");
        Code($"lda.l {Field("spriteTile")}|sta $0c|lda.l {Field("spriteCount")}|sta $0e|stz $10|stz $12");
        CompactPoseTiles(Field);
        Code($"lda.l {Field("large")}|and #$00ff|beq {small}|lda #$0002|sta $12|{small}:");
        Code($"lda {Arg(2)}|sta $18|lda {Arg(3)}|sta $1a|lda {Arg(1)}|sta $16");
        // Slots from 128, or negative, are ignored, as Ppu.SetSprite ignores them.
        Code($"lda {Arg(1, 2)}|beq {loop}|cmp #$ffff|beq {loop}|rts");
        if (clip == null) Code($"{loop}:|lda $16|cmp #$0080|bcs {next}|asl|asl|tay");
        else
        {
            Code($"{loop}:|lda $16|cmp #$0080");
            Require("bcc", next);
            Code("asl|asl|tay");
        }
        Code("lda $08|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $18|sta $02");
        Code("lda $0a|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $1a|sta $1c");
        Code("lda $0c|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $14|sta $1e");
        string hide = clip == null ? null : Fresh();
        if (clip != null)
        {
            // Hidden when x + size <= 0, x >= 256, y + size <= 0 or y >= 224.
            string write = Fresh(), left = Fresh(), across = Fresh(), top = Fresh();
            Code($"lda {clip}|beq {write}|sta $00");
            Code($"lda $02|bmi {left}|cmp #$0100|bcs {hide}|bra {across}|{left}:|clc|adc $00|bmi {hide}|beq {hide}|{across}:");
            Code($"lda $1c|bmi {top}|cmp #$00e0|bcs {hide}|bra {write}|{top}:|clc|adc $00|bmi {hide}|beq {hide}|{write}:");
        }
        Code("sep #$20|lda $02|sta $0200,y|lda $1c|sta $0201,y|lda $1e|sta $0202,y|lda $1f|and #$01|ora $06|sta $0203,y");
        Code("lda $03|and #$01|ora $12|sta $00|stz $01|jsr sprite_high_bits");
        if (clip != null) Code($"bra {next}|{hide}:|lda $16|jsr hide_sprite");
        Code($"{next}:|inc $16|lda $10|clc|adc #$0004|sta $10|dec $0e");
        Require("beq", loop);
    }
}
