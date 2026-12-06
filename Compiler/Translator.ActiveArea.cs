// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // Walk the private sorted vectors directly. IDs and slots fit in one WRAM
    // bank. All world-coordinate comparisons retain their signed Int32 range.
    void EmitAreaTraversal(MethodBase method, Frame frame)
    {
        var type = method.DeclaringType!;
        var fields = Fields(type);
        string Arg(int i) => Hex(frame.Base + i * 4);
        string Field(string name, int word = 0)
        {
            int i = Array.FindIndex(fields, field => field.Name == name);
            if (i < 0) throw new InvalidOperationException($"Missing ActiveArea.{name}");
            return $"${0x7e0000 + i * 4 + word:x6},x";
        }
        void Change(string name)
        {
            var target = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            var callee = Register(target);
            calls[method].Add(target);
            Code($"lda {Arg(0)}|sta {Hex(callee.Base)}|stz {Hex(callee.Base + 2)}|lda $08|sta {Hex(callee.Base + 4)}|stz {Hex(callee.Base + 6)}|jsr {Name(target)}");
        }
        // A is a slot in the order vector. Keep its ID and scaled ID until the next call.
        void ReadId(string order) =>
            Code($"asl|asl|clc|adc {Field(order)}|tax|lda.l $7e0004,x|sta $08|asl|asl|sta $0a");
        void Coordinate(string vector) =>
            Code($"ldx {Arg(0)}|lda {Field(vector)}|clc|adc $0a|tax");
        void CompareCoordinate(string vector, int boundary, bool edgeFirst)
        {
            Coordinate(vector);
            string low = Arg(boundary), high = Hex(frame.Base + 4 * boundary + 2), sign = Fresh();
            if (edgeFirst) Code($"lda.l $7e0004,x|cmp {low}|lda.l $7e0006,x|sbc {high}");
            else Code($"lda {low}|cmp.l $7e0004,x|lda {high}|sbc.l $7e0006,x");
            Code($"bvc {sign}|eor #$8000|{sign}:");
        }
        if (method.Name == "DropAll")
        {
            string loop = Fresh(), done = Fresh();
            // Pruning runs before queued edits. exitCount is zero, and draining
            // the active tail preserves the ordinary reverse order of exits.
            Code($"ldx {Arg(0)}|lda {Field("count")}|beq {done}|sta {Field("exitCount")}|asl|asl|clc|adc {Field("active")}|sta $08");
            Code($"lda {Field("active")}|sta $0a|lda {Field("slots")}|sta $0c|lda {Field("exited")}|tay|lda #$0000|sta {Field("count")}");
            Code($"{loop}:|lda $08|sec|sbc #$0004|sta $08|tax|lda.l $7e0004,x|tyx|sta.l $7e0004,x|iny|iny|iny|iny");
            Code($"asl|asl|clc|adc $0c|tax|lda #$0000|sta.l $7e0004,x|lda $08|cmp $0a|bne {loop}|{done}:|rts");
            return;
        }
        if (method.Name == "Prune")
        {
            string loop = Fresh(), remove = Fresh(), done = Fresh();
            Code($"ldx {Arg(0)}|lda {Field("count")}|tay|{loop}:|cpy #$0000"); Require("bne", done);
            Code($"dey|tya|ldx {Arg(0)}"); ReadId("active");
            Coordinate("bottom"); Code("lda.l $7e0004,x|sta $0c|lda.l $7e0006,x|sta $0e");
            Coordinate("top"); string occupied = Fresh();
            Code($"lda.l $7e0004,x|cmp $0c|bne {occupied}|lda.l $7e0006,x|cmp $0e"); Require("bne", remove);
            rom.Label(occupied);
            foreach (var (vector, arg, first) in new[] { ("left", 2, true), ("right", 1, false), ("top", 4, true), ("bottom", 3, false) })
            {
                CompareCoordinate(vector, arg, first); Require("bmi", remove);
            }
            Code($"jmp {loop}|{remove}:|phy"); Change("Deactivate");
            Code($"ply|jmp {loop}|{done}:|rts");
            return;
        }

        void CrossEdges(bool forward, bool starts)
        {
            string loop = Fresh(), done = Fresh();
            string cursor = starts ? "startCursor" : "endCursor";
            Code($"{loop}:|ldx {Arg(0)}|lda {Field(cursor)}");
            if (forward) { Code($"cmp {Field("total")}"); Require("bcc", done); }
            else { Require("bne", done); Code("dec"); }
            ReadId(starts ? "starts" : "ends");
            CompareCoordinate(starts ? "left" : "right", starts ? 2 : 1, starts);
            Require(forward == starts ? "bmi" : "bpl", done);
            Code($"ldx {Arg(0)}|lda {Field(cursor)}|{(forward ? "inc" : "dec")}|sta {Field(cursor)}");
            if (forward == starts)
            {
                // Skip an object completely crossed between two camera positions.
                CompareCoordinate(starts ? "right" : "left", starts ? 1 : 2, !starts);
                Require("bmi", loop);
                Change("Activate");
            }
            else Change("Deactivate");
            Code($"jmp {loop}|{done}:");
        }
        string backward = Fresh(), direction = Fresh(), unchanged = Fresh();
        Code($"ldx {Arg(0)}|lda {Arg(1)}|cmp {Field("lastX")}|bne {direction}|lda {Hex(frame.Base+6)}|cmp {Field("lastX",2)}|bne {direction}|rts|{direction}:");
        Code($"lda {Arg(1)}|cmp {Field("lastX")}|lda {Hex(frame.Base+6)}|sbc {Field("lastX",2)}|bvc {unchanged}|eor #$8000|{unchanged}:"); Require("bpl", backward);
        CrossEdges(true, false); CrossEdges(true, true);
        Code($"rts|{backward}:");
        CrossEdges(false, true); CrossEdges(false, false);
        Code("rts");
    }

    // Reinsert a registered edge after a move. Keep the two inverse lists in
    // sync on every shift. Only array offsets are narrowed to a bank-local word.
    void EmitMoveAreaEdge(Frame f)
    {
        string Arg(int i) => Hex(f.Base + i * 4);
        string order = Arg(0), index = Arg(1), edge = Arg(2);
        string id = Arg(3), value = Arg(4), high = Hex(f.Base + 18);
        Code($"lda {id}|asl|asl|sta $08|clc|adc {index}|tax|lda.l $7e0004,x|sta $0a");

        void ShiftNeighbors(bool left)
        {
            string loop = Fresh(), stop = Fresh(), compare = Fresh();
            Code($"{loop}:|lda $0a");
            if (left) Code($"beq {stop}|dec");
            else Code($"inc|cmp {Arg(5)}|bcs {stop}");
            // $0c is the neighbor's slot, $0e its ID and $10 its scaled ID.
            Code($"sta $0c|asl|asl|clc|adc {order}|tax|lda.l $7e0004,x|sta $0e|asl|asl|sta $10|clc|adc {edge}|tax");
            if (left) Code($"lda {value}|cmp.l $7e0004,x|lda {high}|sbc.l $7e0006,x");
            else Code($"lda.l $7e0004,x|cmp {value}|lda.l $7e0006,x|sbc {high}");
            // Signed Int32 comparison. Equal coordinates keep their order.
            Code($"bvc {compare}|eor #$8000|{compare}:|bpl {stop}");
            Code($"lda $0a|asl|asl|clc|adc {order}|tax|lda $0e|sta.l $7e0004,x|lda $10|clc|adc {index}|tax|lda $0a|sta.l $7e0004,x|lda $0c|sta $0a|bra {loop}|{stop}:");
        }
        ShiftNeighbors(true);
        ShiftNeighbors(false);
        Code($"lda $0a|asl|asl|clc|adc {order}|tax|lda {id}|sta.l $7e0004,x|lda $08|clc|adc {index}|tax|lda $0a|sta.l $7e0004,x");
        Code($"lda $08|clc|adc {edge}|tax|lda {value}|sta.l $7e0004,x|lda {high}|sta.l $7e0006,x|rts");
    }

    // These private helpers only receive IDs from the area's own sorted lists.
    // Every vector fits in one WRAM bank, so indices, counts and slots fit in a word.
    // Coordinates and comparisons still use both words of the original Int32.
    bool EmitActiveAreaList(MethodBase method, Frame f)
    {
        var fields = Fields(method.DeclaringType!);
        string Field(string name, int extra = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new InvalidOperationException($"Missing ActiveArea.{name}");
            return $"${0x7e0000 + index * 4 + extra:x6},x";
        }
        string arg = Hex(f.Base + 4);
        string self = Hex(f.Base);
        string done = Fresh();
        if (method.Name == "LowerBound")
        {
            // Binary-search the order vector, then look up its ID in the edge vector.
            string loop = Fresh(), upper = Fresh(), positive = Fresh();
            Code($"ldx {self}|lda {Field("total")}|sta $0a|stz $08|{loop}:|lda $08|cmp $0a|bcs {done}");
            Code($"clc|adc $0a|lsr|sta $0c|asl|asl|clc|adc {arg}|tax|lda.l $7e0004,x|asl|asl|clc|adc {Hex(f.Base+8)}|tax");
            Code($"lda.l $7e0004,x|cmp {Hex(f.Base+12)}|lda.l $7e0006,x|sbc {Hex(f.Base+14)}|bvc {positive}|eor #$8000|{positive}:|bpl {upper}");
            Code($"lda $0c|inc|sta $08|bra {loop}|{upper}:|lda $0c|sta $0a|bra {loop}|{done}:|lda $08|sta $00|stz $02|rts");
            return true;
        }

        // Address of the vector header plus the byte offset; the payload starts at +4.
        void Index(string vector, string offset)
            => Code($"ldx {self}|lda {Field(vector)}|clc|adc {offset}|tax");
        Code($"lda {arg}|asl|asl|sta $08");
        Index("slots", "$08");
        Code("stx $0a|lda.l $7e0004,x");
        if (method.Name == "Deactivate")
        {
            // Fill the vacated slot with the last active ID, then record the exit.
            Code($"beq {done}|dec|sta $0c|ldx {self}|lda {Field("count")}|dec|sta {Field("count")}|asl|asl|clc|adc {Field("active")}|tax|lda.l $7e0004,x|sta $0e");
            Code("lda $0c|asl|asl|sta $10"); Index("active", "$10");
            Code("lda $0e|sta.l $7e0004,x|asl|asl|sta $10"); Index("slots", "$10");
            Code("lda $0c|inc|sta.l $7e0004,x|ldx $0a|lda #$0000|sta.l $7e0004,x");
            Code($"ldx {self}|lda {Field("exitCount")}|inc|sta {Field("exitCount")}|dec|asl|asl|clc|adc {Field("exited")}|tax|lda {arg}|sta.l $7e0004,x|{done}:|rts");
            return true;
        }

        // Check the full vertical interval, including removed (zero-height) IDs.
        Require("beq", done);
        Index("top", "$08");
        Code("lda.l $7e0004,x|sta $0c|lda.l $7e0006,x|sta $0e");
        Index("bottom", "$08");
        string occupied = Fresh(), sign = Fresh(), signBottom = Fresh();
        Code($"lda.l $7e0004,x|cmp $0c|bne {occupied}|lda.l $7e0006,x|cmp $0e|beq {done}|{occupied}:");
        Code($"lda.l $7e0004,x|sta $10|lda.l $7e0006,x|sta $12|ldx {self}");
        // Reject lastY >= bottom, or top >= lastY + lastHeight (wrapped as Int32).
        Code($"lda {Field("lastY")}|cmp $10|lda {Field("lastY",2)}|sbc $12|bvc {signBottom}|eor #$8000|{signBottom}:|bpl {done}");
        Code($"lda {Field("lastY")}|clc|adc {Field("lastHeight")}|sta $10|lda {Field("lastY",2)}|adc {Field("lastHeight",2)}|sta $12");
        Code($"lda $0c|cmp $10|lda $0e|sbc $12|bvc {sign}|eor #$8000|{sign}:|bpl {done}");
        Code($"lda {Field("count")}|inc|sta {Field("count")}|tay|dec|asl|asl|clc|adc {Field("active")}|tax|lda {arg}|sta.l $7e0004,x|ldx $0a|tya|sta.l $7e0004,x|{done}:|rts");
        return true;
    }

    // Reuse the camera cursors when moving edges remain on the same side of
    // their boundaries. Only changed horizontal edges need sorted insertion.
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
        // Vertical moves also update the two sorted Y lists in managed Set.
        Code($"ldx $0e|lda.l $7e0004,x|cmp {Arg(3)}"); Need("beq");
        Code("ldx $10|lda.l $7e0004,x|cmp $14"); Need("beq");

        // A move within the same camera boundaries can still overtake neighbors.
        // Reuse the sorted insertion routine without rebuilding the query state.
        Code($"ldx $0e|lda {Arg(3)}|sta.l $7e0004,x|ldx $10|lda $14|sta.l $7e0004,x");
        var move = method.DeclaringType!.GetMethod("MoveEdge", BindingFlags.Static | BindingFlags.NonPublic)!;
        var target = Register(move);
        calls[method].Add(move);
        string Slot(int i) => Hex(target.Base + i * 4);
        void Move(string order, string index, string edges, bool right)
        {
            string done = Fresh();
            Code($"lda {Arg(2)}");
            if (right) Code($"clc|adc {Arg(4)}");
            Code($"sta {Slot(4)}|stz {Hex(target.Base+18)}|ldx {Arg(0)}|lda {Field(edges)}|sta {Slot(2)}|lda {Arg(1)}|asl|asl|clc|adc {Slot(2)}|tax|lda.l $7e0004,x|cmp {Slot(4)}|beq {done}");
            Code($"ldx {Arg(0)}|lda {Field(order)}|sta {Slot(0)}|lda {Field(index)}|sta {Slot(1)}|lda {Arg(1)}|sta {Slot(3)}|lda {Field("total")}|sta {Slot(5)}|jsr {Name(move)}|{done}:");
        }
        Move("starts", "startIndex", "left", false);
        Move("ends", "endIndex", "right", true);
        Code("rts");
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
        string crossing = Fresh();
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
            Require(previous == start ? "bcc" : "bcs", crossing);
            rom.Label(pass);
        }
        CheckNextEdge(false, true);
        CheckNextEdge(false, false);
        Code($"jmp {success}|{backward}:");
        CheckNextEdge(true, true);
        CheckNextEdge(true, false);
        rom.Label(success);
        Code($"ldx {Arg(0)}|lda {Arg(1)}|sta.l {Field("lastX")}|lda #$0000|sta.l {Field("exitCount")}|sta.l {Field("exitCount", 2)}|rts");
        // A crossed edge in an overlapping window only needs the existing
        // scroll traversal. Disjoint windows keep the normal rebuild path.
        rom.Label(crossing);
        Code($"ldx {Arg(0)}|lda $08|cmp {Field("lastX")}"); Need("bne"); Need("bcs");
        Code($"lda {Field("lastX")}|clc|adc {Arg(3)}"); Need("bcc");
        Code($"cmp {Arg(1)}"); Need("bne"); Need("bcs");
        var scroll = method.DeclaringType!.GetMethod("Scroll", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var target = Register(scroll);
        calls[method].Add(scroll);
        Code($"lda #$0000|sta {Field("exitCount")}|sta {Field("exitCount", 2)}|stx {Hex(target.Base)}|stz {Hex(target.Base+2)}");
        Code($"lda {Arg(1)}|sta {Hex(target.Base+4)}|stz {Hex(target.Base+6)}|lda $08|sta {Hex(target.Base+8)}|stz {Hex(target.Base+10)}|jsr {Name(scroll)}");
        Code($"ldx {Arg(0)}|lda {Arg(1)}|sta {Field("lastX")}|rts");
        rom.Label(fallback);
    }
}
