// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    static int InputField(Type type, string name, Type expected) =>
        4 * Array.FindIndex(Fields(type), f => f.Name == name && f.FieldType == expected);

    static string InputAddress(int offset) => $"$7e{offset:x4},x";

    // X is the table. Preserve its controller in Y while looking up the mask.
    // Reject a nonzero high word before using an Int32 ID as a word index.
    void LoadActionMask(int buttons, string low, string high, string invalid)
    {
        Code($"lda {high}|bne {invalid}|lda.l {InputAddress(buttons)}|tax");
        Code($"lda {low}|cmp.l $7e0000,x|bcs {invalid}|asl|stx $08|clc|adc $08|tax|lda.l $7e0004,x");
    }

    record struct InputQuery(bool Mapped, bool Pressed, int Current, int Previous, int Pad, int Buttons);

    bool TryInputQuery(MethodBase method, out InputQuery query)
    {
        query = default;
        var owner = method.DeclaringType!;
        bool mapped = owner.FullName == "SuperNes.InputActions";
        if (owner.Assembly != assembly || method.IsStatic ||
            method is not MethodInfo info || info.ReturnType != typeof(bool) ||
            method.GetParameters() is not [{ ParameterType: var arg }] || arg != typeof(int) ||
            !(mapped ? method.Name is "IsDown" or "IsPressed" :
                owner.FullName == "SuperNes.Controller" && method.Name is ("IsButtonDown" or "IsButtonPressed")))
            return false;
        var controller = assembly.GetType("SuperNes.Controller");
        if (controller == null) return false;
        query = new(mapped, method.Name is "IsPressed" or "IsButtonPressed",
            InputField(controller, "current", typeof(int)), InputField(controller, "previous", typeof(int)),
            InputField(owner, "controller", controller), InputField(owner, "buttons", typeof(ushort[])));
        return query.Current >= 0 && query.Previous >= 0 && (!mapped || (query.Pad >= 0 && query.Buttons >= 0));
    }

    void TestSample(InputQuery query)
    {
        Code($"and.l {InputAddress(query.Current)}");
        if (query.Pressed)
            Code($"sta $08|lda.l {InputAddress(query.Previous)}|eor #$ffff|and $08");
    }

    bool EmitInputQuery(MethodBase method, Frame frame)
    {
        if (!TryInputQuery(method, out var query)) return false;
        string zero = Fresh();
        Code($"ldx {Hex(frame.Base)}");
        if (query.Mapped)
        {
            // Preserve the null-controller fault even when the action is invalid.
            Code($"lda.l {InputAddress(query.Pad)}"); Require("bne"); Code("tay");
            LoadActionMask(query.Buttons, Hex(frame.Base + 4), Hex(frame.Base + 6), zero);
            Code("tyx");
        }
        else Code($"lda {Hex(frame.Base + 4)}");

        TestSample(query);
        // A nonzero mask becomes one via the carry from CMP (including bit 15).
        Code($"cmp #$0001|lda #$0000|rol|{zero}_return:|sta $00|stz $02|rts");
        if (query.Mapped) Code($"{zero}:|lda #$0000|bra {zero}_return");
        return true;
    }

    // A constant action followed by a conditional jump is the usual game-loop
    // form. Address its slot directly and branch on the mask without building
    // a 32-bit Boolean or entering a method frame.
    bool TryInputBranch(byte[] il, BinaryReader reader, HashSet<int> targets, MethodBase caller, int value)
    {
        int call = (int)reader.BaseStream.Position, branch = call + 5;
        if (branch >= il.Length || targets.Contains(branch) ||
            il[branch] is not (0x2c or 0x2d or 0x39 or 0x3a)) return false;
        var method = caller.Module.ResolveMethod(BitConverter.ToInt32(il, call + 1))!;
        if (!TryInputQuery(method, out var query) ||
            (query.Mapped && (value < 0 || value > 32765))) return false;

        reader.BaseStream.Position = branch + 1;
        int delta = il[branch] < 0x39 ? reader.ReadSByte() : reader.ReadInt32();
        string destination = Name(caller) + "_" + (reader.BaseStream.Position + delta);
        bool jumpOnTrue = il[branch] is 0x2d or 0x3a;
        string no = Fresh(), end = Fresh();
        Reference();
        if (query.Mapped)
        {
            Code($"lda.l {InputAddress(query.Pad)}"); Require("bne"); Code("tay");
            Code($"lda.l {InputAddress(query.Buttons)}|tax|lda.l $7e0000,x|cmp #{Hex(value + 1)}|bcc {no}");
            Code($"lda.l {InputAddress(4 + 2 * value)}|tyx");
        }
        else Code($"lda #{Hex(value & 65535)}");
        TestSample(query);
        if (jumpOnTrue) Code($"beq {no}|jmp {destination}|{no}:");
        else Code($"bne {end}|{no}:|jmp {destination}|{end}:");
        return true;
    }

    // Replace receiver and action on the IL stack. Both timing arguments stay
    // in place, then the ordinary button call handles repetition and reachability.
    bool TryCallActionRepeat(MethodBase caller, MethodBase target, string opcode)
    {
        var owner = target.DeclaringType!;
        if (opcode != "callvirt" || owner.FullName != "SuperNes.InputActions" || target.Name != "IsRepeated" ||
            target is not MethodInfo { ReturnType: var result } || result != typeof(bool)) return false;
        Type[] signature = [typeof(int), typeof(int), typeof(int)];
        if (!target.GetParameters().Select(p => p.ParameterType).SequenceEqual(signature)) return false;
        var controller = assembly.GetType("SuperNes.Controller");
        var repeat = controller?.GetMethod("IsButtonRepeated", signature);
        if (repeat == null || repeat.IsStatic || repeat.ReturnType != typeof(bool)) return false;
        int pad = InputField(owner, "controller", controller);
        int buttons = InputField(owner, "buttons", typeof(ushort[]));
        if (pad < 0 || buttons < 0) return false;

        string invalid = Fresh(), ready = Fresh();
        Code("lda $0d,s|tax"); Require("bne");
        Code($"lda.l {InputAddress(pad)}|sta $0d,s");
        LoadActionMask(buttons, "$09,s", "$0b,s", invalid);
        Code($"bra {ready}|{invalid}:|lda #$0000|{ready}:|sta $09,s|lda #$0000|sta $0b,s");
        Call(caller, repeat, "callvirt");
        return true;
    }
}
