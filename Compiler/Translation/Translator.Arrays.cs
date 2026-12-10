// SPDX-License-Identifier: MPL-2.0
#nullable enable annotations
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

sealed partial class Translator
{
    static bool IsPackedNumber(Type type) =>
        type == typeof(byte) || type == typeof(ushort) || type == typeof(int);

    static int ElementBytes(Type type) =>
        type == typeof(byte) || type == typeof(bool) ? 1 : type == typeof(ushort) ? 2 : 4;

    // Header words: element count, flags (8 for rectangular, low bits = log2 of stride).
    // Rectangular arrays also store rows and columns. Data follows in row-major order.
    void AllocateArray(int bytes, bool rectangular)
    {
        int header = rectangular ? 8 : 4;
        int shift = bytes == 4 ? 2 : bytes == 2 ? 1 : 0;
        Store(8);
        Code("lda $000a"); Require("beq");
        if (rectangular)
        {
            Store(12);
            Code("lda $000e"); Require("beq");
            Code("lda $000c|sta $0010|lda $0008|sta $0012");
            MultiplyDimensions();
        }
        else Code("lda $0008");
        Code("sta $0014");
        for (int i = 0; i < shift; i++) { Code("asl"); Require("bcc"); }

        // Round the payload up to a word so subsequent heap objects stay aligned.
        Code($"clc|adc #{Hex(header + 1)}"); Require("bcc");
        Code("and #$fffe|clc|adc $0004"); Require("bcc");
        Code("ldx $0004|sta $0004|lda #$0000|pha|txa|pha");
        Code($"lda $0014|sta.l $7e0000,x|lda #{Hex((rectangular ? 8 : 0) + shift)}|sta.l $7e0002,x");
        if (rectangular)
            Code("lda $000c|sta.l $7e0004,x|lda $0008|sta.l $7e0006,x");
        string clear = Fresh(), done = Fresh();
        Code($"txa|clc|adc #{Hex(header)}|tax|lda #$0000|{clear}:|cpx $0004|beq {done}|sta.l $7e0000,x|inx|inx|bra {clear}|{done}:");
    }

    // Checked 16-bit product of $10 and $12 into A. X stays on the array header.
    void MultiplyDimensions()
    {
        string loop = Fresh(), skip = Fresh(), done = Fresh();
        Code($"lda #$0000|ldy $0010|beq {done}|{loop}:|lsr $0010|bcc {skip}|clc|adc $0012");
        Require("bcc");
        Code($"{skip}:|ldy $0010|beq {done}|asl $0012");
        Require("bcc");
        Code($"bra {loop}|{done}:");
    }

    static bool ScratchValue((bool Literal, int Value) value) => !value.Literal && value.Value < 0x20;

    // An element access whose array and index are still waiting at the given depth below the top: variables,
    // or a constant index. Removes them and gives their operands, so the access reads them where they are
    // instead of going through the stack.
    bool TakeElementOperands(int depth, out (string Array, int ArrayAddress, string Low, string? High) element)
    {
        element = default;
        if (waiting.Count < depth + 2) return false;
        var array = waiting[^(depth + 2)];
        var index = waiting[^(depth + 1)];
        if (array.Literal || ScratchValue(array) || ScratchValue(index)) return false;
        if (index.Literal && (uint)index.Value > 0xffff) return false;
        for (int k = 1; k <= depth; k++) if (ScratchValue(waiting[^k])) return false;
        element = (Hex(array.Value), array.Value, index.Literal ? "#" + Hex(index.Value) : Hex(index.Value),
            index.Literal ? null : Hex(index.Value + 2));
        waiting.RemoveRange(waiting.Count - depth - 2, 2);
        return true;
    }

    // Checks the array and the index, then leaves X on the element: its data starts at $7e0004,x.
    // The stride is 1, 2 or 4 bytes, or 4 bytes per slot of a struct.
    void ElementAt((string Array, int ArrayAddress, string Low, string? High) element, int stride)
    {
        Code($"ldx {element.Array}"); Require("bne");
        if (element.High != null) { Code($"lda {element.High}"); Require("beq"); }
        Code($"lda {element.Low}|cmp.l $7e0000,x"); Require("bcc");
        ScaleIndex(stride);
    }

    // A = index, X = array: leaves X on the element, whose data starts at $7e0004,x.
    void ScaleIndex(int stride)
    {
        if (stride <= 4)
        {
            if (stride >= 2) Code("asl");
            if (stride == 4) Code("asl");
        }
        else
        {
            // index * slots by shifts and additions, then * 4. The allocation has checked that it fits.
            string bits = Convert.ToString(stride / 4, 2);
            if (bits.Contains('1', StringComparison.Ordinal) && bits.LastIndexOf('1') > 0) Code("sta $0008");
            for (int i = 1; i < bits.Length; i++) Code(bits[i] == '1' ? "asl|clc|adc $0008" : "asl");
            Code("asl|asl");
        }
        Code("stx $000a|clc|adc $000a|tax");
    }

    // FixedList<T>: list[index] is a reference to items[index], for an index below Count.
    static bool IsListIndexer(MethodBase target, out Type list, out Type item)
    {
        list = item = null!;
        if (target.Name != "get_Item" || target.DeclaringType is not { IsConstructedGenericType: true } type ||
            type.GetGenericTypeDefinition().FullName != "SuperNes.FixedList`1") return false;
        list = type;
        item = type.GetGenericArguments()[0];
        return true;
    }

    // Checks the list and the index against Count, then leaves X on the element of items: its data starts
    // at $7e0004,x. Count never exceeds the length of items, so the array needs no other check.
    void ListElementAt((string Array, int ArrayAddress, string Low, string? High) element, Type list, int stride)
    {
        const BindingFlags field = BindingFlags.Instance | BindingFlags.NonPublic;
        int count = FieldOffset(list.GetField("count", field)!), items = FieldOffset(list.GetField("items", field)!);
        Code($"ldx {element.Array}"); Require("bne");
        if (element.High != null) { Code($"lda {element.High}"); Require("beq"); }
        Code($"lda {element.Low}|cmp.l ${0x7e0000 + count:x6},x"); Require("bcc");
        Code($"tay|lda.l ${0x7e0000 + items:x6},x|tax|tya");
        ScaleIndex(stride);
    }

    // The list and the index of list[index]: variables or a constant still waiting, else popped to $0c and $08.
    (string Array, int ArrayAddress, string Low, string? High) ListOperands()
    {
        if (TakeElementOperands(0, out var element)) return element;
        Store(8);
        Store(12);
        return (Hex(12), -1, Hex(8), Hex(10));
    }

    static (string Low, string High) Operand((bool Literal, int Value) value) => value.Literal
        ? ("#" + Hex(value.Value & 65535), "#" + Hex((int)((uint)value.Value >> 16)))
        : (Hex(value.Value), Hex(value.Value + 2));

    void ArrayAccess(int bytes, bool rectangular, bool write, bool addressOnly = false)
    {
        if (!rectangular)
        {
            (bool Literal, int Value)? value = null;
            if (write && waiting.Count >= 3 && !ScratchValue(waiting[^1]))
            {
                value = waiting[^1];
                waiting.RemoveAt(waiting.Count - 1);
            }
            if ((!write || value != null) && TakeElementOperands(0, out var element))
            {
                ElementAt(element, bytes);
                if (addressOnly) Code("lda #$007e|pha|txa|clc|adc #$0004|pha");
                else if (write)
                {
                    var (valueLow, valueHigh) = Operand(value!.Value);
                    if (bytes == 1)
                        Code(value.Value.Literal ? $"sep #$20|lda #${value.Value.Value & 255:x2}|sta.l $7e0004,x|rep #$20"
                            : $"sep #$20|lda {valueLow}|sta.l $7e0004,x|rep #$20");
                    else Code($"lda {valueLow}|sta.l $7e0004,x");
                    if (bytes == 4) Code($"lda {valueHigh}|sta.l $7e0006,x");
                }
                else
                {
                    Code(bytes == 4 ? "lda.l $7e0006,x|pha" : "lda #$0000|pha");
                    Code("lda.l $7e0004,x");
                    if (bytes == 1) Code("and #$00ff");
                    Code("pha");
                }
                return;
            }
            if (value != null) waiting.Add(value.Value);
        }
        if (write) Store(12);
        if (rectangular)
        {
            Store(8); // column
            Store(16); // row
            Reference();
            Code("lda $000a"); Require("beq");
            Code("lda $0008|cmp.l $7e0006,x"); Require("bcc");
            Code("lda $0012"); Require("beq");
            Code("lda $0010|cmp.l $7e0004,x"); Require("bcc");
            Code("lda.l $7e0006,x|sta $0012");
            MultiplyDimensions();
            Code("clc|adc $0008");
        }
        else
        {
            // Keep the low index in Y while checking its high word and the array reference.
            Code("ply|pla"); Require("beq");
            Reference();
            Code("tya|cmp.l $7e0000,x"); Require("bcc");
        }
        if (bytes >= 2) Code("asl");
        if (bytes == 4) Code("asl");
        Code("stx $0008|clc|adc $0008|tax");
        string data = rectangular ? "$7e0008,x" : "$7e0004,x";
        string high = rectangular ? "$7e000a,x" : "$7e0006,x";
        if (addressOnly)
        {
            Code($"lda #$007e|pha|txa|clc|adc #{Hex(rectangular ? 8 : 4)}|pha");
            return;
        }
        if (write)
        {
            if (bytes == 1) Code($"sep #$20|lda $000c|sta.l {data}|rep #$20");
            else Code($"lda $000c|sta.l {data}");
            if (bytes == 4) Code($"lda $000e|sta.l {high}");
        }
        else
        {
            Code(bytes == 4 ? $"lda.l {high}|pha" : "lda #$0000|pha");
            Code($"lda.l {data}");
            if (bytes == 1) Code("and #$00ff");
            Code("pha");
        }
    }

    void ArrayDimension()
    {
        Store(8);
        Reference();
        Code("lda $000a"); Require("beq");
        string vector = Fresh(), first = Fresh(), done = Fresh();
        Code($"lda.l $7e0002,x|and #$0008|beq {vector}|lda $0008|beq {first}|cmp #$0001");
        Require("beq");
        Code($"lda.l $7e0006,x|bra {done}|{first}:|lda.l $7e0004,x|bra {done}|{vector}:|lda $0008");
        Require("beq");
        Code($"lda.l $7e0000,x|{done}:|tax|lda #$0000|pha|txa|pha");
    }

    // Roslyn emits ldtoken + InitializeArray for constant numeric array literals.
    void InitializeArrayLiteral(MethodBase method, BinaryReader il)
    {
        var field = method.ResolveField(il.ReadInt32())!;
        if (!field.Attributes.HasFlag(FieldAttributes.HasFieldRVA) || il.ReadByte() != 0x28 ||
            method.ResolveMethod(il.ReadInt32()) is not MethodInfo initializer ||
            initializer.DeclaringType != typeof(RuntimeHelpers) || initializer.Name != "InitializeArray")
            throw new NotSupportedException("Unsupported array initializer.");
        int length = Marshal.SizeOf(field.FieldType);
        var data = new byte[length];
        RuntimeHelpers.InitializeArray(data, field.FieldHandle);
        Reference();
        // C# emits a field containing exactly the initialized elements.
        string vector = Fresh(), copy = Fresh();
        Code("lda.l $7e0002,x|and #$0003|tay|lda.l $7e0000,x");
        string scale = Fresh(), scaled = Fresh();
        Code($"{scale}:|cpy #$0000|beq {scaled}|asl|dey|bra {scale}|{scaled}:|sta $0008");
        if (length > 65535) throw new NotSupportedException("Array literal exceeds the WRAM heap.");
        Code($"cmp #{Hex(length)}"); Require("beq");
        Code($"lda.l $7e0002,x|and #$0008|beq {vector}|txa|clc|adc #$0008|bra {copy}|{vector}:|txa|clc|adc #$0004|{copy}:|tax|ldy #$0000");
        for (int offset = 0; offset < length; offset += 32768)
        {
            int count = Math.Min(32768, length - offset);
            int address = assets.ArrayLiteral(field.MetadataToken, offset, data.AsSpan(offset, count));
            string loop = Fresh();
            Code($"lda #{Hex(address & 65535)}|sta $0010|lda #{Hex(address >> 16)}|sta $0012");
            Code($"ldy #$0000|sep #$20|{loop}:|lda [$10],y|sta.l $7e0000,x|inx|iny|cpy #{Hex(count)}|bne {loop}|rep #$20");
        }
    }

    // Compound assignments and ++ use managed pointers to array elements.
    void IndirectElement(int bytes, bool write)
    {
        if (write) Store(12);
        Store(16);
        if (write)
        {
            if (bytes == 1) Code("sep #$20|lda $000c|sta [$10]|rep #$20");
            else Code("lda $000c|sta [$10]");
            if (bytes == 4) Code("ldy #$0002|lda $000e|sta [$10],y");
        }
        else
        {
            Code(bytes == 4 ? "ldy #$0002|lda [$10],y|pha" : "lda #$0000|pha");
            Code("lda [$10]");
            if (bytes == 1) Code("and #$00ff");
            Code("pha");
        }
    }
}
