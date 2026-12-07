// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // For a compact layout the visible anchor satisfies 1 <= x + right <= window
    // (or 1 <= x - left <= window when reflected). Check both Int32 words before
    // using the 16-bit span. Subtracting one also excludes the exact outer edge.
    void EmitAnchorWindow(string low, string high, string flip, bool? fixedFlip,
        FieldInfo[] fields, string near, string far, string window, string miss)
    {
        string Field(string name, int word = 0) =>
            "$" + (0x7e0000 + 4 * Array.FindIndex(fields, f => f.Name == name) + word).ToString("x6") + ",x";
        void Sum(bool mirrored)
        {
            string edge = mirrored ? near : far;
            string op = mirrored ? "sbc.l" : "adc.l";
            Code($"lda {low}|{(mirrored ? "sec" : "clc")}|{op} {Field(edge)}|tay|lda {high}|{op} {Field(edge,2)}");
        }
        if (fixedFlip.HasValue) Sum(fixedFlip.Value);
        else
        {
            string normal = Fresh(), compare = Fresh();
            Code($"lda {flip}|beq {normal}");
            Sum(true); Code($"bra {compare}|{normal}:");
            Sum(false); rom.Label(compare);
        }
        Require("beq", miss);
        Code($"tya|dec|cmp.l {Field(window)}"); Require("bcc", miss);
    }

    // Direct receiver and range, two local coordinates, four small constants.
    // These loads have no side effects; methods and other types' static fields
    // use normal IL emission. A rejected draw never needs a call frame.
    bool TryConstantMetaspriteDraw(byte[] il, BinaryReader r, HashSet<int> targets, int receiver, MethodBase caller)
    {
        int start = (int)r.BaseStream.Position, pos = start;
        if (pos >= il.Length || il[pos] != 0x7e) return false;
        if (pos + 5 > il.Length) return false;
        var rangeField = caller.Module.ResolveField(BitConverter.ToInt32(il,pos+1))!;
        if (rangeField.DeclaringType != caller.DeclaringType || rangeField.FieldType.FullName != "SuperNes.SpriteRange" ||
            rangeField.IsDefined(typeof(ThreadStaticAttribute), false) || rangeField.Attributes.HasFlag(FieldAttributes.HasFieldRVA))
            return false;
        pos += 5;
        var callerFrame = frames[caller];
        bool Coordinate(out int address)
        {
            address = 0;
            if (pos >= il.Length) return false;
            int op = il[pos++];
            int slot;
            if (op is >= 0x02 and <= 0x05) slot = op-0x02;
            else if (op is >= 0x06 and <= 0x09) slot = callerFrame.Args+op-0x06;
            else if (op is 0x0e or 0x11 && pos < il.Length) slot = (op == 0x11 ? callerFrame.Args : 0)+il[pos++];
            else return false;
            address = callerFrame.Base+4*slot;
            return true;
        }
        if (!Coordinate(out int x) || !Coordinate(out int y) || pos+9 > il.Length) return false;
        int palette = il[pos++]-0x16;
        if (palette < 0 || palette > 7 || il[pos] < 0x16 || il[pos] > 0x19 ||
            il[pos+1] is not (0x16 or 0x17) || il[pos+2] is not (0x16 or 0x17) || il[pos+3] != 0x6f) return false;
        for (int i = start; i <= pos+3; i++) if (targets.Contains(i)) return false;
        var m = caller.Module.ResolveMethod(BitConverter.ToInt32(il, pos+4))!;
        if (m.DeclaringType?.FullName != "SuperNes.Metasprite" || m.Name != "TryDraw" ||
            m.IsStatic || m is not MethodInfo info || info.ReturnType != typeof(bool)) return false;
        var args = m.GetParameters();
        if (args.Length != 7 || args[0].ParameterType.FullName != "SuperNes.SpriteRange" ||
            !args.Skip(1).Select(a => a.ParameterType).SequenceEqual(
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool) })) return false;
        var fields = Fields(m.DeclaringType);
        if (new[] { "left","right","top","bottom","xWindow","yWindow" }.Except(fields.Select(f => f.Name)).Any()) return false;
        int span = 4 * Array.FindIndex(fields, f => f.Name == "xWindow");
        int priority = il[pos]-0x16, fx = il[pos+1]-0x16, fy = il[pos+2]-0x16;
        string draw = Fresh(), miss = Fresh(), done = Fresh();
        Code($"ldx {Hex(receiver)}"); Require("bne");
        Code($"lda.l ${0x7e0000+span:x6},x"); Require("bne", draw);
        EmitAnchorWindow(Hex(x), Hex(x+2), null, fx != 0, fields, "left","right","xWindow", miss);
        EmitAnchorWindow(Hex(y), Hex(y+2), null, fy != 0, fields, "top","bottom","yWindow", miss);
        rom.Label(draw);
        var frame = Register(m);
        calls[caller].Add(m);
        int[] sources = [receiver, StaticAddress(rangeField), x, y];
        for (int i = 0; i < sources.Length; i++)
        {
            int addr = frame.Base + 4*i;
            Code($"lda {Hex(sources[i])}|sta {Hex(addr)}|lda {Hex(sources[i]+2)}|sta {Hex(addr+2)}");
        }
        int[] values = [palette, priority, fx, fy];
        for (int i = 0; i < values.Length; i++)
        {
            int addr = frame.Base + 4*(4+i);
            if (values[i] == 0) Code($"stz {Hex(addr)}");
            else Code($"lda #{Hex(values[i])}|sta {Hex(addr)}");
            Code($"stz {Hex(addr+2)}");
        }
        Code($"jsr {Name(m)}");
        Load(0);
        Code($"bra {done}|{miss}:|pea $0000|pea $0000|{done}:");
        r.BaseStream.Position = pos+8;
        return true;
    }

    // One 16-bit pass over compact layouts. Distant anchors are rejected in Int32. The managed body handles
    // unusually large layouts with its full signed Int32 arithmetic.
    void EmitMetaspriteFastPath(MethodBase method, Frame f)
    {
        var parameters = method.GetParameters();
        if (method.IsStatic || parameters.Length != 7 ||
            parameters[0].ParameterType.FullName != "SuperNes.SpriteRange" ||
            !parameters.Skip(1).Select(p => p.ParameterType).SequenceEqual(
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(bool) })) return;

        var meta = Fields(method.DeclaringType!);
        var range = Fields(parameters[0].ParameterType);
        var partType = meta.FirstOrDefault(field => field.Name == "parts")?.FieldType.GetElementType();
        if (partType == null) return;
        var part = Fields(partType);
        bool Has(FieldInfo[] fields, params string[] names) =>
            names.All(name => fields.Any(field => field.Name == name));
        if (!Has(meta, "parts", "width", "height", "large", "left", "right", "top", "bottom", "xWindow", "yWindow") ||
            !Has(range, "first", "capacity", "used") || !Has(part, "X", "Y", "Tile", "FlipX", "FlipY")) return;
        string Field(FieldInfo[] fields, string name, int extra = 0) =>
            "$" + (0x7e0000 + 4 * Array.FindIndex(fields, field => field.Name == name) + extra).ToString("x6") + ",x";
        string Arg(int i, int extra = 0) => Hex(f.Base + i * 4 + extra);
        string slow = Fresh(), miss = Fresh(), loop = Fresh(), outside = Fresh(), next = Fresh();

        Code($"ldx {Arg(1)}"); Require("bne", slow);
        Code($"ldx {Arg(0)}"); Require("bne");
        Code($"lda.l {Field(meta,"parts")}"); Require("bne", miss);
        Code("sta $10");
        Code($"lda.l {Field(meta,"xWindow")}"); Require("bne", slow);
        EmitAnchorWindow(Arg(2), Arg(2,2), Arg(6), null, meta, "left", "right", "xWindow", miss);
        EmitAnchorWindow(Arg(3), Arg(3,2), Arg(7), null, meta, "top", "bottom", "yWindow", miss);
        foreach (var (i, limit) in new[] { (4,8), (5,4) })
        {
            Code($"lda {Arg(i,2)}"); Require("beq", miss);
            Code($"lda {Arg(i)}|cmp #{Hex(limit)}"); Require("bcc", miss);
        }
        void PrepareAxis(int position, int flip, string size, string extent)
        {
            string ready = Fresh();
            Code($"lda.l {Field(meta,size)}|sta {extent}|lda {Arg(flip)}|beq {ready}");
            Code($"lda {Arg(position)}|inc|sec|sbc {extent}|sta {Arg(position)}|lda #$ffff|sta {Arg(flip)}|{ready}:");
        }
        PrepareAxis(2, 6, "width", "$1a");
        PrepareAxis(3, 7, "height", "$1c");
        Code($"lda.l {Field(meta,"large")}|sta $0a");
        // Pack common OBJ attributes once. Per-part flips toggle these bits.
        Code($"lda {Arg(5)}|asl|asl|asl|ora {Arg(4)}|asl|xba|sta {Arg(4)}");
        Code($"lda {Arg(6)}|and #$4000|ora {Arg(4)}|sta {Arg(4)}|lda {Arg(7)}|and #$8000|ora {Arg(4)}|sta {Arg(4)}");
        Code($"ldx $10|lda.l $7e0000,x|sta $18|asl|asl|clc|adc $10|sta $12");
        Code($"ldx {Arg(1)}");
        Code($"lda.l {Field(range,"capacity")}|sec|sbc.l {Field(range,"used")}|cmp $18"); Require("bcs", miss);
        Code($"lda.l {Field(range,"first")}|clc|adc.l {Field(range,"used")}|sta $14|sta $16|stz $1e");

        // $10/$12: array cursor/end. $14/$16: current/first slot. Delay the
        // reservation and all writes until the first visible part is found.
        rom.Label(loop);
        Code("ldx $10|lda.l $7e0004,x|tax");
        void Position(string field, int pos, int flip, int limit, string dest, string extent)
        {
            Code($"lda.l {Field(part,field)}|eor {Arg(flip)}|clc|adc {Arg(pos)}|sta {dest}|sec|sbc #{Hex(limit)}");
            Require("bmi", outside);
            Code($"lda {dest}|clc|adc {extent}"); Require("bpl", outside); Require("bne", outside);
        }
        Position("X", 2, 6, 256, "$0c", "$1a");
        Position("Y", 3, 7, 224, "$0e", "$1c");
        string noX = Fresh(), noY = Fresh(), draw = Fresh(), hideEarlier = Fresh();
        Code($"lda.l {Field(part,"Tile")}|ora {Arg(4)}");
        Code($"sta $08|lda.l {Field(part,"FlipX")}|beq {noX}|lda $08|eor #$4000|sta $08|{noX}:");
        Code($"lda.l {Field(part,"FlipY")}|beq {noY}|lda $08|eor #$8000|sta $08|{noY}:");
        Code($"lda $1e|bne {draw}|inc $1e|ldx {Arg(1)}|lda.l {Field(range,"used")}|clc|adc $18|sta.l {Field(range,"used")}");
        Code($"{hideEarlier}:|lda $16|cmp $14|beq {draw}|jsr hide_sprite|inc $16|bra {hideEarlier}");
        Code($"{draw}:|lda $14|asl|asl|tay|jsr set_metasprite_part|bra {next}");
        Code($"{outside}:|lda $1e|beq {next}|lda $14|jsr hide_sprite");
        Code($"{next}:|inc $14|lda $10|clc|adc #$0004|sta $10|cmp $12"); Require("bcs", loop);
        Code($"lda $1e|sta $00|stz $02|rts|{miss}:|stz $00|stz $02|rts|{slow}:");
    }
}
