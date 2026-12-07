// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // At most one new leading edge can be entered by a move of one cell or less.
    // All rejected cases run the original signed Int32 sweep with untouched arguments.
    void EmitShortGridMove(MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        var imported = fields.FirstOrDefault(field => field.Name == "imported");
        if (imported == null || method.IsStatic || method.GetParameters().Length != 5) return;
        var layer = Fields(imported.FieldType);
        if (!new[] { "cells", "rows", "columns", "size" }.All(n => fields.Any(f => f.Name == n)) ||
            !new[] { "directory", "stride" }.All(n => layer.Any(f => f.Name == n))) return;
        string Field(FieldInfo[] layout, string name, int extra = 0) =>
            "$" + (0x7e0000 + 4 * Array.FindIndex(layout, f => f.Name == name) + extra).ToString("x6") + ",x";
        string Arg(int i, int extra = 0) => Hex(frame.Base + i * 4 + extra);
        bool horizontal = method.Name == "MoveX";
        string origin = Arg(horizontal ? 1 : 2), across = Arg(horizontal ? 2 : 1);
        string extent = Arg(horizontal ? 3 : 4), breadth = Arg(horizontal ? 4 : 3);
        string slow = Fresh(), free = Fresh(), hit = Fresh(), negative = Fresh(), edgeReady = Fresh();
        string divide = Fresh(), importedGrid = Fresh(), ramLoop = Fresh(), romLoop = Fresh();
        string byteCell = Fresh(), checkedCell = Fresh(), positiveGap = Fresh();
        Code($"ldx {Arg(0)}"); Require("bne");
        Code($"lda {Arg(1,2)}|ora {Arg(2,2)}|ora {Arg(3,2)}|ora {Arg(4,2)}|ora.l {Field(fields,"size",2)}");
        Require("beq", slow);
        Code($"lda {origin}|ora {across}|ora {extent}|ora {breadth}"); Require("bpl", slow);
        Code($"lda {extent}"); Require("bne", slow);
        Code($"lda {breadth}"); Require("bne", slow);
        Code($"lda.l {Field(fields,"size")}|cmp #$0008"); Require("bcs", slow);
        Code("sta $0e|dec|sta $10|and $0e"); Require("beq", slow);

        // $08 is the leading face, $14 the signed distance to contact.
        Code($"lda {Arg(5,2)}|bne {negative}|lda {Arg(5)}|dec|cmp $0e"); Require("bcc", slow);
        Code($"lda {origin}|clc|adc {extent}|sta $08|eor #$ffff|inc|and $10|sta $14|cmp {Arg(5)}");
        Require("bcc", free);
        Code("clc|adc $08"); Require("bcc", slow);
        Code($"sta $08|bra {edgeReady}");
        Code($"{negative}:|cmp #$ffff"); Require("beq", slow);
        Code($"lda {Arg(5)}|eor #$ffff|cmp $0e"); Require("bcc", slow);
        Code($"inc|sta $14|lda {origin}|and $10|cmp $14");
        Require("bcc", free);
        Code("eor #$ffff|inc|sta $14");
        Code($"clc|adc {origin}"); Require("bne", free);
        Code($"dec|sta $08|{edgeReady}:");

        // Divide the face and both endpoints of the orthogonal span together.
        Code($"lda {across}|sta $0a|clc|adc {breadth}|dec|sta $0c|lda $0e");
        Code($"{divide}:|lsr $08|lsr $0a|lsr $0c|lsr|cmp #$0001|bne {divide}");
        string edgeCount = Field(fields, horizontal ? "columns" : "rows");
        string spanCount = Field(fields, horizontal ? "rows" : "columns");
        string spanReady = Fresh();
        Code($"lda $08|cmp.l {edgeCount}"); Require("bcc", free);
        Code($"lda $0a|cmp.l {spanCount}"); Require("bcc", free);
        Code($"lda $0c|cmp.l {spanCount}|bcc {spanReady}|lda.l {spanCount}|dec|sta $0c|{spanReady}:");
        string row = horizontal ? "$0a" : "$08", col = horizontal ? "$08" : "$0a";
        Code($"lda.l {Field(fields,"imported")}|bne {importedGrid}");

        // RAM arrays are contiguous. Compute the first offset once, then step
        // one byte across columns or one complete row down the array.
        Code($"lda.l {Field(fields,"columns")}|sta $16");
        Code($"lda $16|sta $12|lda {row}|sta $10");
        MultiplyDimensions();
        Code($"clc|adc {col}|clc|adc.l {Field(fields,"cells")}|tax");
        Code($"{ramLoop}:|sep #$20|lda.l $7e0008,x|rep #$20|and #$00ff"); Require("beq", hit);
        Code("lda $0a|cmp $0c"); Require("bcc", free);
        Code(horizontal ? "txa|clc|adc $16|tax" : "inx");
        Code($"inc $0a|bra {ramLoop}");

        // LDtk stores a banked pointer per row and byte or word cells.
        Code($"{importedGrid}:|tax|lda.l {Field(layer,"directory")}|sta $1c|lda.l {Field(layer,"directory",2)}|sta $1e");
        Code($"{romLoop}:|lda {row}|asl|asl|tay|lda [$1c],y|sta $18|iny|iny|lda [$1c],y|sta $1a");
        Code($"ldy {col}|lda.l {Field(layer,"stride")}|cmp #$0001|beq {byteCell}|tya|asl|tay|lda [$18],y|bra {checkedCell}");
        Code($"{byteCell}:|sep #$20|lda [$18],y|rep #$20|and #$00ff|{checkedCell}:");
        Require("beq", hit);
        Code($"lda $0a|cmp $0c|bcs {free}|inc $0a|bra {romLoop}");
        Code($"{free}:|lda {Arg(5)}|sta $00|lda {Arg(5,2)}|sta $02|rts");
        Code($"{hit}:|lda $14|sta $00|stz $02|bpl {positiveGap}|dec $02|{positiveGap}:|rts|{slow}:");
    }
}
