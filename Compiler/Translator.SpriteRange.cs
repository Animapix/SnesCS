// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // The arguments for TryDraw already match draw_sheet_frame's stack layout,
    // except that the image reference occupies the future slot argument.
    MethodBase rangeDrawMethod;
    bool UseRangeDrawStack(MethodBase method)
    {
        if (rangeDrawMethod == method) return true;
        var args = method.GetParameters();
        if (method.IsStatic || args.Length != 6 || args[0].ParameterType.FullName != "SuperNes.SpriteImage" ||
            method is not MethodInfo info || info.ReturnType != typeof(bool) ||
            !args.Skip(1).Select(p => p.ParameterType).SequenceEqual(
                new[] { typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool) })) return false;
        var range = Fields(method.DeclaringType!).Select(f => f.Name);
        var image = Fields(args[0].ParameterType).Select(f => f.Name);
        if (new[] { "first", "used", "capacity" }.Except(range).Any() ||
            new[] { "tiles", "Size", "firstTileAttributes", "large" }.Except(image).Any()) return false;
        rangeDrawMethod = method;
        return true;
    }

    void EmitSpriteRangeDraw(MethodBase method)
    {
        var range = Fields(method.DeclaringType!);
        var image = Fields(method.GetParameters()[0].ParameterType);
        string Field(FieldInfo[] fields, string name) =>
            "$" + (0x7e0000 + 4 * Array.FindIndex(fields, field => field.Name == name)).ToString("x6") + ",x";
        // Call() leaves the seven Int32 values on the stack. Only the return address
        // differs between JSR (single bank) and JSL (multi-bank).
        int returnBytes = parent.MultiBanque ? 3 : 2;
        string Arg(int i, int extra = 0) => "$" + (returnBytes + 1 + (6 - i) * 4 + extra).ToString("x2") + ",s";
        string miss = Fresh();
        Code($"lda {Arg(0)}|tax"); Require("bne");
        Code($"lda.l {Field(range,"used")}|cmp.l {Field(range,"capacity")}"); Require("bcc", miss);
        // Compare both Int32 words. Only high word $ffff can straddle the left or top edge.
        void Upper(int i, int limit)
        {
            string negative = Fresh();
            Code($"lda {Arg(i, 2)}|bmi {negative}"); Require("beq", miss);
            Code($"lda {Arg(i)}|cmp #{Hex(limit)}"); Require("bcc", miss);
            rom.Label(negative);
        }
        void Lower(int i)
        {
            string inside = Fresh();
            Code($"lda {Arg(i, 2)}|beq {inside}|cmp #$ffff"); Require("beq", miss);
            Code($"lda {Arg(i)}|clc|adc.l {Field(image,"Size")}"); Require("bcs", miss); Require("bne", miss);
            rom.Label(inside);
        }
        Upper(2, 256);
        Upper(3, 224);
        Code($"lda {Arg(1)}|tax"); Require("bne");
        Lower(2);
        Lower(3);
        // Validate the frame before consuming a slot; the existing native writer handles the flips.
        Code($"lda {Arg(4, 2)}"); Require("beq", miss);
        Code($"lda.l {Field(image,"tiles")}|sta $0c|tay|lda.l {Field(image,"firstTileAttributes")}|sta $08|lda.l {Field(image,"large")}|sta $0a");
        Code($"tyx|lda {Arg(4)}|cmp.l $7e0000,x"); Require("bcc", miss);
        Code($"lda {Arg(0)}|tax|lda.l {Field(range,"used")}|inc|sta.l {Field(range,"used")}|dec|clc|adc.l {Field(range,"first")}|sta {Arg(1)}");
        Code($"tsc|clc|adc #{Hex(returnBytes)}|tax|jsr draw_sheet_frame|ldy #$0001|rts|{miss}:|ldy #$0000|rts");
    }

    // Handle a directly loaded receiver without pushing and spilling its pointer.
    // EndFrame still uses the normal hide loop when last frame claimed more slots.
    bool TryRangeBoundary(byte[] il, BinaryReader r, MethodBase caller, int address)
    {
        int pos = (int)r.BaseStream.Position;
        var target = caller.Module.ResolveMethod(BitConverter.ToInt32(il, pos + 1))!;
        if (target.DeclaringType?.FullName != "SuperNes.SpriteRange" || target.IsStatic ||
            target.Name is not ("BeginFrame" or "EndFrame") || target.GetParameters().Length != 0) return false;
        var fields = Fields(target.DeclaringType);
        int Offset(string name) => 4 * Array.FindIndex(fields, field => field.Name == name);
        int used = Offset("used"), previous = Offset("previous");
        if (used < 0 || previous < 0) return false;
        Code($"ldx {Hex(address)}"); Require("bne");
        if (target.Name == "BeginFrame")
        {
            Code($"lda #$0000|sta.l ${0x7e0000 + used:x6},x|sta.l ${0x7e0002 + used:x6},x");
        }
        else
        {
            string done = Fresh();
            Code($"lda.l ${0x7e0000 + used:x6},x|cmp.l ${0x7e0000 + previous:x6},x|beq {done}");
            var frame = Register(target);
            calls[caller].Add(target);
            Code($"stx {Hex(frame.Base)}|stz {Hex(frame.Base+2)}|jsr {Name(target)}|{done}:");
        }
        r.BaseStream.Position += 5;
        return true;
    }

    bool EmitSpriteRangeEnd(MethodBase m, Frame f)
    {
        var fields = Fields(m.DeclaringType!);
        int first = Array.FindIndex(fields, field => field.Name == "first");
        int used = Array.FindIndex(fields, field => field.Name == "used");
        int previous = Array.FindIndex(fields, field => field.Name == "previous");
        if (first < 0 || used < 0 || previous < 0) return false;
        string Field(int i) => "$" + (0x7e0000 + i * 4).ToString("x6") + ",x";
        string done = Fresh(), hide = Fresh();
        Code($"ldx {Hex(f.Base)}"); Require("bne");
        Code($"lda.l {Field(previous)}|tay|lda.l {Field(used)}|sta.l {Field(previous)}|sty $10|cmp $10|bcs {done}");
        // hide_sprite clobbers X/Y. Keep the two absolute slot numbers in scratch words.
        Code($"clc|adc.l {Field(first)}|sta $12|tya|clc|adc.l {Field(first)}|sta $10");
        Code($"{hide}:|lda $12|jsr hide_sprite|inc $12|lda $12|cmp $10|bcc {hide}|{done}:|rts");
        return true;
    }
}
