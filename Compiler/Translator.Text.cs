// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    bool EmitLayoutPage(MethodBase method, Frame frame)
    {
        Type[] parameters = [typeof(byte[]), typeof(int), typeof(int), typeof(string), typeof(int)];
        if (!method.IsStatic || method is not MethodInfo info || info.ReturnType != typeof(int) ||
            !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameters)) return false;
        string Arg(int i, int half = 0) => Hex(frame.Base + i * 4 + half);
        string invalid = Fresh(), size = Fresh(), pointer = Fresh(), row = Fresh(), scan = Fresh();
        string printable = Fresh(), lineEnd = Fresh(), pad = Fresh(), spaces = Fresh(), control = Fresh();
        string consume = Fresh(), advance = Fresh(), done = Fresh(), result = Fresh();

        Code($"lda {Arg(1,2)}|ora {Arg(2,2)}|ora {Arg(4,2)}"); Require("beq", invalid);
        foreach (int i in new[] {1, 2})
        {
            Code($"lda {Arg(i)}|dec|cmp #$0020"); Require("bcc", invalid);
        }
        // Validate the entire destination before the first store. Product <= 1024.
        Code($"ldx {Arg(0)}"); Require("bne", invalid);
        Code($"ldy {Arg(2)}|lda #$0000|{size}:|clc|adc {Arg(1)}|dey|bne {size}|cmp.l $7e0000,x");
        string fits = Fresh();
        Code($"beq {fits}"); Require("bcc", invalid);
        Code($"{fits}:|txa|clc|adc #$0004|sta $10|lda #$007e|sta $12");
        Code($"lda {Arg(3)}|sta $08|lda {Arg(3,2)}|sta $0a|ldy #$0010|lda [$08],y|cmp {Arg(4)}"); Require("bcs", invalid);
        Code($"ldy #$0018|lda [$08],y|and #$00ff|ldy #$0014|cmp #$0003|bne {pointer}|ldy #$0008");
        Code($"{pointer}:|lda [$08],y|sta $14|clc|adc {Arg(4)}|tax|iny|iny|lda [$08],y|adc #$0000|sta $0a|stx $08");

        // Write glyphs as they are scanned. If the last word wraps, overwrite its
        // tentative cells with spaces and resume the next row at that word.
        Code($"{row}:|ldy #$0000|ldx #$0000|sep #$20|{scan}:|lda [$08],y|cmp #$20|bcc {lineEnd}|bne {printable}|tyx");
        Code($"{printable}:|sec|sbc #$20|sta [$10],y|iny|cpy {Arg(1)}|bcc {scan}");
        Code($"lda [$08],y|cmp #$21|bcc {lineEnd}|cpx #$0000|beq {lineEnd}|txy");
        Code($"{lineEnd}:|sty $16|cpy {Arg(1)}|beq {spaces}|lda #$00|{pad}:|sta [$10],y|iny|cpy {Arg(1)}|bcc {pad}");
        Code($"{spaces}:|ldy $16|{spaces}_loop:|lda [$08],y|cmp #$20|bne {control}|iny|bra {spaces}_loop");
        Code($"{control}:|cmp #$0d|bne {control}_single|iny|lda [$08],y|cmp #$0a|beq {consume}|bra {advance}");
        Code($"{control}_single:|cmp #$00|beq {advance}|cmp #$20|bcs {advance}|{consume}:|iny");
        Code($"{advance}:|rep #$20|tya|clc|adc $08|sta $08|bcc {advance}_bank|inc $0a|{advance}_bank:");
        Code($"dec {Arg(2)}|beq {done}|lda $10|clc|adc {Arg(1)}|sta $10|jmp {row}");
        Code($"{done}:|ldy #$0000|sep #$20|lda [$08],y|rep #$20|and #$00ff|beq {result}|lda $08|sec|sbc $14");
        Code($"{result}:|sta $00|stz $02|rts|{invalid}:|lda #$ffff|sta $00|sta $02|rts");
        return true;
    }

    bool EmitFontGlyph(MethodBase method, Frame frame)
    {
        if (method.IsStatic || method is not MethodInfo info || info.ReturnType != typeof(void) ||
            !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(int), typeof(int), typeof(int) }))
            return false;
        var fields = Fields(method.DeclaringType!);
        int Offset(string name, Type t) => 4 * Array.FindIndex(fields, field => field.Name == name && field.FieldType == t);
        int loaded = Offset("fontLoaded", typeof(bool)), pages = Offset("pages", typeof(int));
        int map = Offset("textMap", typeof(int)), size = Offset("cellPixels", typeof(int));
        if (loaded < 0 || pages < 0 || map < 0 || size < 0) return false;
        string Field(int n) => $"${0x7e0000+n:x6},x";
        string Arg(int i) => Hex(frame.Base + i * 4);
        string done = Fresh(), store = Fresh();
        Code($"lda {Hex(frame.Base+6)}|ora {Hex(frame.Base+10)}|ora {Hex(frame.Base+14)}|bne {done}");
        Code($"ldx {Arg(0)}|lda.l {Field(loaded)}|beq {done}|lda {Arg(3)}|cmp #$0060|bcs {done}");
        Code($"lda {Arg(2)}|cmp #$0020|bcs {done}|asl|asl|asl|asl|asl|sta $08");
        Code($"lda {Arg(1)}|lsr|lsr|lsr|lsr|lsr|cmp.l {Field(pages)}|bcs {done}");
        Code($"lda {Arg(1)}|and #$ffe0|asl|asl|asl|asl|asl|clc|adc.l {Field(map)}|adc $08|sta $08");
        Code($"lda {Arg(1)}|and #$001f|ora $08|tay|sep #$20|lda #$80|sta $2115|rep #$20|sty $2116");
        Code($"lda.l {Field(size)}|cmp #$0010|lda {Arg(3)}|bcc {store}|clc|adc #$2020|{store}:|sta $2118|{done}:|rts");
        return true;
    }

    // Search [low, high). Every table fits one resource bank; its entries may
    // reference strings in any bank, so compare both halves of each pointer.
    void EmitCatalogLookup(Frame frame)
    {
        string table = Hex(frame.Base), bank = Hex(frame.Base + 2);
        string key = Hex(frame.Base + 4), keyBank = Hex(frame.Base + 6);
        string loop = Fresh(), left = Fresh(), right = Fresh(), missing = Fresh();
        Code($"lda {table}|sta $08|lda {bank}|sta $0a|ora $08|beq {missing}");
        Code("ldy #$0000|lda [$08],y|sta $0e|stz $0c");
        Code($"{loop}:|lda $0c|cmp $0e|bcs {missing}|clc|adc $0e|lsr|sta $10|asl|asl|asl|clc|adc #$0006|tay");
        Code($"lda [$08],y|cmp {keyBank}|bcc {right}|bne {left}|dey|dey|lda [$08],y|cmp {key}|bcc {right}|bne {left}");
        Code("iny|iny|iny|iny|lda [$08],y|sta $00|iny|iny|lda [$08],y|sta $02|rts");
        Code($"{left}:|lda $10|sta $0e|bra {loop}|{right}:|lda $10|inc|sta $0c|bra {loop}");
        Code($"{missing}:|stz $00|stz $02|rts");
    }

    // Validate the full-width public coordinates, then scan at most one
    // row for its wrap point, then stream complete tile/attribute words to VRAM.
    bool EmitWindow(MethodBase method, Frame frame)
    {
        string Arg(int i) => Hex(frame.Base + i * 4);
        string row = Fresh(), scan = Fresh(), counted = Fresh(), limit = Fresh(), emit = Fresh();
        string copy = Fresh(), pad = Fresh(), fill = Fresh(), spaces = Fresh(), control = Fresh();
        string advance = Fresh(), endLine = Fresh(), next = Fresh();
        Type[] parameters = [typeof(int), typeof(int), typeof(int), typeof(int), typeof(string)];
        bool paged = method.Name == "WriteWindowPage";
        if (paged) parameters = [..parameters, typeof(int)];
        if (method.IsStatic || method is not MethodInfo info || info.ReturnType != (paged ? typeof(int) : typeof(bool)) ||
            !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameters)) return false;
        var fields = Fields(method.DeclaringType!);
        int Offset(string name, Type t) => 4 * Array.FindIndex(fields, field => field.Name == name && field.FieldType == t);
        int loaded = Offset("fontLoaded", typeof(bool)), pages = Offset("pages", typeof(int));
        int map = Offset("textMap", typeof(int)), size = Offset("cellPixels", typeof(int));
        if (loaded < 0 || pages < 0 || map < 0 || size < 0) return false;
        string Field(int n) => $"${0x7e0000+n:x6},x";
        string invalid = Fresh(), baseReady = Fresh();
        Code($"lda {Hex(frame.Base+6)}|ora {Hex(frame.Base+10)}|ora {Hex(frame.Base+14)}|ora {Hex(frame.Base+18)}");
        Require("beq", invalid);
        Code($"ldx {Arg(0)}|lda.l {Field(loaded)}"); Require("bne", invalid);
        Code($"lda {Arg(1)}|lsr|lsr|lsr|lsr|lsr|cmp.l {Field(pages)}"); Require("bcc", invalid);
        Code($"lda {Arg(1)}|and #$ffe0|asl|asl|asl|asl|asl|clc|adc.l {Field(map)}|sta $0c");
        Code($"lda {Arg(1)}|and #$001f|sta $12|lda #$0020|sec|sbc $12|cmp {Arg(3)}"); Require("bcs", invalid);
        Code($"lda {Arg(3)}"); Require("bne", invalid);
        Code($"lda {Arg(2)}|cmp #$0020"); Require("bcc", invalid);
        Code($"asl|asl|asl|asl|asl|clc|adc $12|clc|adc $0c|sta $0c|lda #$0020|sec|sbc {Arg(2)}|cmp {Arg(4)}"); Require("bcs", invalid);
        Code($"lda {Arg(4)}"); Require("bne", invalid);
        Code($"lda.l {Field(size)}|cmp #$0010|bne {baseReady}|lda #$2020|bra {baseReady}_store|{baseReady}:|lda #$0000|{baseReady}_store:|sta $0e|sec|sbc #$0020|sta $10");
        Code($"lda {Arg(5)}|sta $08|lda {Hex(frame.Base+22)}|sta $0a");
        if (paged)
        {
            // ROM resources fit one bank. Compare the offset to the encoded display length.
            Code($"lda {Hex(frame.Base+26)}"); Require("beq", invalid);
            Code($"ldy #$0010|lda [$08],y|cmp {Arg(6)}"); Require("bcs", invalid);
        }
        Code($"ldy #$0018|lda [$08],y|and #$00ff|ldy #$0014|cmp #$0003|bne {row}_pointer|ldy #$0008|{row}_pointer:|lda [$08],y|tax|iny|iny|lda [$08],y|sta $0a|stx $08");
        if (paged)
            Code($"stx $14|txa|clc|adc {Arg(6)}|sta $08|bcc {row}_start|inc $0a|{row}_start:");
        Code("sep #$20|lda #$80|sta $2115|rep #$20");
        Code($"{row}:|lda $0c|sta $2116|ldy #$0000|ldx #$0000|sep #$20");
        Code($"{scan}:|lda [$08],y|cmp #$20|bcc {emit}|cpy {Arg(3)}|beq {limit}|cmp #$20|bne {counted}|tyx");
        Code($"{counted}:|iny|bra {scan}|{limit}:|cmp #$20|beq {emit}|cpx #$0000|beq {emit}|txy");
        Code($"{emit}:|rep #$20|sty $12|tya|tax|beq {pad}|ldy #$0000");
        Code($"{copy}:|lda [$08],y|and #$00ff|clc|adc $10|sta $2118|iny|dex|bne {copy}");
        Code($"{pad}:|lda {Arg(3)}|sec|sbc $12|tax|beq {spaces}|lda $0e");
        Code($"{fill}:|sta $2118|dex|bne {fill}");
        Code($"{spaces}:|ldy $12|sep #$20|{spaces}_loop:|lda [$08],y|cmp #$20|bne {control}|iny|bra {spaces}_loop");
        Code($"{control}:|cmp #$0d|bne {endLine}|iny|lda [$08],y|cmp #$0a|beq {advance}|bra {next}");
        Code($"{endLine}:|cmp #$00|beq {next}|cmp #$20|bcs {next}|{advance}:|iny");
        Code($"{next}:|rep #$20|tya|clc|adc $08|sta $08|bcc {next}_addr|inc $0a|{next}_addr:");
        Code($"lda $0c|clc|adc #$0020|sta $0c|dec {Arg(4)}|beq {next}_done|jmp {row}|{next}_done:");
        if (paged)
        {
            Code($"ldy #$0000|sep #$20|lda [$08],y|rep #$20|and #$00ff|beq {next}_return|lda $08|sec|sbc $14|{next}_return:");
            Code($"sta $00|stz $02|rts|{invalid}:|lda #$ffff|sta $00|sta $02|rts");
        }
        else Code($"lda #$0001|sta $00|stz $02|rts|{invalid}:|stz $00|stz $02|rts");
        return true;
    }

    bool EmitNumberTiles(MethodBase method, Frame frame)
    {
        bool tilemap = method.DeclaringType!.FullName == "SuperNes.Tilemap";
        Type[] staticArgs = [typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(int), typeof(int)];
        Type[] instanceArgs = [typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool)];
        if (method.Name != (tilemap ? "WriteNumber" : "WriteNumberTiles") || method.IsStatic == tilemap ||
            method is not MethodInfo info || info.ReturnType != typeof(bool) ||
            !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(tilemap ? instanceArgs : staticArgs))
            return false;

        var fields = Fields(method.DeclaringType);
        int Offset(string name, Type type) => 4 * Array.FindIndex(fields, field => field.Name == name && field.FieldType == type);
        int loaded = Offset("fontLoaded", typeof(bool)), pages = Offset("pages", typeof(int));
        int map = Offset("textMap", typeof(int)), size = Offset("cellPixels", typeof(int));
        if (tilemap && (loaded < 0 || pages < 0 || map < 0 || size < 0)) return false;
        string Field(int offset) => $"${0x7e0000 + offset:x6},x";
        string Arg(int i, int word = 0) => Hex(frame.Base + i * 4 + word);
        string column = tilemap ? "$18" : Arg(1);
        string invalid = Fresh(), overflow = Fresh();
        string magnitude = Fresh(), scan = Fresh(), found = Fresh(), pad = Fresh();
        string padding = Fresh(), sign = Fresh(), digits = Fresh(), subtract = Fresh(), digit = Fresh();
        string next = Fresh(), hashes = Fresh(), powers = Fresh();

        Code($"lda {Arg(1,2)}|ora {Arg(2,2)}|ora {Arg(4,2)}"); Require("beq", invalid);
        if (tilemap)
        {
            string fontReady = Fresh();
            Code($"ldx {Arg(0)}|lda.l {Field(loaded)}"); Require("bne", invalid);
            Code($"lda {Arg(1)}|and #$001f|sta $18");
            Code($"lda {Arg(1)}|lsr|lsr|lsr|lsr|lsr|cmp.l {Field(pages)}"); Require("bcc", invalid);
            Code($"asl|asl|asl|asl|asl|asl|asl|asl|asl|asl|clc|adc.l {Field(map)}|sta $1a");
            Code($"lda.l {Field(size)}|cmp #$0010|bne {fontReady}|lda #$2020|bra {fontReady}_store|{fontReady}:|lda #$0000|{fontReady}_store:|sta $14");
        }
        else
        {
            Code($"lda {Arg(1)}|cmp #$0020"); Require("bcc", invalid);
            Code($"lda {Arg(7)}|xba|and #$ff00|ora {Arg(6)}|sta $14");
        }
        Code($"lda {Arg(2)}|cmp #$0020"); Require("bcc", invalid);
        Code($"lda {Arg(4)}"); Require("bne", invalid);
        Code($"lda #$0020|sec|sbc {column}|cmp {Arg(4)}"); Require("bcs", invalid);

        // Configure the sequential tilemap write. A word store writes both the tile and its attributes.
        string mapAddress = tilemap ? "$1a" : Arg(0);
        Code($"lda {Arg(2)}|asl|asl|asl|asl|asl|clc|adc {column}|clc|adc {mapAddress}|tay");
        Code("sep #$20|lda #$80|sta $2115|rep #$20|sty $2116");

        // Unsigned magnitude represents Int32.MinValue exactly.
        Code($"stz $12|lda {Arg(3)}|sta $08|lda {Arg(3,2)}|sta $0a|bpl {magnitude}");
        Code("inc $12|lda #$0000|sec|sbc $08|sta $08|lda #$0000|sbc $0a|sta $0a");
        string low = powers + "_low", high = powers + "_high";
        string scanWide = Fresh(), scanWord = Fresh();
        Code($"{magnitude}:|lda $0a|bne {scanWide}|ldx #$0014|lda #$0005|sta $10|bra {scanWord}");
        Code($"{scanWide}:|ldx #$0000|lda #$000a|sta $10");
        Code($"{scan}:|lda $0a|cmp.l {high},x|bcc {next}|bne {found}|lda $08|cmp.l {low},x|bcs {found}");
        Code($"{next}:|inx|inx|inx|inx|dec $10|bra {scan}");
        Code($"{scanWord}:|cpx #$0024|beq {found}|lda $08|cmp.l {low},x|bcs {found}|inx|inx|inx|inx|dec $10|bra {scanWord}");
        Code($"{found}:|lda $10|clc|adc $12|sta $16|lda {Arg(4)}|sec|sbc $16"); Require("bcs", overflow);
        Code($"tay|lda {Arg(5)}|beq {pad}|lda $12|beq {pad}|lda #$000d|clc|adc $14|sta $2118");
        Code($"{pad}:|cpy #$0000|beq {sign}|lda {Arg(5)}|beq {padding}|lda #$0010");
        Code($"{padding}:|clc|adc $14|{padding}_loop:|sta $2118|dey|bne {padding}_loop");
        Code($"{sign}:|lda {Arg(5)}|bne {digits}|lda $12|beq {digits}|lda #$000d|clc|adc $14|sta $2118");

        string wordDigits = Fresh(), wordSubtract = Fresh(), wordDigit = Fresh(), done = Fresh();
        Code($"{digits}:|cpx #$0018|bcs {wordDigits}|lda.l {low},x|sta $0c|lda.l {high},x|sta $0e|ldy #$0010");
        Code($"{subtract}:|lda $08|sec|sbc $0c|sta $16|lda $0a|sbc $0e|bcc {digit}");
        Code($"sta $0a|lda $16|sta $08|iny|bra {subtract}");
        Code($"{digit}:|tya|clc|adc $14|sta $2118|inx|inx|inx|inx|dec $10|bne {digits}|bra {done}");

        // Once the current place is 1000 or less, the remainder fits in one word.
        // Subtract eight places at once when possible, then finish the digit.
        string small = Fresh();
        Code($"{wordDigits}:|lda.l {low},x|sta $0c|asl|asl|asl|sta $16|ldy #$0010|lda $08");
        Code($"cmp $16|bcc {wordSubtract}|sbc $16|ldy #$0018");
        Code($"{wordSubtract}:|sec|sbc $0c|bcc {small}|iny|bra {wordSubtract}");
        Code($"{small}:|adc $0c|sta $08|tya|clc|adc $14|sta $2118|inx|inx|inx|inx|dec $10|bne {wordDigits}|{done}:");
        Code("lda #$0001|sta $00|stz $02|rts");
        Code($"{overflow}:|ldy {Arg(4)}|lda #$0003|clc|adc $14|{hashes}:|sta $2118|dey|bne {hashes}");
        Code($"{invalid}:|stz $00|stz $02|rts");

        // Keep both halves in the same code bank as the routine.
        Place(low);
        Settle();
        rom.Number(1000000000 & 65535, 2);
        Place(high);
        rom.Number(1000000000 >> 16, 2);
        for (int power = 100000000; power != 0; power /= 10) rom.Number(power, 4);
        return true;
    }
}
