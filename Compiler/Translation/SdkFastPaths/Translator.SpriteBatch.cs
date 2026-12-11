// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // SpriteBatch: the commands live in a ushort array, eight words per command (see SDK/Sprites/SpriteBatch.cs).
    // The methods below only edit one command; Native/sprite-batch.asm applies them all.
    // The receiver is at f.Base and the Int32 arguments follow, four bytes each.
    bool EmitSpriteBatch(MethodBase m, Frame f)
    {
        var fields = Fields(m.DeclaringType!);
        string Field(string name)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new NotSupportedException($"SpriteBatch has no field {name}.");
            return "$" + (0x7e0000 + 4 * index).ToString("x6") + ",x";
        }
        string Arg(int i, int extra = 0) => Hex(f.Base + 4 * i + extra);
        var types = m.GetParameters().Select(p => p.ParameterType).ToArray();
        bool Ints(int n) => types.Length == n && types.All(t => t == typeof(int));
        // Element word k of the command whose address is in X.
        string Word(int k) => "$" + (0x7e0004 + 2 * k).ToString("x6") + ",x";

        // Ignores negative or too large indexes, then points X at the command.
        void Command(string done)
        {
            Code($"lda {Arg(1, 2)}");
            Require("beq", done);
            Code($"ldx {Arg(0)}");
            Require("bne");
            Code($"lda {Arg(1)}|cmp.l {Field("count")}");
            Require("bcc", done);
            Code($"asl|asl|asl|asl|clc|adc.l {Field("commands")}|tax");
        }

        if (m.Name == "Write" && types.Length == 9 && types.Take(6).All(t => t == typeof(int)) &&
            types.Skip(6).All(t => t == typeof(bool)))
        {
            string done = Fresh(), small = Fresh(), sized = Fresh();
            Command(done);
            Code($"lda.l {Word(7)}|sta.l {Word(0)}|lda {Arg(2)}|sta.l {Word(1)}|lda {Arg(3)}|sta.l {Word(2)}");
            // OAM byte 3 as Ppu.SetSprite packs it: vhoopppN.
            Code($"lda {Arg(5)}|and #$0007|asl|sta $00|lda {Arg(6)}|and #$0003|asl|asl|asl|asl|tsb $00");
            Code($"lda {Arg(4, 1)}|and #$0001|tsb $00");
            for (int flip = 0; flip < 2; flip++)
            {
                string skip = Fresh();
                Code($"lda {Arg(7 + flip)}|and #$00ff|beq {skip}|lda #{Hex(0x40 << flip)}|tsb $00|{skip}:");
            }
            Code($"lda $00|xba|sep #$20|lda {Arg(4)}|rep #$20|sta.l {Word(3)}");
            // Size bit in the high table, next to the x bit of the slot.
            Code($"lda.l {Word(6)}|and #$00ff|sta $02|lda.l {Word(5)}|and #$00ff|sta.l {Word(5)}");
            Code($"lda {Arg(9)}|and #$00ff|beq {small}");
            Code($"lda $02|asl|xba|ora.l {Word(5)}|sta.l {Word(5)}|lda $02|ora #$0100|bra {sized}");
            Code($"{small}:|lda $02|{sized}:|sta.l {Word(6)}|{done}:|rts");
            return true;
        }
        // Commands index to index + count - 1 that exist: X points at the first one and $02 holds how many.
        void Range(int countArg, string done)
        {
            string all = Fresh(), counted = Fresh();
            Code($"lda {Arg(countArg, 2)}|bmi {done}|sta $06|lda {Arg(1, 2)}");
            Require("beq", done);
            Code($"ldx {Arg(0)}");
            Require("bne");
            Code($"lda {Arg(1)}|sta $00|lda.l {Field("count")}|sec|sbc $00");
            Require("bne", done);
            Require("bcs", done);
            Code($"sta $02|lda $06|bne {all}|lda {Arg(countArg)}");
            Require("bne", done);
            Code($"cmp $02|bcs {all}|sta $02|{all}:");
            Code($"lda $00|asl|asl|asl|asl|clc|adc.l {Field("commands")}|tax");
        }
        if (m.Name == "SetPalette" && Ints(3))
        {
            string done = Fresh(), loop = Fresh();
            Range(3, done);
            Code($"lda {Arg(2)}|and #$0007|asl|xba|sta $00");
            Code($"{loop}:|lda.l {Word(3)}|and #$f1ff|ora $00|sta.l {Word(3)}|txa|clc|adc #$0010|tax|dec $02|bne {loop}|{done}:|rts");
            return true;
        }
        if (m.Name is "Hide" or "Clear" && Ints(2))
        {
            string done = Fresh(), loop = Fresh();
            Range(2, done);
            Code($"{loop}:|" + (m.Name == "Hide" ? $"lda.l {Word(7)}|ora #$8000" : "lda #$ffff"));
            Code($"sta.l {Word(0)}|txa|clc|adc #$0010|tax|dec $02|bne {loop}|{done}:|rts");
            return true;
        }
        if (m.Name == "Apply" && (types.Length == 0 || Ints(2)))
        {
            // The size pair decides which sprites are entirely off screen.
            var ppu = m.DeclaringType!.Assembly.GetType("SuperNes.Ppu")!;
            var sizes = ppu.GetField("CurrentSpriteSizes", BindingFlags.Static | BindingFlags.NonPublic)!;
            InitializeType(ppu, m);
            Code($"ldx {Arg(0)}");
            Require("bne");
            Code($"lda.l {Field("commands")}|clc|adc #$0004|sta $00|lda.l {Field("count")}|asl|asl|asl|asl|clc|adc $00|sta $0c");
            Code($"lda {Hex(StaticAddress(sizes))}|sta $02|ldx #{Hex(f.Base)}");
            Code(types.Length == 0 ? "jsr sprite_batch_screen|rts" : "jsr sprite_batch_apply|rts");
            return true;
        }
        return false;
    }
}
