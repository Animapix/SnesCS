// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // CollisionGrid.MoveYSlopes in 16-bit 65816 code, using the hardware divider and multiplier.
    // It covers non-negative coordinates and travels below 65,536 with cells of 1 to 255 pixels; any other
    // case falls through to the C# body with untouched arguments. Scratch: direct page $08-$1F and the
    // method's own locals, which the C# body initializes again if it runs.
    void EmitSlopesFastPath(MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        var imported = fields.FirstOrDefault(field => field.Name == "imported");
        var layer = imported == null ? [] : Fields(imported.FieldType);
        var parameters = method.GetParameters();
        bool Has(FieldInfo[] layout, params string[] names) => names.All(n => layout.Any(f => f.Name == n));
        if (method.IsStatic || parameters.Length != 7 || parameters[5].ParameterType != typeof(byte[]) ||
            !Has(fields, "cells", "imported", "rows", "columns", "size", "landed") || !Has(layer, "directory", "stride") ||
            frame.Body.LocalVariables.Count < 8)
            return;
        string Field(FieldInfo[] layout, string name, int extra = 0) =>
            "$" + (0x7e0000 + 4 * Array.FindIndex(layout, f => f.Name == name) + extra).ToString("x6") + ",x";
        string Arg(int i, int extra = 0) => Hex(frame.Base + i * 4 + extra);
        string Local(int i) => Hex(frame.Base + (frame.Args + i) * 4);
        string profiles = Local(0), last = Local(1), heights = Local(2), columns = Local(3), cell = Local(4);
        string receiver = Local(5);
        const string Col = "$08", Column = "$0a", Feet = "$0c", Bottom = "$0e", Row = "$14", RowEnd = "$16", Top = "$18", Size = "$1a";
        string slow = Fresh(), travel = Fresh(), topNegative = Fresh(), topReady = Fresh(), lastReady = Fresh();
        string romGrid = Fresh(), loop = Fresh(), value = Fresh(), next = Fresh(), small = Fresh(), indexed = Fresh();
        string floorReady = Fresh(), positive = Fresh(), byteCell = Fresh(), inTable = Fresh(), ramLoop = Fresh(), ramNext = Fresh();
        string far1 = Fresh(), far2 = Fresh(), far3 = Fresh(), far4 = Fresh(), far5 = Fresh(), far6 = Fresh();
        const string Divide = "sep #$20|lda $1a|sta.l $004206|rep #$20|nop|nop|nop|nop|nop|nop|nop|nop";

        // Cases the 16-bit path does not cover.
        Code($"ldx {Arg(0)}"); Require("bne", slow);
        Code($"stx {receiver}");
        Code($"lda {Arg(1,2)}|ora {Arg(2,2)}|ora {Arg(3,2)}|ora {Arg(4,2)}|ora {Arg(5,2)}|ora {Arg(7,2)}");
        Require("beq", slow);
        Code($"lda {Arg(3)}"); Require("bne", slow);
        Code($"lda {Arg(4)}"); Require("bne", slow);
        Code($"lda.l {Field(fields,"size",2)}|ora.l {Field(fields,"rows",2)}|ora.l {Field(fields,"columns",2)}"); Require("beq", slow);
        Code($"lda.l {Field(fields,"size")}"); Require("bne", slow);
        Code("cmp #$0100"); Require("bcc", slow);
        Code($"sta {Size}|lda.l {Field(fields,"columns")}|sta {columns}");
        Code($"lda {Arg(6)}"); Require("bne", slow);
        Code($"sta {heights}|tax|lda.l $7e0002,x"); Require("beq", slow);
        Code($"lda.l $7e0000,x|sta {profiles}|ldx {receiver}");
        Code($"lda #$0000|sta.l {Field(fields,"landed")}|sta.l {Field(fields,"landed",2)}");

        // Foot column and pixel column inside the cell.
        Code($"lda {Arg(3)}|lsr|clc|adc {Arg(1)}"); Require("bcc", slow);
        Code($"sta.l $004204|{Divide}|lda.l $004214|cmp {columns}"); Require("bcc", travel);
        Code($"sta {Col}|lda.l $004216|sta {Column}");
        // Feet, bottom of the search and last row.
        Code($"lda {Arg(2)}|clc|adc {Arg(4)}"); Require("bcc", slow);
        Code($"sta {Feet}|clc|adc {Arg(5)}"); Require("bcc", slow);
        Code($"clc|adc {Arg(7)}"); Require("bcc", slow);
        Code($"sta {Bottom}|sta.l $004204|{Divide}");
        Code($"lda.l {Field(fields,"rows")}"); Require("bne", travel);
        Code($"dec|sta {last}|lda.l $004214|cmp {last}|bcs {lastReady}|sta {last}|{lastReady}:");
        // First row from one cell above the feet; RowEnd is the bottom edge of that row in pixels.
        Code($"lda {Feet}|sec|sbc {Size}|bcc {topNegative}");
        Code($"sta {Top}|sta.l $004204|{Divide}|lda.l $004214|sta {Row}");
        Code($"lda {Top}|sec|sbc.l $004216|clc|adc {Size}|sta {RowEnd}|bra {topReady}");
        Code($"{topNegative}:|stz {Top}|stz {Row}|lda {Size}|sta {RowEnd}|{topReady}:");
        Code($"lda {last}|cmp {Row}"); Require("bcs", travel);

        Code($"lda.l {Field(fields,"imported")}|bne {romGrid}");
        // RAM grid: byte[,] cells after an 8-byte header, one row after the other.
        Code($"lda.l {Field(fields,"cells")}"); Require("bne", slow);
        Code($"sta {cell}|lda {columns}|sta $0012|lda {Row}|sta $0010");
        MultiplyDimensions();
        Code($"clc|adc {Col}|clc|adc {cell}|sta {cell}");
        Code($"{ramLoop}:|ldx {cell}|sep #$20|lda.l $7e0008,x|rep #$20|and #$00ff|bne {far1}|jmp {next}|{far1}:|jmp {value}");

        // LDtk grid in ROM: a banked pointer per row, byte or word cells.
        Code($"{romGrid}:|tax|lda.l {Field(layer,"directory")}|sta $1c|lda.l {Field(layer,"directory",2)}|sta $1e");
        Code($"lda.l {Field(layer,"stride")}|sta {cell}");
        Code($"{loop}:|lda {Row}|asl|asl|tay|lda [$1c],y|sta $10|iny|iny|lda [$1c],y|sta $12");
        Code($"ldy {Col}|lda {cell}|cmp #$0001|beq {byteCell}|tya|asl|tay|lda [$10],y|bra {small}");
        Code($"{byteCell}:|sep #$20|lda [$10],y|rep #$20|and #$00ff|{small}:|bne {far2}|jmp {next}|{far2}:");

        // A nonzero cell: floor height from its profile, or a full cell past the table.
        Code($"{value}:|dec|cmp #$0100|bcc {indexed}");
        Code($"lda {profiles}|cmp #$0101"); Require("bcc", slow);
        Code($"lda {Size}|bra {floorReady}");
        Code($"{indexed}:|sep #$20|sta.l $004202|lda {Size}|sta.l $004203|rep #$20|nop|nop|nop|nop");
        Code($"lda.l $004216|clc|adc {Column}|cmp {profiles}|bcc {inTable}|lda {Size}|bra {floorReady}");
        Code($"{inTable}:|clc|adc {heights}|tax|lda.l $7e0004,x|and #$00ff|bne {far3}|jmp {next}|{far3}:");
        Code($"cmp {Size}|bcc {floorReady}|lda {Size}|{floorReady}:");
        // Surface of the floor: must lie between the top of the search and its bottom.
        Code($"eor #$ffff|sec|adc {RowEnd}|cmp {Top}|bcs {far4}|jmp {next}|{far4}:|cmp {Bottom}|beq {positive}|bcc {far5}|jmp {next}|{far5}:|{positive}:");
        Code($"sec|sbc {Feet}|sta $00|lda #$0000|sbc #$0000|sta $02");
        Code($"ldx {receiver}|lda #$0001|sta.l {Field(fields,"landed")}|lda #$0000|sta.l {Field(fields,"landed",2)}|rts");

        // Next row, until the last one.
        Code($"{next}:|lda {Row}|cmp {last}|bcc {far6}|jmp {travel}|{far6}:|inc {Row}|lda {RowEnd}|clc|adc {Size}|sta {RowEnd}");
        // The receiver is no longer in X here.
        Code($"ldx {receiver}|lda.l {Field(fields,"imported")}|beq {ramNext}|jmp {loop}|{ramNext}:");
        Code($"lda {cell}|clc|adc {columns}|sta {cell}|jmp {ramLoop}");

        Code($"{travel}:|lda {Arg(5)}|sta $00|lda {Arg(5,2)}|sta $02|rts|{slow}:");
    }
}
