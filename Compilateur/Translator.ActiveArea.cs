// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // Bypass the sort and cursor maintenance when every moving edge remains
    // between its neighbors and on the same side of the last camera boundary.
    // Other positions, initial registrations and crossings use the managed Set.
    void EmitSmallActiveAreaMove(MethodBase method, Frame f)
    {
        var fields = Fields(method.DeclaringType!);
        string[] required = ["left", "right", "top", "bottom", "valid", "lastX", "lastY",
            "lastWidth", "lastHeight", "maxWidth", "total", "starts", "ends", "startIndex", "endIndex"];
        if (!required.All(name => fields.Any(field => field.Name == name))) return;
        string Field(string name, int delta = 0) =>
            "$" + (0x7e0000 + 4 * Array.FindIndex(fields, field => field.Name == name) + delta).ToString("x6") + ",x";
        string Arg(int i) => Hex(f.Base + i * 4);
        string fallback = Fresh();
        void Need(string branch) => Require(branch, fallback);
        Code($"ldx {Arg(0)}|lda.l {Field("valid")}"); Need("bne");

        // For the fast path all coordinates, extents and their sums fit 0..32767.
        // This keeps signed differences exact when checking boundary crossings.
        Code($"lda {Hex(f.Base + 6)}|ora {Hex(f.Base + 10)}|ora {Hex(f.Base + 14)}|ora {Hex(f.Base + 18)}|ora {Hex(f.Base + 22)}"); Need("beq");
        Code($"lda {Arg(2)}|ora {Arg(3)}|ora {Arg(4)}|ora {Arg(5)}"); Need("bpl");
        Code($"lda {Arg(4)}"); Need("bne"); Code($"cmp.l {Field("maxWidth")}"); // Equal and smaller widths need no new max.
        string widthOk = Fresh(); Code($"beq {widthOk}"); Need("bcc"); rom.Label(widthOk);
        Code($"clc|adc {Arg(2)}|sta $12"); Need("bpl");
        Code($"lda {Arg(5)}"); Need("bne"); Code($"clc|adc {Arg(3)}|sta $14"); Need("bpl");
        Code($"lda.l {Field("left")}|tax|lda {Arg(1)}|cmp.l $7e0000,x"); Need("bcc");
        Code("asl|asl|sta $08");

        // Save WRAM base+index for each coordinate. $7e0004,x skips the vector header.
        void Cell(string name, int ptr)
        {
            Code($"ldx {Arg(0)}|lda.l {Field(name)}|clc|adc $08|sta {Hex(ptr)}|tax|lda.l $7e0006,x");
            Need("beq");
            Code("lda.l $7e0004,x"); Need("bpl");
        }
        Cell("left", 0x0a); Cell("right", 0x0c);
        Code("ldx $0a|cmp.l $7e0004,x"); Need("bne"); // New ID.
        Cell("top", 0x0e); Cell("bottom", 0x10);
        Code("ldx $0e|cmp.l $7e0004,x"); Need("bne"); // Removed IDs have an empty height.

        // Use the sign of (old - boundary) XOR (new - boundary). Right/bottom
        // use the first included coordinate after the near edge (origin + 1).
        void Axis(string origin, string size, int nearPtr, int farPtr, string newNear, string newFar)
        {
            string done = Fresh(), changed = Fresh();
            Code($"ldx {Hex(nearPtr)}|lda.l $7e0004,x|cmp {newNear}|bne {changed}|ldx {Hex(farPtr)}|lda.l $7e0004,x|cmp {newFar}|beq {done}|{changed}:");
            Code($"ldx {Arg(0)}|lda.l {Field(origin, 2)}|ora.l {Field(size, 2)}"); Need("beq");
            Code($"lda.l {Field(origin)}|ora.l {Field(size)}"); Need("bpl");
            Code($"lda.l {Field(origin)}|inc|sta $16|dec|clc|adc.l {Field(size)}|sta $18"); Need("bpl");
            SameSide(nearPtr, newNear, "$18"); SameSide(farPtr, newFar, "$16");
            rom.Label(done);
        }
        void SameSide(int ptr, string value, string boundary)
        {
            Code($"ldx {Hex(ptr)}|lda.l $7e0004,x|sec|sbc {boundary}|sta $1a|lda {value}|sec|sbc {boundary}|eor $1a"); Need("bpl");
        }
        Axis("lastX", "lastWidth", 0x0a, 0x0c, Arg(2), "$12");
        Axis("lastY", "lastHeight", 0x0e, 0x10, Arg(3), "$14");

        void Ordered(string order, string index, string edges, int ptr, string value)
        {
            string done = Fresh(), increasing = Fresh(), neighbor = Fresh(), lower = Fresh();
            Code($"ldx {Hex(ptr)}|lda {value}|cmp.l $7e0004,x|beq {done}|ldx {Arg(0)}|lda.l {Field(index)}|clc|adc $08|tax|lda.l $7e0004,x|sta $16");
            Code($"ldx {Hex(ptr)}|lda {value}|cmp.l $7e0004,x|bcs {increasing}|lda $16|beq {done}|dec|ldy #$0000|bra {neighbor}|{increasing}:|ldy #$0001|lda $16|inc|ldx {Arg(0)}|cmp.l {Field("total")}|bcs {done}|{neighbor}:");
            Code($"asl|asl|ldx {Arg(0)}|clc|adc.l {Field(order)}|tax|lda.l $7e0004,x|asl|asl|ldx {Arg(0)}|clc|adc.l {Field(edges)}|tax|lda.l $7e0006,x"); Need("beq");
            Code("lda.l $7e0004,x"); Need("bpl");
            // On a move to the right, the next neighbor must remain >= value.
            // On a move to the left, the preceding neighbor must remain <= value.
            Code($"cmp {value}|beq {done}|bcc {lower}|cpy #$0001"); Need("beq");
            Code($"bra {done}|{lower}:|cpy #$0000"); Need("beq");
            rom.Label(done);
        }
        Ordered("starts", "startIndex", "left", 0x0a, Arg(2));
        Ordered("ends", "endIndex", "right", 0x0c, "$12");
        Code($"ldx $0a|lda {Arg(2)}|sta.l $7e0004,x|ldx $0c|lda $12|sta.l $7e0004,x|ldx $0e|lda {Arg(3)}|sta.l $7e0004,x|ldx $10|lda $14|sta.l $7e0004,x|rts");
        rom.Label(fallback);
    }

    // A translated or stationary query exposes the existing snapshot if there are no
    // pending changes and neither cursor needs to cross a sorted horizontal edge.
    void EmitCachedActiveAreaQuery(MethodBase method, Frame f)
    {
        var fields = Fields(method.DeclaringType!);
        string[] required = ["valid", "exitCount", "pendingChange", "lastX", "lastY", "lastWidth", "lastHeight",
            "total", "startCursor", "endCursor", "starts", "ends", "left", "right"];
        if (!required.All(name => fields.Any(field => field.Name == name))) return;
        string Field(string name, int delta = 0) => "$" + (0x7e0000 + 4 * Array.FindIndex(fields, field => field.Name == name) + delta).ToString("x6") + ",x";
        string Arg(int i, int delta = 0) => Hex(f.Base + 4 * i + delta);
        string fallback = Fresh(), move = Fresh(), success = Fresh(), backward = Fresh();
        void Need(string branch) => Require(branch, fallback);
        Code($"ldx {Arg(0)}|lda.l {Field("valid")}"); Need("bne");
        Code($"lda.l {Field("pendingChange")}"); Need("beq");
        foreach (var (arg, name) in new[] { (2, "lastY"), (3, "lastWidth"), (4, "lastHeight") })
        {
            Code($"lda {Arg(arg)}|cmp.l {Field(name)}"); Need("beq");
            Code($"lda {Arg(arg, 2)}|cmp.l {Field(name, 2)}"); Need("beq");
        }
        Code($"lda {Arg(1, 2)}|cmp.l {Field("lastX", 2)}"); Need("beq");
        Code($"lda {Arg(1)}|cmp.l {Field("lastX")}|bne {move}|jmp {success}|{move}:");
        Code($"lda {Arg(1, 2)}|ora {Arg(3, 2)}"); Need("beq");
        Code($"lda {Arg(1)}|clc|adc {Arg(3)}|sta $08"); Need("bcc");
        string forward = Fresh();
        Code($"lda {Arg(1)}|cmp.l {Field("lastX")}|bcs {forward}|jmp {backward}|{forward}:");
        // Compare both coordinates as unsigned low words only when their high
        // words are zero. Negative or larger neighbors use the managed path.
        void CheckNextEdge(bool previous, bool start)
        {
            string pass = Fresh();
            string cursor = start ? "startCursor" : "endCursor";
            string order = start ? "starts" : "ends";
            string values = start ? "left" : "right";
            Code($"ldx {Arg(0)}|lda.l {Field(cursor)}");
            if (previous) Code($"beq {pass}|dec");
            else Code($"cmp.l {Field("total")}|bcs {pass}");
            Code($"asl|asl|clc|adc.l {Field(order)}|tax|lda.l $7e0004,x|asl|asl|ldx {Arg(0)}|clc|adc.l {Field(values)}|tax|lda.l $7e0006,x");
            Need("beq");
            // Start edges are included when edge < right. End edges are passed when edge <= left.
            if (start) Code("lda.l $7e0004,x|cmp $08");
            else Code($"lda {Arg(1)}|cmp.l $7e0004,x");
            Need(previous == start ? "bcc" : "bcs");
            rom.Label(pass);
        }
        CheckNextEdge(false, true);
        CheckNextEdge(false, false);
        Code($"jmp {success}|{backward}:");
        CheckNextEdge(true, true);
        CheckNextEdge(true, false);
        rom.Label(success);
        Code($"ldx {Arg(0)}|lda {Arg(1)}|sta.l {Field("lastX")}|lda #$0000|sta.l {Field("exitCount")}|sta.l {Field("exitCount", 2)}|rts");
        rom.Label(fallback);
    }
}
