// SPDX-License-Identifier: MPL-2.0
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

    void ArrayAccess(int bytes, bool rectangular, bool write, bool addressOnly = false)
    {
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
        var field = method.Module.ResolveField(il.ReadInt32())!;
        if (!field.Attributes.HasFlag(FieldAttributes.HasFieldRVA) || il.ReadByte() != 0x28 ||
            method.Module.ResolveMethod(il.ReadInt32()) is not MethodInfo initializer ||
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
