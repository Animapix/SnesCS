// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    static string PathField(FieldInfo[] layout, string name, int extra = 0)
    {
        int index = Array.FindIndex(layout, f => f.Name == name);
        if (index < 0) throw new InvalidOperationException($"Missing path field: {name}");
        return $"${0x7e0000 + 4 * index + extra:x6},x";
    }

    // Power-of-two cells are common in both authored and writable maps. Avoid
    // multiplying count by size or doing a signed Int32 divide for each endpoint.
    void EmitSegmentCell(MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        int size = 4 * Array.FindIndex(fields, field => field.Name == "size");
        if (size < 0) return;
        string pixel = Hex(frame.Base + 4), count = Hex(frame.Base + 8);
        string slow = Fresh(), clip = Fresh(), done = Fresh(), shift = Fresh();
        Code($"lda {Hex(frame.Base+6)}"); Require("beq", slow);
        Code($"ldx {Hex(frame.Base)}|lda.l ${0x7e0000+size+2:x6},x"); Require("beq", slow);
        Code($"lda.l ${0x7e0000+size:x6},x"); Require("bne", slow);
        Code("sta $08|dec|and $08"); Require("beq", slow);
        Code($"lda {pixel}|{shift}:|lsr $08|beq {done}|lsr|bra {shift}|{done}:");
        Code($"ldx {Hex(frame.Base+10)}|bne {clip}|cmp {count}|bcc {clip}|lda {count}|{clip}:|sta $00|stz $02|rts|{slow}:");
    }

    // CellValue is private: its callers have already clipped row and column.
    // The full-coordinate path also benefits from this read at map boundaries.
    void EmitPathCellValue(MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        var layer = Fields(fields.Single(f => f.Name == "imported").FieldType);
        string romGrid = Fresh(), wide = Fresh(), done = Fresh();
        string row = Hex(frame.Base+4), col = Hex(frame.Base+8);
        Code($"ldx {Hex(frame.Base)}|lda.l {PathField(fields,"imported")}|bne {romGrid}");
        Code($"lda.l {PathField(fields,"columns")}|sta $12|lda {row}|sta $10");
        MultiplyDimensions();
        Code($"clc|adc {col}|clc|adc.l {PathField(fields,"cells")}|tax|sep #$20|lda.l $7e0008,x|rep #$20|and #$00ff|bra {done}");
        Code($"{romGrid}:|tax|lda.l {PathField(layer,"directory")}|sta $1c|lda.l {PathField(layer,"directory",2)}|sta $1e");
        Code($"lda {row}|asl|asl|tay|lda [$1c],y|sta $18|iny|iny|lda [$1c],y|sta $1a");
        Code($"ldy {col}|lda.l {PathField(layer,"stride")}|cmp #$0001|bne {wide}|sep #$20|lda [$18],y|rep #$20|and #$00ff|bra {done}");
        Code($"{wide}:|tya|asl|tay|lda [$18],y|{done}:|sta $00|stz $02|rts");
    }

    // Build the boundary traversal in 16-bit registers when both endpoints
    // are inside an ordinary pixel grid. The original signed Int32 arguments
    // remain untouched for exterior points and larger crossing products.
    void EmitShortPath(MethodBase method, Frame frame)
    {
        var grid = method.DeclaringType!;
        var walker = grid.GetMethod("WalkCells", BindingFlags.NonPublic | BindingFlags.Instance);
        if (walker == null || walker.GetParameters().Length != 9) return;
        var traversal = Register(walker);
        calls[method].Add(walker);
        string Arg(int i, int extra = 0) => Hex(frame.Base + i * 4 + extra);
        string W(int i) => Hex(traversal.Base + i * 4);
        var fields = Fields(grid);
        string Field(string name, int extra = 0) =>
            PathField(fields, name, extra);
        string slow = Fresh(), cells16 = Fresh(), cells8 = Fresh(), converted = Fresh();
        string axis = Fresh(), diagonal = Fresh(), go = Fresh();
        Code($"ldx {Arg(0)}|stx {W(0)}|lda {Arg(1,2)}|ora {Arg(2,2)}|ora {Arg(3,2)}|ora {Arg(4,2)}|ora.l {Field("size",2)}");
        Require("beq", slow);
        Code($"lda {Arg(1)}|ora {Arg(2)}|ora {Arg(3)}|ora {Arg(4)}"); Require("bpl", slow);
        Code($"lda.l {Field("size")}|sta $16|cmp #$0010|beq {cells16}|cmp #$0008|beq {cells8}");
        Code($"jmp {slow}"); // Other cell sizes use the generic setup.
        Code($"{cells16}:");
        Convert(4);
        Code($"bra {converted}|{cells8}:");
        Convert(3);
        Code($"{converted}:");
        for (int i = 1; i <= 4; i++)
        {
            Code($"lda {W(i)}|cmp.l {Field(i % 2 == 1 ? "columns" : "rows")}"); Require("bcc", slow);
        }

        string several = Fresh();
        Code($"lda {W(2)}|cmp {W(4)}"); Require("beq", several);
        EmitPathRowScan(fields, W(2), W(1), W(3));
        Code($"{several}:");

        // Absolute pixel deltas, signed unit steps and distances to first faces.
        Axis(1, 3, 5, "$08", "$0c");
        Axis(2, 4, 6, "$0a", "$0e");
        Code($"lda {W(1)}|cmp {W(3)}"); Require("bne", axis);
        Code("lda $08|cmp $0a"); Require("bne", diagonal);
        // Each product is at most 32767, so the signed error always fits.
        foreach (var (delta, argument) in new[] { ("$0a", 8), ("$08", 9) })
        {
            string times8 = Fresh();
            Code($"lda {delta}|ldy $16|cpy #$0010|bne {times8}|cmp #$0800"); Require("bcc", slow);
            Code($"asl|{times8}:|cmp #$1000"); Require("bcc", slow);
            Code($"asl|asl|asl|sta {W(argument)}");
        }
        Code("lda $0c|sta $10|lda $0a|sta $12");
        MultiplyDimensions();
        Code($"sta {W(7)}|lda $0e|sta $10|lda $08|sta $12");
        MultiplyDimensions();
        Code($"sta $10|lda {W(7)}|sec|sbc $10|sta {W(7)}|bra {go}");
        Code($"{diagonal}:|lda $0c|sec|sbc $0e|sta {W(7)}|lda $16|sta {W(8)}|sta {W(9)}|bra {go}");
        Code($"{axis}:|stz {W(7)}|stz {W(8)}|stz {W(9)}|{go}:|jsr {Name(walker)}|rts|{slow}:");

        void Convert(int shifts)
        {
            for (int i = 1; i <= 4; i++)
            {
                Code($"lda {Arg(i)}");
                for (int bit = 0; bit < shifts; bit++) Code("lsr");
                Code($"sta {W(i)}");
            }
        }

        void Axis(int start, int end, int sign, string delta, string next)
        {
            string positive = Fresh(), ready = Fresh();
            Code($"lda {Arg(end)}|sec|sbc {Arg(start)}|bcs {positive}|eor #$ffff|inc|sta {delta}");
            Code($"lda #$ffff|sta {W(sign)}|lda $16|dec|and {Arg(start)}|bra {ready}");
            Code($"{positive}:|sta {delta}|lda #$0001|sta {W(sign)}|lda $16|dec|and {Arg(start)}");
            Code($"eor #$ffff|inc|clc|adc $16|{ready}:|sta {next}");
        }
    }

    // A horizontal or shallow shot that stays within one row is just an
    // inclusive scan of consecutive bytes or words, in firing order.
    void EmitPathRowScan(FieldInfo[] fields, string row, string start, string end)
    {
        var layer = Fields(fields.Single(f => f.Name == "imported").FieldType);
        string rom = Fresh(), bytes = Fresh(), hit = Fresh(), clear = Fresh();
        Code($"lda.l {PathField(fields,"imported")}|bne {rom}");
        Code($"lda.l {PathField(fields,"columns")}|sta $12|lda {row}|sta $10");
        MultiplyDimensions();
        Code($"clc|adc.l {PathField(fields,"cells")}|clc|adc #$0008|sta $18|lda #$007e|sta $1a|bra {bytes}");
        Code($"{rom}:|tax|lda.l {PathField(layer,"directory")}|sta $1c|lda.l {PathField(layer,"directory",2)}|sta $1e");
        Code($"lda {row}|asl|asl|tay|lda [$1c],y|sta $18|iny|iny|lda [$1c],y|sta $1a");
        Code($"lda.l {PathField(layer,"stride")}|cmp #$0001|beq {bytes}");
        Scan(true);
        Code($"{bytes}:");
        Scan(false);
        Code($"{hit}:|lda #$0001|sta $00|stz $02|rts|{clear}:|stz $00|stz $02|rts");

        void Scan(bool wide)
        {
            string left = Fresh(), right = Fresh();
            Code($"lda {start}");
            if (wide) Code("asl");
            Code($"tay|lda {end}|sec|sbc {start}|bcc {left}|tax");
            Loop(right, wide ? "iny|iny" : "iny");
            Code($"{left}:|eor #$ffff|inc|tax");
            Loop(Fresh(), wide ? "dey|dey" : "dey");

            void Loop(string label, string advance)
            {
                Code($"{label}:");
                Code(wide ? "lda [$18],y" : "sep #$20|lda [$18],y|rep #$20|and #$00ff");
                Require("beq", hit);
                Code("cpx #$0000"); Require("bne", clear);
                Code($"{advance}|dex|bra {label}");
            }
        }
    }

    void EmitPathTraversal(MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        var layer = Fields(fields.Single(f => f.Name == "imported").FieldType);
        string Arg(int i) => Hex(frame.Base + i * 4);
        string hit = Fresh(), clear = Fresh(), romGrid = Fresh(), east = Fresh(), down = Fresh(), south = Fresh();
        string clipped = Fresh(), interior = Fresh();
        // Remember whether the destination is inside. A path entering the map
        // can switch to the unchecked traversal as soon as its cursor is inside.
        Code($"ldx {Arg(0)}|stz $16|lda {Arg(3)}|cmp.l {PathField(fields,"columns")}"); Require("bcc", clipped);
        Code($"lda {Arg(4)}|cmp.l {PathField(fields,"rows")}"); Require("bcc", clipped);
        Code($"inc $16|lda {Arg(1)}|cmp.l {PathField(fields,"columns")}"); Require("bcc", clipped);
        Code($"lda {Arg(2)}|cmp.l {PathField(fields,"rows")}"); Require("bcc", clipped);
        Code($"{interior}:");
        // $08/$0a are the remaining X/Y crossings. $0e tracks the signed
        // difference between the next two boundary times; zero advances both.
        Code($"lda {Arg(3)}|sec|sbc {Arg(1)}|bcs {east}|eor #$ffff|inc|{east}:|sta $08");
        Code($"lda {Arg(4)}|sec|sbc {Arg(2)}|bcs {down}|eor #$ffff|inc|{down}:|sta $0a");
        Code($"lda {Arg(7)}|sta $0e|ldx {Arg(0)}|lda.l {PathField(fields,"imported")}");
        Require("beq", romGrid);
        string linear = Fresh(), differentBanks = Fresh(), storageReady = Fresh(), startReady = Fresh();
        // PackRows writes consecutive rows without gaps within one bank. When
        // both ends share a bank, a ROM path can use the same cursor as WRAM.
        Code($"lda.l {PathField(fields,"columns")}|sta $12|sta $0c|lda {Arg(2)}|sta $10");
        MultiplyDimensions();
        Code($"clc|adc.l {PathField(fields,"cells")}|clc|adc #$0008|sta $18");
        Code($"lda #$007e|sta $1a|lda #$0001|bra {storageReady}");

        Code($"{romGrid}:|lda.l {PathField(fields,"columns")}|sta $0c|lda.l {PathField(fields,"imported")}|tax");
        Code($"lda.l {PathField(layer,"directory")}|sta $1c|lda.l {PathField(layer,"directory",2)}|sta $1e");
        Code($"lda {Arg(2)}|asl|asl|sta $12|tay|lda [$1c],y|sta $18|iny|iny|lda [$1c],y|sta $1a");
        Code($"lda {Arg(4)}|asl|asl|inc|inc|tay|lda [$1c],y|cmp $1a"); Require("beq", differentBanks);
        Code($"lda.l {PathField(layer,"stride")}|{storageReady}:|ldx {Arg(1)}|cmp #$0001|beq {startReady}");
        Code($"asl $0c|txa|asl|tax|lda #$0002|{startReady}:|sta $14|txa|clc|adc $18|tay|stz $18");
        Code($"lda {Arg(6)}|bpl {south}|lda $0c|eor #$ffff|inc|sta $0c|{south}:");
        Code($"lda $14|ldx {Arg(5)}|bpl {linear}|eor #$ffff|inc|{linear}:|sta $10");
        const string stepCol = "tya|clc|adc $10|tay";
        const string stepRow = "tya|clc|adc $0c|tay";
        const string readByte = "sep #$20|lda [$18],y|rep #$20|and #$00ff";
        string wide = Fresh();
        Code("lda $14|cmp #$0001"); Require("beq", wide);
        Walk(readByte, stepCol, stepRow, linearRows: true);
        Code($"{wide}:");
        Walk("lda [$18],y", stepCol, stepRow, linearRows: true);

        // Across banks, retain the column offset and reload the row address
        // from the directory only when the segment actually changes row.
        Code($"{differentBanks}:|lda {Arg(6)}|asl|asl|sta $0c");
        const string nextRow = "sty $14|lda $12|clc|adc $0c|sta $12|tay|lda [$1c],y|sta $18|iny|iny|lda [$1c],y|sta $1a|ldy $14";
        string wideBanked = Fresh();
        Code($"lda.l {PathField(layer,"stride")}|cmp #$0001"); Require("beq", wideBanked);
        Code($"ldy {Arg(1)}|lda {Arg(5)}|sta $10");
        Walk(readByte, stepCol, nextRow);
        Code($"{wideBanked}:|lda {Arg(1)}|asl|tay|lda {Arg(5)}|asl|sta $10");
        Walk("lda [$18],y", stepCol, nextRow);

        Code($"{hit}:|lda #$0001|sta $00|stz $02|rts|{clear}:|stz $00|stz $02|rts");

        // A start or end just outside the map keeps the exact crossing phase.
        // Do not round endpoints onto the map, which changes corner contacts.
        // Use the frame for the live cursor: cell reads can clobber direct page.
        var reader = method.DeclaringType!.GetMethod("CellValue", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var cell = Register(reader);
        calls[method].Add(reader);
        string skip = Fresh(), clipX = Fresh(), clipY = Fresh(), clipBoth = Fresh(), clipTest = Fresh();
        // Arg(7)'s upper word is unused by this native 16-bit walk.
        string endInside = Hex(frame.Base + 4*7 + 2);
        Code($"{clipped}:|lda $16|sta {endInside}|lda {Arg(0)}|sta {Hex(cell.Base)}");
        Code($"{clipTest}:|ldx {Arg(0)}|lda {Arg(1)}|cmp.l {PathField(fields,"columns")}|bcs {skip}|sta {Hex(cell.Base+8)}");
        Code($"lda {Arg(2)}|cmp.l {PathField(fields,"rows")}|bcs {skip}|sta {Hex(cell.Base+4)}|lda {endInside}"); Require("beq", interior);
        Code($"jsr {Name(reader)}|lda $00");
        Require("beq", hit);
        Code($"{skip}:|lda {Arg(1)}|cmp {Arg(3)}|bne {clipX}_test|lda {Arg(2)}|cmp {Arg(4)}"); Require("bne", clear);
        Code($"bra {clipY}|{clipX}_test:|lda {Arg(2)}|cmp {Arg(4)}|beq {clipX}|lda {Arg(7)}|beq {clipBoth}|bmi {clipX}|bra {clipY}");
        string advanceCol = $"lda {Arg(1)}|clc|adc {Arg(5)}|sta {Arg(1)}|lda {Arg(7)}|clc|adc {Arg(8)}|sta {Arg(7)}";
        Code($"{clipBoth}:|{advanceCol}|{clipY}:|lda {Arg(2)}|clc|adc {Arg(6)}|sta {Arg(2)}");
        Code($"lda {Arg(7)}|sec|sbc {Arg(9)}|sta {Arg(7)}|jmp {clipTest}|{clipX}:|{advanceCol}|jmp {clipTest}");

        void Walk(string read, string stepCol, string stepRow, bool linearRows = false)
        {
            string loop = Fresh(), horizontal = Fresh(), vertical = Fresh(), both = Fresh();
            string tailX = Fresh(), tailY = Fresh(), test = Fresh();
            Code($"lda $08"); Require("bne", tailY);
            Code($"lda $0a"); Require("bne", tailX);

            // With equal X/Y slopes and equal crossing counts, every pair of
            // steps visits the same two relative cells (or just the diagonal at
            // an exact corner). There is no need to evaluate the error per cell.
            if (linearRows)
            {
                string positive = Fresh(), xFirst = Fresh(), yFirst = Fresh(), corner = Fresh();
                Code("cmp $08"); Require("beq", loop);
                Code($"lda {Arg(8)}|cmp {Arg(9)}"); Require("beq", loop);
                Code($"ldx $08|lda $0e|beq {corner}|bpl {positive}");
                Code($"eor #$ffff|inc|cmp {Arg(8)}|bcc {xFirst}|jmp {loop}");
                Code($"{positive}:|cmp {Arg(8)}|bcc {yFirst}|jmp {loop}");
                // Keep the distance test next to the read. The end cell is always included.
                RepeatPair(corner, "", "");
                RepeatPair(xFirst, stepCol, stepRow);
                RepeatPair(yFirst, stepRow, stepCol);

                void RepeatPair(string entry, string first, string second)
                {
                    Code($"{entry}:|{read}"); Require("beq", hit);
                    if (first.Length == 0) Code("tya|clc|adc $10|clc|adc $0c|tay");
                    else
                    {
                        Code($"{first}|{read}"); Require("beq", hit);
                        Code(second);
                    }
                    Code($"dex|bne {entry}|{read}"); Require("beq", hit);
                    Code($"jmp {clear}");
                }
            }

            Code($"{loop}:|{read}"); Require("beq", hit);
            Code($"lda $0e|beq {both}|bmi {horizontal}|bra {vertical}");
            Code($"{both}:|{stepCol}|dec $08|lda $0e|clc|adc {Arg(8)}|sta $0e");
            Code($"{vertical}:|{stepRow}|dec $0a|beq {tailX}|lda $08|beq {tailY}|lda $0e|sec|sbc {Arg(9)}|sta $0e|bra {loop}");
            Code($"{horizontal}:|{stepCol}|dec $08|beq {tailY}|lda $0e|clc|adc {Arg(8)}|sta $0e|bra {loop}");
            Code($"{tailX}:|ldx $08|{test}:|{read}"); Require("beq", hit);
            Code($"cpx #$0000"); Require("bne", clear);
            Code($"{stepCol}|dex|bra {test}");
            string yLoop = Fresh();
            Code($"{tailY}:|ldx $0a|{yLoop}:|{read}"); Require("beq", hit);
            Code($"cpx #$0000"); Require("bne", clear);
            Code($"{stepRow}|dex|bra {yLoop}");
        }
    }
}
