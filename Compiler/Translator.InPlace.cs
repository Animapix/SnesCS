// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Reflection.Emit;
#nullable enable annotations

// x += operand and x -= operand on an int that already has a place in memory: an element of an int array,
// an int field of an object read from an array, an int field of a struct variable or of a struct element.
// C# reads the value, computes, then writes it back through the same address. The compiler adds the
// operand to the two words in memory instead, without going through the stack.
sealed partial class Translator
{
    // "operand; add|sub; store" from p, with a store that the caller recognizes. No branch may land inside.
    bool InPlaceTail(byte[] il, int p, HashSet<int> targets, Frame f, Func<int, int> store,
        out string low, out string high, out bool add, out int end)
    {
        int start = p;
        low = high = "";
        add = false;
        end = -1;
        if (!SimpleSource(il, ref p, f, out low, out high)) return false;
        if (p >= il.Length || il[p] is not (0x58 or 0x59)) return false;
        add = il[p++] == 0x58;
        end = store(p);
        if (end < 0) return false;
        for (int i = start; i < end; i++) if (targets.Contains(i)) return false;
        return true;
    }

    // The 32-bit addition or subtraction in memory. Indexed: base,x with long addressing.
    void UpdateInPlace(int address, bool indexed, string low, string high, bool add)
    {
        string at(int extra) => indexed ? $"${0x7e0000 + address + extra:x6},x" : Hex(address + extra);
        string load = indexed ? "lda.l" : "lda", store = indexed ? "sta.l" : "sta", op = add ? "adc" : "sbc";
        Code($"{(add ? "clc" : "sec")}|{load} {at(0)}|{op} {low}|{store} {at(0)}|{load} {at(2)}|{op} {high}|{store} {at(2)}");
    }

    // ldelema int32; dup; ldind.i4; operand; add|sub; stind.i4, with the array and the index still waiting.
    bool TryInPlaceElement(byte[] il, BinaryReader r, HashSet<int> targets, Frame f)
    {
        int p = (int)r.BaseStream.Position;
        if (p + 1 >= il.Length || il[p] != 0x25 || il[p + 1] != 0x4a) return false;
        if (!InPlaceTail(il, p + 2, targets, f, at => at < il.Length && il[at] == 0x54 ? at + 1 : -1,
                out string low, out string high, out bool add, out int end)) return false;
        if (targets.Contains(p) || targets.Contains(p + 1)) return false;
        if (!TakeElementOperands(0, out var element)) return false;
        ElementAt(element, 4);
        UpdateInPlace(4, true, low, high, add);
        r.BaseStream.Position = end;
        return true;
    }

    // After an object reference read from an array, with X on the element:
    // dup; ldfld F; operand; add|sub; stfld F, on an int field of a class.
    bool TryInPlaceObjectField(byte[] il, BinaryReader r, HashSet<int> targets, MethodBase m, Frame f, int p)
    {
        if (p + 5 >= il.Length || il[p] != 0x25 || il[p + 1] != 0x7b || targets.Contains(p) || targets.Contains(p + 1)) return false;
        int token = BitConverter.ToInt32(il, p + 2);
        var field = m.Module.ResolveField(token)!;
        if (field.FieldType != typeof(int) || IsStruct(field.DeclaringType!)) return false;
        if (!InPlaceTail(il, p + 6, targets, f,
                at => at + 5 <= il.Length && il[at] == 0x7d && BitConverter.ToInt32(il, at + 1) == token ? at + 5 : -1,
                out string low, out string high, out bool add, out int end)) return false;
        TypeCheck(field.DeclaringType!);
        int offset = FieldOffset(field);
        if (offset < 0) return false;
        Code("lda.l $7e0004,x|tax"); Require("bne");
        UpdateInPlace(offset, true, low, high, add);
        r.BaseStream.Position = end;
        return true;
    }

    // At a read through a hidden struct address (ldind.i4, or ldfld of an int field), when the value
    // goes back to the same place: operand; add|sub; stind.i4 or stfld of the same field.
    bool TryInPlaceHidden(byte[] il, BinaryReader r, HashSet<int> targets, Frame f, StructFlow flow, int at,
        int cell, int address, int token)
    {
        int p = (int)r.BaseStream.Position + (token == 0 ? 0 : 4);
        int receiver = flow.Receivers[at];
        if (!InPlaceTail(il, p, targets, f, store =>
            {
                bool same = flow.Receivers.TryGetValue(store, out int other) && other == receiver;
                if (token == 0) return same && store < il.Length && il[store] == 0x54 ? store + 1 : -1;
                return same && store + 5 <= il.Length && il[store] == 0x7d && BitConverter.ToInt32(il, store + 1) == token ? store + 5 : -1;
            }, out string low, out string high, out bool add, out int end)) return false;
        if (cell >= 0) LoadX(Hex(cell));
        UpdateInPlace(address, cell >= 0, low, high, add);
        r.BaseStream.Position = end;
        return true;
    }
}
