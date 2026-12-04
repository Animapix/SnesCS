// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    bool EmitCollisionGroup(MethodBase method, Frame frame)
    {
        int field = Array.FindIndex(Fields(method.DeclaringType!), f => f.Name == "bounds" && f.FieldType == typeof(int[,]));
        if (field < 0) return false;
        string Arg(int i, int offset = 0) => Hex(frame.Base + 4 * i + offset);
        string end = Fresh();
        bool find = method.Name == "Find";
        int id = find ? 5 : 1;

        // The rectangular array header holds its row count at +4 and data at +8.
        // Each row has four Int32s. X points to the header plus 16 * current ID.
        Code($"ldx {Arg(0)}|lda.l ${0x7e0000 + field * 4:x6},x|tax|stx $10");
        Code($"lda {Arg(id, 2)}"); Require("beq", end);
        Code($"lda.l $7e0004,x|sta $0a|lda {Arg(id)}|cmp $0a"); Require("bcc", end);
        Code("sta $08|asl|asl|asl|asl|clc|adc $10|tax");

        if (!find)
        {
            if (method.Name == "Set")
            {
                string empty = Fresh();
                for (int i = 4; i <= 5; i++)
                {
                    Code($"lda {Arg(i, 2)}|bmi {empty}|ora {Arg(i)}|beq {empty}");
                }
                for (int i = 0; i < 4; i++)
                {
                    Code($"lda {Arg(2 + i)}|sta.l ${0x7e0008 + i * 4:x6},x");
                    Code($"lda {Arg(2 + i, 2)}|sta.l ${0x7e000a + i * 4:x6},x");
                }
                Code($"rts|{empty}:");
            }
            Code($"lda #$0000|sta.l $7e0010,x|sta.l $7e0012,x|{end}:|rts");
            return true;
        }

        for (int i = 3; i <= 4; i++)
        {
            Code($"lda {Arg(i, 2)}"); Require("bpl", end);
            Code($"ora {Arg(i)}"); Require("bne", end);
        }
        string loop = Fresh(), next = Fresh();
        rom.Label(loop);
        Code("lda.l $7e0010,x|ora.l $7e0012,x"); Require("bne", next);
        EmitCollisionAxis(Arg(1), Arg(1, 2), Arg(3), Arg(3, 2), 0x7e0008, next);
        EmitCollisionAxis(Arg(2), Arg(2, 2), Arg(4), Arg(4, 2), 0x7e000c, next);
        Code($"lda $08|sta $00|stz $02|rts|{next}:|txa|clc|adc #$0010|tax|inc $08|lda $08|cmp $0a");
        Require("bcs", loop);
        Code($"{end}:|lda #$ffff|sta $00|sta $02|rts");
        return true;
    }

    // Compare the distance between origins with the extent of the earlier
    // rectangle. Widths are positive. Neither exclusive end needs to be formed.
    void EmitCollisionAxis(string origin, string originHigh, string size, string sizeHigh, int box, string miss)
    {
        string coord = $"${box:x6},x", coordHigh = $"${box + 2:x6},x";
        string extent = $"${box + 8:x6},x", extentHigh = $"${box + 10:x6},x";
        string wide = Fresh(), boxFirst = Fresh(), signed = Fresh(), queryFirst = Fresh(), hit = Fresh();
        // Equal high words cover typical screen and world positions. The distance fits one word.
        Code($"lda {originHigh}|cmp.l {coordHigh}|bne {wide}|lda {origin}|sec|sbc.l {coord}|bcs {boxFirst}");
        Code($"eor #$ffff|inc|ldy {sizeHigh}|bne {hit}|cmp {size}"); Require("bcc", miss);
        Code($"bra {hit}|{boxFirst}:|cmp.l {extent}|bcc {hit}|lda.l {extentHigh}"); Require("bne", miss);
        Code($"bra {hit}|{wide}:");

        // Subtract both words. N xor V gives the signed ordering, even at int.MinValue.
        Code($"lda {origin}|sec|sbc.l {coord}|sta $0c|lda {originHigh}|sbc.l {coordHigh}|sta $0e|bvc {signed}|eor #$8000|{signed}:|bmi {queryFirst}");
        Code($"lda $0e|cmp.l {extentHigh}|bcc {hit}"); Require("beq", miss);
        Code($"lda $0c|cmp.l {extent}"); Require("bcc", miss);
        Code($"bra {hit}|{queryFirst}:|lda #$0000|sec|sbc $0c|sta $0c|lda #$0000|sbc $0e|cmp {sizeHigh}|bcc {hit}");
        Require("beq", miss);
        Code($"lda $0c|cmp {size}"); Require("bcc", miss);
        rom.Label(hit);
    }
}
