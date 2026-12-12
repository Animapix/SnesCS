// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // SetActiveArea keeps the 32-bit window bounds, the cursors and the binary search in its frame.
    const int UniformAreaLocals = 16;

    static bool UsesNativeUniformArea(MethodBase m) =>
        m.DeclaringType!.FullName == "SuperNes.UniformActiveArea" && !m.IsStatic && m.Name == "SetActiveArea";

    // Whether the program builds an area in grid mode. Only then do Set and SetActiveArea test the grid flag, so the
    // other games keep the code and the timing of exact areas. Both translations must emit the same labels: the
    // second one reuses the label positions of the first, so the answer comes from the IL, not from what was reached.
    bool? uniformGrid;
    bool UniformGridCode => uniformGrid ??= FindUniformGrid();
    bool FindUniformGrid()
    {
        var grid = assembly.GetType("SuperNes.UniformActiveArea")?.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 5);
        if (grid == null) return false;
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var type in assembly.GetTypes())
            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
                if (method.GetMethodBody()?.GetILAsByteArray() is byte[] il && SourceLocations.Creates(method, il, grid)) return true;
        return false;
    }

    // UniformActiveArea.Set, Remove and SetActiveArea (see SDK/Gameplay/UniformActiveArea.cs) in 65816 code,
    // with the same results as their C# bodies. The record of an ID is 8 ints in the objects array, at
    // objects + 32 * id: left, top, index in xs, index in ys, active slot + 1, dirty link, listed, registered.
    // The receiver is at f.Base and the arguments follow, four bytes each.
    bool EmitUniformArea(MethodBase m, Frame f)
    {
        if (m.Name is not ("Set" or "Remove" or "SetActiveArea")) return false;
        bool gridCode = UniformGridCode;
        var fields = Fields(m.DeclaringType!);
        string Field(string name, int extra = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new NotSupportedException($"UniformActiveArea has no field {name}.");
            return "$" + (0x7e0000 + 4 * index + extra).ToString("x6") + ",x";
        }
        string Arg(int i, int extra = 0) => Hex(f.Base + 4 * i + extra);
        const int Left = 0, Top = 1, XIndex = 2, YIndex = 3, Slot = 4, Dirty = 5, Listed = 6, Registered = 7;
        // A record field with X = objects + 32 * id.
        string R(int k, int extra = 0) => "$" + (0x7e0004 + 4 * k + extra).ToString("x6") + ",x";
        // An array element with X = array + 4 * index.
        const string Element = "$7e0004,x", ElementHigh = "$7e0006,x";
        const string RecordOfA = "asl|asl|asl|asl|asl|clc|adc $0e|tax";
        string self = Arg(0);
        // Signed 32-bit a < b, each given as low and high operands: leaves N set when true.
        static string Op(string op, string operand) => operand.StartsWith("$7e") ? $"{op}.l {operand}" : $"{op} {operand}";
        void Less(string aLow, string aHigh, string bLow, string bHigh)
        {
            string ok = Fresh();
            Code($"{Op("lda", aLow)}|{Op("cmp", bLow)}|{Op("lda", aHigh)}|{Op("sbc", bHigh)}|bvc {ok}|eor #$8000|{ok}:");
        }
        // Queues the ID of the record in $02 once; idPlusOne is an operand holding ID + 1.
        void MarkDirty(string idPlusOne)
        {
            string queued = Fresh();
            Code($"lda.l {R(Dirty)}|bne {queued}|ldx {self}|lda.l {Field("dirty")}|inc|ldx $02|sta.l {R(Dirty)}");
            Code($"ldx {self}|lda {idPlusOne}|sta.l {Field("dirty")}|lda #$0000|sta.l {Field("dirty", 2)}|ldx $02|{queued}:");
        }

        if (m.Name is "Set" or "Remove")
        {
            // Direct page: $00 neighbor, $02 record, $0c ID, $06 index, $08 list, $0a ID + 1, $0e objects,
            // $10-$1e the window bounds, then $10/$12 the sorted value and $14 the list length.
            bool set = m.Name == "Set";
            string done = Fresh();
            Code($"ldx {self}");
            Require("bne");
            Code($"lda {Arg(1, 2)}");
            Require("beq", done);
            Code($"lda {Arg(1)}|cmp.l {Field("capacity")}");
            Require("bcc", done);
            if (set && gridCode)
            {
                // Grid mode: round the position down to its cell. X = this.
                string exact = Fresh();
                Code($"lda.l {Field("grid")}|and #$00ff|beq {exact}");
                foreach (var (arg, mask) in new[] { (2, "cellMaskX"), (3, "cellMaskY") })
                    Code($"lda {Arg(arg)}|and.l {Field(mask)}|sta {Arg(arg)}|lda {Arg(arg, 2)}|and.l {Field(mask, 2)}|sta {Arg(arg, 2)}");
                Code($"{exact}:");
            }
            Code($"lda.l {Field("objects")}|sta $0e|lda {Arg(1)}|sta $0c|inc|sta $0a|lda $0c|{RecordOfA}|stx $02");
            if (!set)
            {
                Code($"lda.l {R(Registered)}");
                Require("bne", done);
                Code($"lda #$0000|sta.l {R(Registered)}");
                MarkDirty("$0a");
                Code($"{done}:|rts");
                return true;
            }
            // Same position: nothing changes.
            string changed = Fresh();
            Code($"lda.l {R(Registered)}|beq {changed}");
            Code($"lda.l {R(Left)}|cmp {Arg(2)}|bne {changed}|lda.l {R(Left, 2)}|cmp {Arg(2, 2)}|bne {changed}");
            Code($"lda.l {R(Top)}|cmp {Arg(3)}|bne {changed}|lda.l {R(Top, 2)}|cmp {Arg(3, 2)}");
            Require("bne", done);
            Code($"{changed}:");
            // Cursors of the latest window: count the new position, uncount the old one.
            string noCursors = Fresh();
            Code($"ldx {self}|lda.l {Field("valid")}|and #$00ff");
            Require("bne", noCursors);
            string[] bounds = ["minX", "maxX", "minY", "maxY"];
            for (int k = 0; k < 4; k++) Code($"lda.l {Field(bounds[k])}|sta ${0x10 + 4 * k:x2}|lda.l {Field(bounds[k], 2)}|sta ${0x12 + 4 * k:x2}");
            // key < min moves the low cursor, key <= max (not max < key) the high one.
            void Count(string low, string high, int min, string lowCursor, string highCursor, string step)
            {
                string notBelow = Fresh(), above = Fresh();
                Less(low, high, $"${min:x2}", $"${min + 2:x2}");
                Code($"bpl {notBelow}|ldx {self}|lda.l {Field(lowCursor)}|{step}|sta.l {Field(lowCursor)}|{notBelow}:");
                Less($"${min + 4:x2}", $"${min + 6:x2}", low, high);
                Code($"bmi {above}|ldx {self}|lda.l {Field(highCursor)}|{step}|sta.l {Field(highCursor)}|{above}:");
            }
            Count(Arg(2), Arg(2, 2), 0x10, "xLow", "xHigh", "inc");
            Count(Arg(3), Arg(3, 2), 0x18, "yLow", "yHigh", "inc");
            Code($"ldx $02|lda.l {R(Listed)}");
            Require("bne", noCursors);
            // The old corner, uncounted. Less reads it from the direct page.
            Code($"lda.l {R(Left)}|sta $00|lda.l {R(Left, 2)}|sta $06");
            Count("$00", "$06", 0x10, "xLow", "xHigh", "dec");
            Code($"ldx $02|lda.l {R(Top)}|sta $00|lda.l {R(Top, 2)}|sta $06");
            Count("$00", "$06", 0x18, "yLow", "yHigh", "dec");
            Code($"{noCursors}:|ldx $02");
            // A new ID starts at the end of both lists.
            string listed = Fresh();
            Code($"lda.l {R(Listed)}|bne {listed}|lda #$0001|sta.l {R(Listed)}");
            Code($"ldx {self}|lda.l {Field("total")}|inc|sta.l {Field("total")}|dec|sta $06");
            Code($"ldx $02|sta.l {R(XIndex)}|sta.l {R(YIndex)}");
            Code($"ldx {self}|lda $06|asl|asl|clc|adc.l {Field("xs")}|tax|lda $0c|sta.l {Element}");
            Code($"ldx {self}|lda $06|asl|asl|clc|adc.l {Field("ys")}|tax|lda $0c|sta.l {Element}|ldx $02");
            Code($"{listed}:|lda {Arg(2)}|sta.l {R(Left)}|lda {Arg(2, 2)}|sta.l {R(Left, 2)}");
            Code($"lda {Arg(3)}|sta.l {R(Top)}|lda {Arg(3, 2)}|sta.l {R(Top, 2)}|lda #$0001|sta.l {R(Registered)}");
            MarkDirty("$0a");
            Code($"ldx {self}|lda.l {Field("total")}|sta $14");
            // Sift in each list: an object that moves a little passes only a few neighbors.
            foreach (var (list, index, key) in new[] { ("xs", XIndex, Left), ("ys", YIndex, Top) })
            {
                string down = Fresh(), up = Fresh(), place = Fresh();
                Code($"ldx {self}|lda.l {Field(list)}|sta $08|ldx $02");
                Code($"lda.l {R(index)}|sta $06|lda.l {R(key)}|sta $10|lda.l {R(key, 2)}|sta $12");
                // While the previous key is above the value, move that neighbor up one place.
                Code($"{down}:|lda $06|beq {up}|dec|asl|asl|clc|adc $08|tax|lda.l {Element}|sta $00|{RecordOfA}");
                Less("$10", "$12", R(key), R(key, 2));
                Code($"bpl {up}|lda $06|sta.l {R(index)}|asl|asl|clc|adc $08|tax|lda $00|sta.l {Element}|dec $06|bra {down}");
                // While the next key is below the value, move that neighbor down one place.
                Code($"{up}:|lda $06|inc|cmp $14|bcs {place}|asl|asl|clc|adc $08|tax|lda.l {Element}|sta $00|{RecordOfA}");
                Less(R(key), R(key, 2), "$10", "$12");
                Code($"bpl {place}|lda $06|sta.l {R(index)}|asl|asl|clc|adc $08|tax|lda $00|sta.l {Element}|inc $06|bra {up}");
                Code($"{place}:|lda $06|asl|asl|clc|adc $08|tax|lda $0c|sta.l {Element}|ldx $02|lda $06|sta.l {R(index)}");
            }
            Code($"{done}:|rts");
            return true;
        }

        // SetActiveArea. Direct page: $00 ID, $02 record, $1c ID in Update, $06-$0a scratch, $0c xs, $0e objects,
        // $10 active list, $12 exited list, $14 count, $16 exit count, $18 ys, $1a listed objects.
        string L(int k, int extra = 0) => Hex(f.Base + 4 * (f.Args + k) + extra);
        // DirX and DirY: 0 when the window keeps its position on the axis, 1 when it moves forward, -1 back.
        const int MinX = 0, MaxX = 1, MinY = 2, MaxY = 3, DirX = 4, DirY = 5;
        const int XLow = 8, XHigh = 9, YLow = 10, YHigh = 11, Index = 12, Low = 13, High = 14;
        string update = Fresh(), shown = Fresh(), hidden = Fresh(), prune = Fresh(), clearDirty = Fresh(), validate = Fresh(), finish = Fresh();
        string zoneX = Fresh(), zoneY = Fresh(), counts = Fresh(), classified = Fresh();
        string[] names = ["minX", "maxX", "minY", "maxY", "xLow", "xHigh", "yLow", "yHigh"];

        Code($"ldx {self}");
        Require("bne");
        // The same window with no moved object: nothing changes.
        string newWindow = Fresh(), unchanged = Fresh(), fresh = Fresh(), scroll = Fresh();
        if (!gridCode)
        {
            Code($"lda.l {Field("valid")}|and #$00ff|beq {newWindow}|lda.l {Field("dirty")}|bne {newWindow}");
            foreach (var (arg, last) in new[] { (1, "lastX"), (2, "lastY"), (3, "lastWidth"), (4, "lastHeight") })
                Code($"lda {Arg(arg)}|cmp.l {Field(last)}|bne {newWindow}|lda {Arg(arg, 2)}|cmp.l {Field(last, 2)}|bne {newWindow}");
            Code($"lda #$0000|sta.l {Field("exitCount")}|sta.l {Field("exitCount", 2)}|rts");
        }
        else
        {
            // Grid code: with a valid window of the same size, each axis is classified once. It keeps the latest
            // computed position (0) when the window has not moved on it, or when the area is in grid mode and the
            // window stays in the zone of that axis: its edges stay in their cells and cross no object. Otherwise 1.
            string movedOnly = Fresh(), scrollEntry = Fresh();
            Code($"lda.l {Field("valid")}|and #$00ff");
            Require("bne", newWindow);
            foreach (var (arg, last) in new[] { (3, "lastWidth"), (4, "lastHeight") })
            {
                Code($"lda {Arg(arg)}|cmp.l {Field(last)}");
                Require("beq", newWindow);
                Code($"lda {Arg(arg, 2)}|cmp.l {Field(last, 2)}");
                Require("beq", newWindow);
            }
            foreach (var (arg, last, zoneMin, zoneMax, dir) in new[] { (1, "lastX", "zoneMinX", "zoneMaxX", DirX), (2, "lastY", "zoneMinY", "zoneMaxY", DirY) })
            {
                string shiftedAxis = Fresh(), stay = Fresh(), moves = Fresh(), stored = Fresh();
                Code($"lda {Arg(arg)}|cmp.l {Field(last)}|bne {shiftedAxis}|lda {Arg(arg, 2)}|cmp.l {Field(last, 2)}|beq {stay}");
                Code($"{shiftedAxis}:|lda.l {Field("grid")}|and #$00ff|beq {moves}");
                Less(Arg(arg), Arg(arg, 2), Field(zoneMin), Field(zoneMin, 2));
                Code($"bmi {moves}");
                Less(Field(zoneMax), Field(zoneMax, 2), Arg(arg), Arg(arg, 2));
                Code($"bmi {moves}|{stay}:|lda #$0000|bra {stored}|{moves}:|lda #$0001|{stored}:|sta {L(dir)}");
            }
            Code($"lda {L(DirX)}|ora {L(DirY)}");
            Require("beq", scrollEntry);
            Code($"lda.l {Field("dirty")}|bne {movedOnly}");
            Code($"{unchanged}:|lda #$0000|sta.l {Field("exitCount")}|sta.l {Field("exitCount", 2)}|rts");
            // Moved objects in a window that keeps its cells: their corners are on the grid too, so the latest
            // computed window gives them the same answer. Only they are tested.
            string movedLoop = Fresh(), movedDone = Fresh();
            Code($"{movedOnly}:|lda.l {Field("objects")}|sta $0e|lda.l {Field("active")}|sta $10|lda.l {Field("exited")}|sta $12|lda.l {Field("count")}|sta $14|stz $16");
            for (int k = 0; k < 4; k++) Code($"lda.l {Field(names[k])}|sta {L(k)}|lda.l {Field(names[k], 2)}|sta {L(k, 2)}");
            Code($"lda.l {Field("dirty")}|sta $00|lda #$0000|sta.l {Field("dirty")}|sta.l {Field("dirty", 2)}");
            Code($"{movedLoop}:|lda $00|beq {movedDone}|dec|pha|{RecordOfA}|lda.l {R(Dirty)}|dec|sta $00|lda #$0000|sta.l {R(Dirty)}");
            Code($"pla|jsr.local {update}|bra {movedLoop}|{movedDone}:|ldx {self}|jmp {counts}");
            Code($"{scrollEntry}:|lda.l {Field("xs")}|sta $0c|lda.l {Field("ys")}|sta $18|lda.l {Field("objects")}|sta $0e|lda.l {Field("active")}|sta $10");
            Code($"lda.l {Field("exited")}|sta $12|lda.l {Field("count")}|sta $14|stz $16|lda.l {Field("total")}|sta $1a|jmp {classified}");
        }
        Code($"{newWindow}:|lda.l {Field("xs")}|sta $0c|lda.l {Field("ys")}|sta $18|lda.l {Field("objects")}|sta $0e|lda.l {Field("active")}|sta $10");
        Code($"lda.l {Field("exited")}|sta $12|lda.l {Field("count")}|sta $14|stz $16|lda.l {Field("total")}|sta $1a");

        // An empty window gives an empty range, and every active object leaves. The cursors keep their values:
        // the next query rebuilds them.
        string window = Fresh(), empty = Fresh();
        Code($"lda {Arg(3, 2)}|bmi {empty}|ora {Arg(3)}|beq {empty}|lda {Arg(4, 2)}|bmi {empty}|ora {Arg(4)}|bne {window}");
        Code($"{empty}:|lda #$0001|sta {L(MinX)}|stz {L(MinX, 2)}|stz {L(MaxX)}|stz {L(MaxX, 2)}");
        for (int k = 2; k < 4; k++) Code($"lda.l {Field(names[k])}|sta {L(k)}|lda.l {Field(names[k], 2)}|sta {L(k, 2)}");
        Code($"jsr.local {clearDirty}|jsr.local {prune}|ldx {self}|sep #$20|lda #$00|sta.l {Field("valid")}|rep #$20|jmp {finish}");

        // minX = x - objectWidth + 1, maxX = x + width - 1, and the same on y. X = this.
        void Bounds(int arg, int size, string objectSize, int min, int max)
        {
            string carry = Fresh(), borrow = Fresh();
            Code($"lda {Arg(arg)}|sec|sbc.l {Field(objectSize)}|sta {L(min)}|lda {Arg(arg, 2)}|sbc.l {Field(objectSize, 2)}|sta {L(min, 2)}");
            Code($"inc {L(min)}|bne {carry}|inc {L(min, 2)}|{carry}:");
            Code($"lda {Arg(arg)}|clc|adc {Arg(size)}|sta {L(max)}|lda {Arg(arg, 2)}|adc {Arg(size, 2)}|sta {L(max, 2)}");
            Code($"lda {L(max)}|bne {borrow}|dec {L(max, 2)}|{borrow}:|dec {L(max)}");
        }
        var axes = new[] { (1, 3, "objectWidth", MinX, MaxX, "lastX", DirX, "minX", "maxX"), (2, 4, "objectHeight", MinY, MaxY, "lastY", DirY, "minY", "maxY") };
        // Scroll when the previous window is valid, has the same size and overlaps the new one. The bounds and
        // arguments of the previous window are still in the fields.
        Code($"{window}:");
        if (!gridCode)
        {
            Code($"lda.l {Field("valid")}|and #$00ff");
            Require("bne", fresh);
            foreach (var size in new[] { (3, "lastWidth"), (4, "lastHeight") })
            {
                Code($"lda {Arg(size.Item1)}|cmp.l {Field(size.Item2)}");
                Require("beq", fresh);
                Code($"lda {Arg(size.Item1, 2)}|cmp.l {Field(size.Item2, 2)}");
                Require("beq", fresh);
            }
        }
        // Grid code: a valid window of the same size went to the classified axes, so this one is rebuilt.
        else Code($"jmp {fresh}");
        // On an axis where the window keeps its position, the bounds stay and the windows overlap. Moving forward,
        // they overlap unless oldMax < min, and moving back unless max < oldMin.
        Code($"{classified}:");
        foreach (var (arg, size, objectSize, min, max, last, dir, oldMin, oldMax) in axes)
        {
            string moved = Fresh(), backward = Fresh(), stored = Fresh();
            if (gridCode) Code($"lda {L(dir)}|bne {moved}");
            else Code($"lda {Arg(arg)}|cmp.l {Field(last)}|bne {moved}|lda {Arg(arg, 2)}|cmp.l {Field(last, 2)}|bne {moved}");
            Code($"lda.l {Field(oldMin)}|sta {L(min)}|lda.l {Field(oldMin, 2)}|sta {L(min, 2)}");
            Code($"lda.l {Field(oldMax)}|sta {L(max)}|lda.l {Field(oldMax, 2)}|sta {L(max, 2)}|lda #$0000|jmp {stored}|{moved}:");
            Bounds(arg, size, objectSize, min, max);
            Less(Arg(arg), Arg(arg, 2), Field(last), Field(last, 2));
            Code($"bmi {backward}");
            Less(Field(oldMax), Field(oldMax, 2), L(min), L(min, 2));
            Require("bpl", fresh);
            Code($"lda #$0001|bra {stored}|{backward}:");
            Less(L(max), L(max, 2), Field(oldMin), Field(oldMin, 2));
            Require("bpl", fresh);
            Code($"lda #$ffff|{stored}:|sta {L(dir)}");
        }
        Code($"jmp {scroll}");
        Code($"{fresh}:");
        foreach (var (arg, size, objectSize, min, max, _, _, _, _) in axes) Bounds(arg, size, objectSize, min, max);

        // Rebuild: forget the moved objects, test the active ones, find the cursors, then read the narrower band.
        Code($"jsr.local {clearDirty}|jsr.local {prune}");
        foreach (var (cursor, list, key, bound, atMost) in new[] { (XLow, "$0c", Left, MinX, false), (XHigh, "$0c", Left, MaxX, true),
            (YLow, "$18", Top, MinY, false), (YHigh, "$18", Top, MaxY, true) })
        {
            // Below: count keys < bound. AtMost: count keys <= bound, that is not bound < key.
            string loop = Fresh(), found = Fresh(), lower = Fresh();
            Code($"stz {L(Low)}|lda $1a|sta {L(High)}");
            Code($"{loop}:|lda {L(Low)}|cmp {L(High)}|bcs {found}|clc|adc {L(High)}|lsr|sta $06|asl|asl|clc|adc {list}|tax|lda.l {Element}|{RecordOfA}");
            if (atMost) Less(L(bound), L(bound, 2), R(key), R(key, 2));
            else Less(R(key), R(key, 2), L(bound), L(bound, 2));
            Code(atMost ? $"bmi {lower}" : $"bpl {lower}");
            Code($"lda $06|inc|sta {L(Low)}|bra {loop}|{lower}:|lda $06|sta {L(High)}|bra {loop}");
            Code($"{found}:|lda {L(Low)}|sta {L(cursor)}");
        }
        string useY = Fresh();
        Code($"lda {L(XHigh)}|sec|sbc {L(XLow)}|sta $06|lda {L(YHigh)}|sec|sbc {L(YLow)}|cmp $06|bcc {useY}");
        // The objects of the band are inside the window on its axis: only the other axis is tested.
        foreach (var (low, high, list, label, other, otherMin, otherMax) in new[] { (XLow, XHigh, "$0c", "", Top, MinY, MaxY),
            (YLow, YHigh, "$18", useY, Left, MinX, MaxX) })
        {
            string loop = Fresh(), next = Fresh();
            if (label != "") Code($"{label}:");
            Code($"ldy {L(low)}");
            Code($"{loop}:|cpy {L(high)}");
            Require("bcc", validate);
            Code($"tya|asl|asl|clc|adc {list}|tax|lda.l {Element}|sta $1c|{RecordOfA}|lda.l {R(Registered)}|beq {next}");
            Less(R(other), R(other, 2), L(otherMin), L(otherMin, 2));
            Code($"bmi {next}");
            Less(L(otherMax), L(otherMax, 2), R(other), R(other, 2));
            Code($"bmi {next}|lda.l {R(Slot)}|bne {next}|jsr.local {shown}|{next}:|iny|jmp {loop}");
        }

        // Scroll: the moved objects, then the objects whose edges the window crossed.
        string dirtyLoop = Fresh(), dirtyDone = Fresh();
        Code($"{scroll}:|ldx {self}|lda.l {Field("dirty")}|beq {dirtyDone}|sta $00|lda #$0000|sta.l {Field("dirty")}|sta.l {Field("dirty", 2)}");
        Code($"{dirtyLoop}:|lda $00|beq {dirtyDone}|dec|pha|{RecordOfA}|lda.l {R(Dirty)}|dec|sta $00|lda #$0000|sta.l {R(Dirty)}");
        Code($"pla|jsr.local {update}|bra {dirtyLoop}|{dirtyDone}:");
        // Each loop moves a cursor while the key next to it is on the wrong side of the bound. It leaves the ID
        // in $1c and X on its record. keyFirst tests key < bound, otherwise bound < key.
        // Y holds the cursor during the loop.
        void CursorStep(string loop, string done, int cursor, string list, int key, int bound, bool forward, bool keyFirst, bool whileLess)
        {
            // Forward, the next object is the cursor's element; back, the one before it.
            Code($"ldy {L(cursor)}");
            Code(forward ? $"{loop}:|cpy $1a|bcs {done}|tya|asl|asl|clc|adc {list}|tax|lda.l {Element}"
                : $"{loop}:|tya|beq {done}|asl|asl|clc|adc {list}|tax|lda.l $7e0000,x");
            Code($"sta $1c|{RecordOfA}");
            if (keyFirst) Less(R(key), R(key, 2), L(bound), L(bound, 2));
            else Less(L(bound), L(bound, 2), R(key), R(key, 2));
            Code(whileLess ? $"bpl {done}" : $"bmi {done}");
            Code(forward ? "iny" : "dey");
        }
        void CursorSave(string done, int cursor, string list) => Code($"{done}:|sty {L(cursor)}");
        // An object that the window leaves on one axis is outside: only an active one needs work.
        void Leaving(int cursor, string list, int key, int bound, bool forward, bool keyFirst, bool whileLess)
        {
            string loop = Fresh(), done = Fresh();
            CursorStep(loop, done, cursor, list, key, bound, forward, keyFirst, whileLess);
            Code($"lda.l {R(Slot)}|beq {loop}|jsr.local {hidden}|bra {loop}");
            CursorSave(done, cursor, list);
        }
        // An object that the window reaches on one axis is between both bounds of that axis, because the windows
        // overlap: only the other axis is tested.
        void Entering(int cursor, string list, int key, int bound, bool forward, bool keyFirst, bool whileLess, int other, int otherMin, int otherMax)
        {
            string loop = Fresh(), done = Fresh(), next = Fresh();
            CursorStep(loop, done, cursor, list, key, bound, forward, keyFirst, whileLess);
            Code($"lda.l {R(Registered)}|beq {next}");
            Less(R(other), R(other, 2), L(otherMin), L(otherMin, 2));
            Code($"bmi {next}");
            Less(L(otherMax), L(otherMax, 2), R(other), R(other, 2));
            Code($"bmi {next}|lda.l {R(Slot)}|bne {next}|jsr.local {shown}|{next}:|jmp {loop}");
            CursorSave(done, cursor, list);
        }
        // A window moving forward on an axis only advances its cursors, a window moving back only retreats them.
        foreach (var (low, high, list, key, min, max, dir, other, otherMin, otherMax) in new[] {
            (XLow, XHigh, "$0c", Left, MinX, MaxX, DirX, Top, MinY, MaxY), (YLow, YHigh, "$18", Top, MinY, MaxY, DirY, Left, MinX, MaxX) })
        {
            string backward = Fresh(), axisDone = Fresh();
            Code($"lda {L(dir)}");
            Require("bne", axisDone);
            Code($"ldx {self}|lda.l {Field(names[low - XLow + 4])}|sta {L(low)}|lda.l {Field(names[high - XLow + 4])}|sta {L(high)}|lda {L(dir)}");
            Require("bpl", backward);
            Leaving(low, list, key, min, true, true, true);                                // key < min: leaving at the low side
            Entering(high, list, key, max, true, false, false, other, otherMin, otherMax);  // key <= max: entering at the high side
            Code($"jmp {axisDone}|{backward}:");
            Entering(low, list, key, min, false, true, false, other, otherMin, otherMax);   // key >= min: entering at the low side
            Leaving(high, list, key, max, false, false, true);                              // key > max: leaving at the high side
            Code($"{axisDone}:");
        }
        // A scroll keeps the size and the axes where the window did not move: save the others.
        Code($"ldx {self}");
        foreach (var (dir, arg, last, min, low, zone) in new[] { (DirX, 1, "lastX", 0, 4, zoneX), (DirY, 2, "lastY", 2, 6, zoneY) })
        {
            string same = Fresh();
            Code($"lda {L(dir)}|beq {same}|lda {Arg(arg)}|sta.l {Field(last)}|lda {Arg(arg, 2)}|sta.l {Field(last, 2)}");
            for (int k = min; k < min + 2; k++)
                Code($"lda {L(k)}|sta.l {Field(names[k])}|lda {L(k, 2)}|sta.l {Field(names[k], 2)}");
            for (int k = low; k < low + 2; k++) Code($"lda {L(XLow + k - 4)}|sta.l {Field(names[k])}");
            if (gridCode) Code($"lda.l {Field("grid")}|and #$00ff|beq {same}|jsr.local {zone}");
            Code($"{same}:");
        }
        Code($"jmp {counts}");

        // Save the window, the cursors and the counts. The high words of the counts stay zero.
        Code($"{validate}:|ldx {self}|sep #$20|lda #$01|sta.l {Field("valid")}|rep #$20");
        foreach (var (arg, last) in new[] { (1, "lastX"), (2, "lastY"), (3, "lastWidth"), (4, "lastHeight") })
            Code($"lda {Arg(arg)}|sta.l {Field(last)}|lda {Arg(arg, 2)}|sta.l {Field(last, 2)}");
        for (int k = 4; k < 8; k++) Code($"lda {L(XLow + k - 4)}|sta.l {Field(names[k])}");
        if (gridCode) Code($"lda.l {Field("grid")}|and #$00ff|beq {finish}|jsr.local {zoneX}|jsr.local {zoneY}");
        Code($"{finish}:|ldx {self}");
        for (int k = 0; k < 4; k++)
            Code($"lda {L(k)}|sta.l {Field(names[k])}|lda {L(k, 2)}|sta.l {Field(names[k], 2)}");
        Code($"{counts}:|lda $14|sta.l {Field("count")}|lda $16|sta.l {Field("exitCount")}");
        Code("rts");

        // Grid mode: the zone where the edges of the window stay in the same cells on one axis (FindZone in the
        // C# body). Called in grid mode with X = this after a query that moved the window on that axis; the zone does
        // not depend on the objects. With a cell of c pixels: dA = (x - objectWidth) & (c - 1), dB = (x + width - 1) & (c - 1),
        // so 16-bit values, and the zone is [x - min(dA, dB), x + c - 1 - max(dA, dB)].
        foreach (var (label, arg, size, mask, objectSize, zoneMin, zoneMax) in new[] {
            (zoneX, 1, 3, "cellMaskX", "objectWidth", "zoneMinX", "zoneMaxX"),
            (zoneY, 2, 4, "cellMaskY", "objectHeight", "zoneMinY", "zoneMaxY") })
        {
            if (!gridCode) break;
            string ordered = Fresh();
            Code($"{label}:|lda.l {Field(mask)}|eor #$ffff|sta $08|lda {Arg(arg)}|sec|sbc.l {Field(objectSize)}|and $08|sta $06");
            Code($"lda {Arg(arg)}|clc|adc {Arg(size)}|dec|and $08|sta $0a");
            // $06 = the smaller one, $0a = the larger one.
            Code($"cmp $06|bcs {ordered}|ldy $06|sta $06|sty $0a|{ordered}:");
            Code($"lda {Arg(arg)}|sec|sbc $06|sta.l {Field(zoneMin)}|lda {Arg(arg, 2)}|sbc #$0000|sta.l {Field(zoneMin, 2)}");
            Code($"lda $08|sec|sbc $0a|clc|adc {Arg(arg)}|sta.l {Field(zoneMax)}|lda {Arg(arg, 2)}|adc #$0000|sta.l {Field(zoneMax, 2)}|rts.local");
        }

        // Empties the list of moved objects.
        string clear = Fresh(), cleared = Fresh();
        Code($"{clearDirty}:|ldx {self}|lda.l {Field("dirty")}|sta $00|lda #$0000|sta.l {Field("dirty")}|sta.l {Field("dirty", 2)}");
        Code($"{clear}:|lda $00|beq {cleared}|dec|{RecordOfA}|lda.l {R(Dirty)}|dec|sta $00|lda #$0000|sta.l {R(Dirty)}|bra {clear}");
        Code($"{cleared}:|rts.local");

        // Tests the active IDs from the last one: a removal moves an ID already tested.
        string pruneLoop = Fresh(), pruned = Fresh();
        Code($"{prune}:|lda $14|sta {L(Index)}");
        Code($"{pruneLoop}:|lda {L(Index)}|beq {pruned}|dec|sta {L(Index)}|asl|asl|clc|adc $10|tax|lda.l {Element}|jsr.local {update}|bra {pruneLoop}");
        Code($"{pruned}:|rts.local");

        // A = ID: activates or deactivates it for the window MinX..MaxY. Uses $02-$0a and X.
        string keep = Fresh(), lastId = Fresh();
        Code($"{update}:|sta $1c|{RecordOfA}|stx $02");
        Code($"lda.l {R(Registered)}");
        Require("bne", hidden);
        foreach (var (k, min, max) in new[] { (Left, MinX, MaxX), (Top, MinY, MaxY) })
        {
            Less(R(k), R(k, 2), L(min), L(min, 2));
            Require("bpl", hidden);
            Less(L(max), L(max, 2), R(k), R(k, 2));
            Require("bpl", hidden);
        }
        // Visible: append to the active list unless already there.
        // With A = the new count, X = list + 4 * count addresses the last element at $7e0000,x.
        Code($"lda.l {R(Slot)}|bne {keep}|{shown}:|lda $14|inc|sta $14|sta.l {R(Slot)}|asl|asl|clc|adc $10|tax");
        Code($"lda $1c|sta.l $7e0000,x|{keep}:|rts.local");
        // Hidden: move the last active ID into the slot and list the exit.
        Code($"{hidden}:|lda.l {R(Slot)}|beq {keep}|sta $06|lda #$0000|sta.l {R(Slot)}|lda $14|dec|sta $14");
        Code($"asl|asl|clc|adc $10|tax|lda.l {Element}|sta $08");
        Code($"lda $06|asl|asl|clc|adc $10|tax|lda $08|sta.l $7e0000,x");
        Code($"cmp $1c|beq {lastId}|{RecordOfA}|lda $06|sta.l {R(Slot)}");
        Code($"{lastId}:|lda $16|asl|asl|clc|adc $12|tax|lda $1c|sta.l {Element}|inc $16|rts.local");
        return true;
    }
}
