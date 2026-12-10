// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
#nullable enable annotations

sealed partial class Translator
{
    // Keep a pair of Int32 words in memory operands until the next IL operation.
    // No instruction may be skipped if a branch can enter the middle of the pair.
    static bool LocalStore(byte[] il, int p, Frame f, out int address, out int end)
    {
        address = 0;
        end = p;
        if (p >= il.Length) return false;
        int op = il[p++];
        int slot = op switch { >= 0x0a and <= 0x0d => op - 0x0a, 0x13 => il[p++], _ => -1 };
        if (slot < 0) return false;
        address = f.Base + 4 * (f.Args + slot);
        end = p;
        return true;
    }

    // The method prologue has already initialized its own type. Accesses to
    // other types still go through their normal static initialization guard.
    bool OwnStatic(byte[] il, int token, MethodBase method, out int address)
    {
        var field = method.Module.ResolveField(BitConverter.ToInt32(il, token))!;
        address = 0;
        if (field.DeclaringType != method.DeclaringType || !field.IsStatic ||
            field.IsDefined(typeof(ThreadStaticAttribute), false) ||
            field.Attributes.HasFlag(FieldAttributes.HasFieldRVA)) return false;
        TypeCheck(field.FieldType);
        address = StaticAddress(field);
        return true;
    }

    bool ScalarStore(byte[] il, int p, MethodBase method, out int dst, out int end)
    {
        if (LocalStore(il, p, frames[method], out dst, out end)) return true;
        if (p >= il.Length || il[p] != 0x80 || !OwnStatic(il, p + 1, method, out dst)) return false;
        end = p + 5;
        return true;
    }

    static bool SimpleSource(byte[] il, ref int p, Frame f, out string low, out string high)
    {
        low = high = "";
        if (p >= il.Length) return false;
        int op = il[p++];
        if (op is >= 0x15 and <= 0x20)
        {
            int value = op switch { 0x1f => (sbyte)il[p++], 0x20 => BitConverter.ToInt32(il, p), _ => op - 0x16 };
            if (op == 0x20) p += 4;
            low = "#" + Hex(value & 65535); high = "#" + Hex((int)((uint)value >> 16));
            return true;
        }
        int slot = op switch { >= 0x02 and <= 0x05 => op - 2, >= 0x06 and <= 0x09 => f.Args + op - 6,
            0x0e => il[p++], 0x11 => f.Args + il[p++], _ => -1 };
        if (slot < 0) return false;
        low = Hex(f.Base + 4 * slot); high = Hex(f.Base + 4 * slot + 2);
        return true;
    }

    bool TryScalarTail(byte[] il, BinaryReader reader, HashSet<int> targets, MethodBase method,
        int pos, string low, string high, string middle)
    {
        if (pos >= il.Length || targets.Contains(pos)) return false;
        var f = frames[method];
        int branch = il[pos];
        bool IsSubpixelCall(int offset, string name) =>
            il[offset] == 0x28 && method.Module.ResolveMethod(BitConverter.ToInt32(il, offset + 1)) is MethodInfo target &&
            target.Module.Assembly == assembly && target.DeclaringType?.FullName == "SuperNes.Subpixel" && target.Name == name;
        if (IsSubpixelCall(pos, "ToPixels"))
        {
            // Read bytes 1..2 in one load and sign-extend byte 3 for the high word.
            string ready = Fresh();
            Code($"lda {high}|xba|and #$00ff|bit #$0080|beq {ready}|ora #$ff00|{ready}:|pha|lda {middle}|pha");
            reader.BaseStream.Position = pos + 5;
            return true;
        }
        if (branch is 0x2c or 0x2d or 0x39 or 0x3a)
        {
            reader.BaseStream.Position = pos + 1;
            int delta = branch <= 0x2d ? reader.ReadSByte() : reader.ReadInt32();
            Code(IsNarrow(method, low, high) ? $"lda {low}" : $"lda {low}|ora {high}");
            Require(branch is 0x2d or 0x3a ? "beq" : "bne", Name(method) + "_" + (reader.BaseStream.Position + delta));
            return true;
        }
        if (branch == 0x2a && Result(method))
        {
            Code($"lda {low}|sta $0000|lda {high}|sta $0002|rts");
            reader.BaseStream.Position = pos + 1;
            return true;
        }
        if (ScalarStore(il, pos, method, out int dst, out int end))
        {
            Code($"lda {low}|sta {Hex(dst)}|lda {high}|sta {Hex(dst+2)}");
            reader.BaseStream.Position = end;
            return true;
        }
        int p = pos;
        string rhs, upper;
        if (il[p] == 0x7e && OwnStatic(il, p + 1, method, out int address))
        {
            rhs = Hex(address); upper = Hex(address + 2);
            p += 5;
        }
        else if (!SimpleSource(il, ref p, f, out rhs, out upper)) return false;
        if (p >= il.Length || targets.Contains(p)) return false;
        if (IsSubpixelCall(p, "Add"))
        {
            // X may still index the source array. Keep the low sum in Y until overflow is known.
            string maximum = Fresh(), done = Fresh();
            Code($"clc|lda {low}|adc {rhs}|tay|lda {high}|adc {upper}|bvc {done}|bmi {maximum}");
            Code($"ldy #$0000|lda #$8000|bra {done}|{maximum}:|ldy #$ffff|lda #$7fff|{done}:|pha|phy");
            reader.BaseStream.Position = p + 5;
            return true;
        }
        int op = il[p++];
        if (op == 0x28 && IsCameraProjection(method.Module.ResolveMethod(BitConverter.ToInt32(il, p))!))
        {
            // Share the normal subtraction path, including a following local store.
            op = 0x59;
            p += 4;
        }
        if (op == 0xfe && p < il.Length && il[p] == 0x04 && rhs == "#$0000" && upper == "#$0000")
        {
            // clt with zero extracts the sign of the high word.
            p++;
            Code($"lda {high}|asl|lda #$0000|rol|pea $0000|pha");
        }
        else if (op is >= 0x2e and <= 0x37 or >= 0x3b and <= 0x44)
        {
            bool shortJump = op <= 0x37;
            int delta = shortJump ? (sbyte)il[p] : BitConverter.ToInt32(il, p);
            p += shortJump ? 1 : 4;
            string dest = Name(method) + "_" + (p + delta);
            string test = Codes[(ushort)op].Name!.Replace(".s", "");
            bool narrow = IsNarrow(method, low, high) && IsNarrow(method, rhs, upper);
            if (narrow && test is "beq" or "bne.un")
            {
                // Both high words are zero: the low words decide.
                Code($"lda {low}|cmp {rhs}"); Require(test == "beq" ? "bne" : "beq", dest);
            }
            else if (test is "beq" or "bne.un")
            {
                string different = Fresh();
                Code($"lda {low}|cmp {rhs}");
                if (test == "beq") Code($"bne {different}"); else Require("beq", dest);
                Code($"lda {high}|cmp {upper}"); Require(test == "beq" ? "bne" : "beq", dest);
                Place(different);
            }
            else
            {
                bool reverse = test is "bgt" or "ble" or "bgt.un" or "ble.un";
                if (reverse) { (low, rhs) = (rhs, low); (high, upper) = (upper, high); }
                bool less = test is "blt" or "bgt" or "blt.un" or "bgt.un";
                // Two values from 0 to 65535 compare the same way signed or not, on their low words.
                if (narrow) { Code($"lda {low}|cmp {rhs}"); Require(less ? "bcs" : "bcc", dest); }
                else Code($"lda {low}|cmp {rhs}|lda {high}|sbc {upper}");
                if (narrow) { }
                else if (test.EndsWith(".un")) Require(less ? "bcs" : "bcc", dest);
                else
                {
                    string sign = Fresh();
                    Code($"bvc {sign}|eor #$8000|{sign}:");
                    Require(less ? "bpl" : "bmi", dest);
                }
            }
        }
        else
        {
            string operation = op switch { 0x58 => "adc", 0x59 => "sbc", 0x5f => "and", 0x60 => "ora", 0x61 => "eor", _ => "" };
            if (operation.Length == 0) return false;
            if (op == 0x58 && rhs == "#$0001" && upper == "#$0000" && !targets.Contains(p) &&
                ScalarStore(il, p, method, out dst, out end) && low == Hex(dst))
            {
                string done = Fresh();
                Code($"inc {low}|bne {done}|inc {high}|{done}:");
                reader.BaseStream.Position = end;
                return true;
            }
            if (op == 0x58) Code("clc");
            if (op == 0x59) Code("sec");
            Code($"lda {low}|{operation} {rhs}");
            if (!targets.Contains(p) && ScalarStore(il, p, method, out dst, out end))
            {
                Code($"sta {Hex(dst)}|lda {high}|{operation} {upper}|sta {Hex(dst+2)}");
                p = end;
            }
            else Code($"tay|lda {high}|{operation} {upper}|pha|phy");
        }
        reader.BaseStream.Position = p;
        return true;
    }

    // Whether an operand's high word is always zero: an immediate below 65536, or a variable
    // of type bool, byte or ushort. Stores to these variables always write both words, with
    // a value that the C# compiler has already brought into range.
    bool IsNarrow(MethodBase method, string low, string high)
    {
        if (low.StartsWith('#')) return high == "#$0000";
        if (!low.StartsWith('$') || low.Length != 5) return false;
        int address = Convert.ToInt32(low[1..], 16);
        var f = frames[method];
        Type? type = null;
        int slot = (address - f.Base) / 4;
        if (address >= f.Base && (address - f.Base) % 4 == 0)
        {
            var parameters = method.GetParameters();
            int first = method.IsStatic ? 0 : 1;
            if (slot < f.Args) type = slot < first ? null : parameters[slot - first].ParameterType;
            else if (slot - f.Args < f.Body.LocalVariables.Count) type = f.Body.LocalVariables[slot - f.Args].LocalType;
        }
        if (type == null)
            foreach (var (field, at) in staticFields)
                if (at == address) { type = field.FieldType; break; }
        return type == typeof(bool) || type == typeof(byte) || type == typeof(ushort);
    }

    // Fuse receiver.field = receiver.field +/- operand. The receiver is a
    // stable frame slot; a plain field and its trivial accessor have identical
    // storage. No call with user code can occur between the read and write.
    bool TryAdjustField(byte[] il, BinaryReader reader, HashSet<int> targets, MethodBase method, int receiver)
    {
        int start = (int)reader.BaseStream.Position, p = start;
        var frame = frames[method];
        if (!SimpleSource(il, ref p, frame, out var src, out _) || src != Hex(receiver)) return false;
        FieldInfo? ReadField(ref int at, bool write)
        {
            if (at + 5 > il.Length) return null;
            int op = il[at], token = BitConverter.ToInt32(il, at + 1);
            at += 5;
            if (op == (write ? 0x7d : 0x7b)) return method.Module.ResolveField(token);
            return op is 0x28 or 0x6f ? AccessorField(method.Module.ResolveMethod(token)!, write) : null;
        }
        var dest = ReadField(ref p, false);
        if (dest?.FieldType != typeof(int) || !SimpleSource(il, ref p, frame, out var rhs, out var upper)) return false;
        string Word(FieldInfo field, int extra) => "$" +
            (0x7e0000 + FieldOffset(field) + extra).ToString("x6") + ",x";
        if (rhs == Hex(receiver))
        {
            var other = ReadField(ref p, false);
            if (other?.FieldType != typeof(int)) return false;
            rhs = Word(other, 0); upper = Word(other, 2);
        }
        if (p >= il.Length || il[p] is not (0x58 or 0x59)) return false;
        bool add = il[p++] == 0x58;
        if (ReadField(ref p, true) != dest) return false;
        for (int i = start; i < p; i++) if (targets.Contains(i)) return false;
        TypeCheck(dest.DeclaringType!);
        string low = Word(dest, 0), high = Word(dest, 2);
        Code($"ldx {Hex(receiver)}"); Require("bne");
        if (rhs == "#$0001" && upper == "#$0000")
        {
            // Only a carry or borrow changes the upper half of the field.
            string done = Fresh();
            if (add) Code($"lda {low}|inc|sta {low}|bne {done}|lda {high}|inc|sta {high}");
            else Code($"lda {low}|sec|sbc #$0001|sta {low}|bcs {done}|lda {high}|dec|sta {high}");
            Place(done);
        }
        else
        {
            string operation = add ? "adc" : "sbc";
            Code(add ? "clc" : "sec");
            Code($"lda {low}|{operation} {rhs}|sta {low}|lda {high}|{operation} {upper}|sta {high}");
        }
        reader.BaseStream.Position = p;
        return true;
    }

    // A trivial instance accessor can use the receiver's frame slot directly.
    // Other accessors keep their ordinary call, dispatch and initialization.
    FieldInfo? AccessorField(MethodBase target, bool setter)
    {
        if (target is not MethodInfo m || m.Module.Assembly != assembly || m.IsVirtual || m.IsStatic ||
            m.IsGenericMethod || !m.IsSpecialName || m.DeclaringType!.TypeInitializer != null ||
            m.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Synchronized) ||
            m.GetMethodBody() is not MethodBody body || body.ExceptionHandlingClauses.Count != 0) return null;
        var bytes = body.GetILAsByteArray();
        if (setter ? bytes is not [0x02,0x03,0x7d,_,_,_,_,0x2a] : bytes is not [0x02,0x7b,_,_,_,_,0x2a]) return null;
        var field = m.Module.ResolveField(BitConverter.ToInt32(bytes!, setter ? 3 : 2))!;
        if (IsStruct(field.FieldType)) return null;
        if (setter ? m.ReturnType != typeof(void) || m.GetParameters() is not [{ } arg] || arg.ParameterType != field.FieldType
                   : m.GetParameters().Length != 0 || m.ReturnType != field.FieldType) return null;
        return field;
    }
}
