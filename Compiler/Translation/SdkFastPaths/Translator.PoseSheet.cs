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
        string kept = Fresh(), queued = Fresh();
        Code($"lda.l {Field("shared")}|and #$00ff");
        Require("bne", showPose ? refused : kept);
        Code($"lda {Arg(poseArg)}|cmp.l {Field("pose")}|beq {kept}|sta $14");
        Code($"lda.l {Field("runs")}|sta $18|lda.l {Field("runs", 2)}|sta $1a");
        Code($"lda.l {Field("tiles")}|sta $1c|lda.l {Field("tiles", 2)}|sta $1e");
        Code($"lda.l {Field("firstTile")}|asl|asl|asl|asl|sta $16");
        Code($"lda.l {Field("pose")}|jsr pose_queue|ldx {self}|lda $00|beq {queued}");
        Code($"lda {Arg(poseArg)}|sta.l {Field("pose")}|lda #$0000|sta.l {Field("pose", 2)}|{queued}:");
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

    // PoseSheet.Draw after the pose check and the transfer: writes SpriteCount entries of the buffered sprite table from
    // the slot argument, as Ppu.SetSprite does, then their high-table bits through sprite_high_bits (Native/console.asm).
    // Direct page: $06 OAM byte 3 without the tile bit, $08/$0a/$0c the x, y and tile arrays, $0e sprites left,
    // $10 element offset, $12 size bit, $14 first tile of the pose, $16 slot, $18 x, $1a y, $02/$1c/$1e sprite x, y, tile.
    void EmitPoseDraw(bool palette, Func<string, int, string> field, Func<int, int, string> arg, string self)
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
        Code($"lda.l {Field("large")}|and #$00ff|beq {small}|lda #$0002|sta $12|{small}:");
        Code($"lda {Arg(2)}|sta $18|lda {Arg(3)}|sta $1a|lda {Arg(1)}|sta $16");
        // Slots from 128, or negative, are ignored, as Ppu.SetSprite ignores them.
        Code($"lda {Arg(1, 2)}|beq {loop}|cmp #$ffff|beq {loop}|rts");
        Code($"{loop}:|lda $16|cmp #$0080|bcs {next}|asl|asl|tay");
        Code("lda $08|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $18|sta $02");
        Code("lda $0a|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $1a|sta $1c");
        Code("lda $0c|clc|adc $10|tax|lda.l $7e0004,x|clc|adc $14|sta $1e");
        Code("sep #$20|lda $02|sta $0200,y|lda $1c|sta $0201,y|lda $1e|sta $0202,y|lda $1f|and #$01|ora $06|sta $0203,y");
        Code("lda $03|and #$01|ora $12|sta $00|stz $01|jsr sprite_high_bits");
        Code($"{next}:|inc $16|lda $10|clc|adc #$0004|sta $10|dec $0e");
        Require("beq", loop);
    }
}
