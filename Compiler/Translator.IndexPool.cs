// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    bool UsesNativeIndexPool(MethodBase method)
    {
        if (method.DeclaringType?.FullName != "SuperNes.IndexPool" || method.IsStatic ||
            method.DeclaringType.TypeInitializer != null || method is not MethodInfo info) return false;
        bool signature = method.Name switch
        {
            "Acquire" => info.ReturnType == typeof(int) && method.GetParameters().Length == 0,
            "Release" => info.ReturnType == typeof(void) &&
                method.GetParameters() is [{ ParameterType: var id }] && id == typeof(int),
            _ => false
        };
        if (!signature) return false;
        var fields = Fields(method.DeclaringType);
        return fields.Any(f => f.Name == "small" && f.FieldType == typeof(byte[])) &&
            fields.Any(f => f.Name == "large" && f.FieldType == typeof(ushort[])) &&
            fields.Any(f => f.Name == "head" && f.FieldType == typeof(int));
    }

    // A receiver held in a frame or static slot can go straight into X.
    // Fuse only side-effect-free operand loads in the same basic block.
    bool TryIndexPoolSlot(byte[] il, BinaryReader reader, HashSet<int> targets, MethodBase caller, int receiver)
    {
        int pos = (int)reader.BaseStream.Position;
        string low = "", high = "";
        bool hasId = il[pos] != 0x6f;
        if (hasId && !SimpleSource(il, ref pos, frames[caller], out low, out high)) return false;
        if (pos + 5 > il.Length || targets.Contains(pos) || il[pos] != 0x6f) return false;
        var target = caller.Module.ResolveMethod(BitConverter.ToInt32(il, pos + 1))!;
        if (!UsesNativeIndexPool(target) || hasId != (target.Name == "Release")) return false;
        Register(target);
        calls[caller].Add(target);
        Code($"ldx {Hex(receiver)}"); Require("bne");
        pos += 5;
        if (hasId)
        {
            string done = Fresh();
            Code($"lda {high}|bne {done}|ldy {low}|jsr {Name(target)}|{done}:");
        }
        else
        {
            Code($"jsr {Name(target)}");
            if (!targets.Contains(pos) && LocalStore(il, pos, frames[caller], out int dest, out int end))
            {
                Code($"sta {Hex(dest)}|stx {Hex(dest+2)}");
                pos = end;
            }
            else Code("phx|pha");
        }
        reader.BaseStream.Position = pos;
        return true;
    }

    // Register ABI: X is the checked receiver; Y is the validated word ID on
    // release. Acquire returns its signed Int32 in X:A. No static frame is used.
    void CallIndexPool(MethodBase method)
    {
        if (method.Name == "Acquire")
        {
            Reference();
            Code($"jsr {Name(method)}|phx|pha");
        }
        else
        {
            string done = Fresh();
            Code("ply|pla|sta $0c");
            Reference();
            Code($"lda $0c|bne {done}|jsr {Name(method)}|{done}:");
        }
    }

    void EmitIndexPool(MethodBase method)
    {
        var fields = Fields(method.DeclaringType!);
        string Field(string name) => $"${0x7e0000 + 4 * Array.FindIndex(fields, f => f.Name == name):x6},x";
        bool acquire = method.Name == "Acquire";
        string wide = Fresh(), unavailable = Fresh();
        Code("stx $08");
        if (acquire) Code($"lda.l {Field("head")}|tay");
        Code($"lda.l {Field("small")}|beq {wide}|tax");
        Slot(false);
        Code($"{wide}:|lda.l {Field("large")}|tax");
        Slot(true);
        Code(acquire ? $"{unavailable}:|lda #$ffff|tax|rts" : $"{unavailable}:|rts");

        void Slot(bool word)
        {
            Code("tya|cmp.l $7e0000,x"); Require("bcc", unavailable);
            if (word) Code("asl");
            Code("stx $0a|clc|adc $0a|tax");
            if (acquire)
            {
                if (!word) Code("sep #$20");
                Code("lda.l $7e0004,x|inc|sta $0a|lda #" + (word ? "$ffff" : "$ff") + "|sta.l $7e0004,x");
                if (!word) Code("rep #$20");
                Code("tya|clc|adc $0a");
                if (!word) Code("and #$00ff");
                Code($"ldx $08|sta.l {Field("head")}|tya|ldx #$0000|rts");
            }
            else
            {
                if (word) Code("lda.l $7e0004,x|cmp #$ffff");
                else Code("sep #$20|lda.l $7e0004,x|cmp #$ff|rep #$20");
                Require("beq", unavailable);
                Code($"stx $0a|ldx $08|lda.l {Field("head")}|sty $0c|clc|sbc $0c|ldx $0a");
                if (!word) Code("sep #$20");
                Code("sta.l $7e0004,x");
                if (!word) Code("rep #$20");
                Code($"ldx $08|tya|sta.l {Field("head")}|rts");
            }
        }
    }
}
