// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // At a literal call site the mask and rejection threshold are ROM constants.
    static int ReadRandomBound(byte[] il, ref int pos)
    {
        int op = il[pos++];
        if (op == 0x1f) return (sbyte)il[pos++];
        if (op != 0x20) return op - 0x16;
        int value = BitConverter.ToInt32(il, pos);
        pos += 4;
        return value;
    }

    bool TryConstantRandom(byte[] il, BinaryReader reader, HashSet<int> targets, int operand, bool literal, MethodBase caller)
    {
        int pos = (int)reader.BaseStream.Position;
        int first = operand;
        if (!literal)
        {
            if (il[pos] is < 0x15 or > 0x20) return false;
            first = ReadRandomBound(il, ref pos);
            if (targets.Contains(pos)) return false;
        }
        int min = 0, max = first;
        bool pair = il[pos] is >= 0x15 and <= 0x20;
        if (pair)
        {
            min = first;
            max = ReadRandomBound(il, ref pos);
        }
        if (pos + 5 > il.Length || il[pos] is not (0x28 or 0x6f) || targets.Contains(pos)) return false;
        var method = caller.Module.ResolveMethod(BitConverter.ToInt32(il, pos + 1))!;
        if (method.DeclaringType?.FullName != "SuperNes.GameRandom" || method.Module.Assembly != assembly ||
            method.Name != "Next" || method.GetParameters().Length != (pair ? 2 : 1)) return false;
        if (min < 0 || max > 65536 || max <= min) return false;
        int width = max - min, mask = 1;
        var bits = method.DeclaringType.GetMethod(width <= 256 ? "NextByte" : "NextBits", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Register(bits);
        calls[caller].Add(bits);
        if (literal) Reference();
        else { Code($"ldx {Hex(operand)}"); Require("bne"); }
        while (mask < width) mask <<= 1;
        string retry = Fresh();
        Code($"{retry}:|jsr {Name(bits)}_from_x|and #{Hex(mask - 1)}");
        if (mask != width) Code($"cmp #{Hex(width)}|bcs {retry}");
        if (min != 0) Code($"clc|adc #{Hex(min)}");
        Code("pea $0000|pha");
        reader.BaseStream.Position = pos + 5;
        return true;
    }

    bool EmitGameRandom(MethodBase method, Frame frame)
    {
        var type = method.DeclaringType!;
        int state = Array.FindIndex(Fields(type), field => field.Name == "state");
        if (state < 0) return false;
        if (method.Name == "NextByte")
        {
            int pool = Array.FindIndex(Fields(type), field => field.Name == "bytePool");
            string Pool(int offset) => $"${0x7e0000 + pool * 4 + offset:x6},x";
            var bits = type.GetMethod("NextBits", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Register(bits);
            calls[method].Add(bits);
            string cached = Fresh(), finish = Fresh();
            // Compiled expressions use A directly. Only the ordinary method entry
            // needs to materialize the full Int32 result in the return slots.
            Code($"ldx {Hex(frame.Base)}|jsr {Name(method)}_from_x|sta $00|stz $02|rts");
            Code($"{Name(method)}_from_x:|lda.l {Pool(2)}|bne {cached}|lda.l {Pool(0)}|cmp #$0002|bcs {cached}");
            // Return byte 0 now and keep bytes 1..3 beneath the sentinel.
            Code($"jsr {Name(bits)}_from_x|tay|lda $01|sta.l {Pool(0)}|lda $02|xba|and #$00ff|ora #$0100|sta.l {Pool(2)}|bra {finish}");
            Code($"{cached}:|lda.l {Pool(0)}|tay|lda.l {Pool(1)}|sta.l {Pool(0)}|lda.l {Pool(2)}|xba|and #$00ff|sta.l {Pool(2)}");
            Code($"{finish}:|tya|and #$00ff|rts");
            return true;
        }
        if (method.Name == "NextBits")
        {
            string low = $"${0x7e0000 + state * 4:x6},x", high = $"${0x7e0002 + state * 4:x6},x";
            string advance = Fresh(), store = Fresh();
            Code($"ldx {Hex(frame.Base)}|{Name(method)}_from_x:|lda.l {high}|sta $02|bne {advance}|lda.l {low}|cmp #$0001|beq {store}_zero|bcs {advance}|lda #$0001|bra {advance}_low");
            Code($"{advance}:|lda.l {low}|{advance}_low:|sta $00|asl|rol $02|asl|rol $02|eor $00|sta $00|lda $02|eor.l {high}|sta $02");
            // x ^= x >>> 15: the carry transfers bit 15 of each original word.
            Code("lda $00|asl|lda $02|rol|eor $00|sta $00|lda #$0000|rol|eor $02|sta $02");
            // x ^= x << 17 only changes the upper word.
            Code($"lda $00|asl|eor $02|sta $02|lda $00|bra {store}|{store}_zero:|lda #$0000|sta $00|{store}:|sta.l {low}|lda $02|sta.l {high}|lda $00|rts");
            return true;
        }
        if (method.Name != "Next") return false;

        // Most gameplay bounds fit in a byte. Build their rejection mask in
        // one CPU word; other ranges use the full Int32 implementation.
        bool range = method.GetParameters().Length == 2;
        string max = Hex(frame.Base + (range ? 8 : 4)), min = Hex(frame.Base + 4);
        string fallback = Fresh(), retry = Fresh();
        Code($"lda {Hex(frame.Base + (range ? 10 : 6))}");
        if (range) Code($"ora {Hex(frame.Base + 6)}");
        Require("beq", fallback);
        Code($"lda {max}");
        if (range) { Code($"sec|sbc {min}"); Require("bcs", fallback); }
        Require("bne", fallback);
        Code("dec|cmp #$0100"); Require("bcc", fallback);
        // The byte generator preserves the threshold and mask in $10 and $12.
        Code("sta $10|lsr|ora $10|sta $12|lsr|lsr|ora $12|sta $12|lsr|lsr|lsr|lsr|ora $12|sta $12");
        var nextByte = type.GetMethod("NextByte", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Register(nextByte);
        calls[method].Add(nextByte);
        Code($"ldx {Hex(frame.Base)}|{retry}:|jsr {Name(nextByte)}_from_x|and $12|cmp $10|beq {retry}_ok|bcs {retry}|{retry}_ok:");
        if (range) Code($"clc|adc {min}");
        Code($"sta $00|stz $02|rts|{fallback}:");
        return false;
    }
}
