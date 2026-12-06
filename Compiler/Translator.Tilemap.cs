// SPDX-License-Identifier: MPL-2.0
sealed partial class Translator
{
    // A holds the one-based atlas slot and X still points to the layer.
    // Tag records form one ROM block: advance a byte offset within that bank.
    void EmitTileTag(System.Reflection.FieldInfo[] fields, Frame frame, string empty)
    {
        string Field(string name, int word = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new InvalidOperationException($"Missing LdtkLayer.{name}");
            return $"${0x7e0000 + index * 4 + word:x6},x";
        }
        string tag = Hex(frame.Base + 12), bank = Hex(frame.Base + 14);
        string search = Fresh(), loop = Fresh(), next = Fresh(), test = Fresh(), found = Fresh();
        Code($"beq {empty}|dec|sta $0c|lda {Field("tags")}|sta $10|lda {Field("tags", 2)}|sta $12|ora $10|beq {empty}");
        Code($"lda {tag}|ora {bank}"); Require("bne");
        Code($"lda {tag}|cmp {Field("cachedTagName")}|bne {search}|lda {bank}|cmp {Field("cachedTagName", 2)}|bne {search}");
        Code($"lda {Field("cachedTileBits")}|sta $10|lda {Field("cachedTileBits", 2)}|sta $12|bra {test}");
        Code($"{search}:|ldy #$0000|{loop}:|lda [$10],y|cmp {tag}|bne {next}|iny|iny|lda [$10],y|dey|dey|cmp {bank}|beq {found}");
        // A name can have a zero low word. Check both words of the terminator.
        Code($"{next}:|lda [$10],y|iny|iny|ora [$10],y");
        Require("bne", empty);
        Code($"dey|dey|tya|clc|adc {Field("tagStride")}|tay|bra {loop}");
        Code($"{found}:|lda {tag}|sta {Field("cachedTagName")}|lda {bank}|sta {Field("cachedTagName", 2)}");
        Code($"tya|clc|adc #$0004|clc|adc $10|sta $10|sta {Field("cachedTileBits")}|lda $12|sta {Field("cachedTileBits", 2)}");
        Code($"{test}:|lda $0c|lsr|lsr|lsr|tay|sep #$20|lda [$10],y|rep #$20|sta $08");
        Code("lda $0c|and #$0007|tax|sep #$20|lda.l tile_tag_masks,x|and $08|rep #$20|and #$00ff");
        string clear = Fresh();
        Code($"beq {clear}|lda #$0001|{clear}:");
    }

    // Directory entries are bank-local ROM columns of native 16-bit BG1 entries.
    // VMAIN increments by 32 words after each pair. A complete teleport uses the
    // same loop, bounded by one viewport plus its partially visible edge tile.
    void EmitTileColumns(System.Reflection.MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        string Field(string name, int extra = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new InvalidOperationException($"Missing TilemapStream.{name}");
            return $"${0x7e0000 + index * 4 + extra:x6},x";
        }
        string camera = Hex(frame.Base + 4);
        string large = Fresh(), bounds = Fresh(), full = Fresh(), left = Fresh(), range = Fresh(), upload = Fresh();
        Code($"ldx {Hex(frame.Base)}|lda {Field("secondBlockBit")}|beq {large}");
        Code($"lda {camera}|lsr|lsr|lsr|sta $08|lda {camera}|clc|adc #$0107|lsr|lsr|lsr|bra {bounds}");
        Code($"{large}:|lda {camera}|lsr|lsr|lsr|lsr|sta $08|lda {camera}|clc|adc #$010f|lsr|lsr|lsr|lsr");
        // [first,end) is the old visible interval. A non-overlapping jump reads only the new viewport.
        Code($"{bounds}:|sta $0a|lda {Field("first")}|sta $0c|lda {Field("end")}|sta $0e");
        Code($"lda $08|sta {Field("first")}|cmp $0e|bcs {full}|lda $0a|cmp $0c|bcc {full}|beq {full}");
        Code($"lda $08|cmp $0c|bcc {left}|lda $0e|sta $08|bra {full}|{left}:|lda $0c|bra {range}");
        Code($"{full}:|lda $0a|{range}:|asl|asl|sta $0c|lda $0a|sta {Field("end")}|lda $08|asl|asl|cmp $0c|bcc {upload}|rts");
        Code($"{upload}:|tay|lda {Field("directory")}|sta $10|lda {Field("directory", 2)}|sta $12");
        Code($"lda {Field("secondBlockBit")}|asl|asl|asl|asl|asl|sta $1a|lda $08|and {Field("secondBlockBit")}|asl|asl|asl|asl|asl|sta $0a");
        Code("lda $08|and #$001f|ora $0a|ora #$4000|tax|lda #$1801|sta $4310|stz $4315|sep #$20|lda #$81|sta $2115|rep #$20");
        // X is the physical BG1 address, Y the directory offset. Each ROM record
        // directly programs A1T, A1B and DASL. A transfer leaves DASH at zero.
        string loop = Fresh(), next = Fresh();
        Code($"{loop}:|stx $2116|lda [$10],y|sta $4312|iny|iny|lda [$10],y|sta $4314|sep #$20|lda #$02|sta $420b|rep #$20");
        Code($"iny|iny|cpy $0c|bcs {next}|inx|txa|and #$001f|bne {loop}|txa|eor $1a|and #$4400|tax|bra {loop}");
        Code($"{next}:|sep #$20|lda #$80|sta $2115|rep #$20|rts");
    }
}
