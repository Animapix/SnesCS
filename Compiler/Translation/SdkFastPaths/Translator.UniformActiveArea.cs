// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // SetActiveArea keeps the 32-bit window bounds, the cursors and the binary search in its frame.
    const int UniformAreaLocals = 16;

    static bool UsesNativeUniformArea(MethodBase m) =>
        m.DeclaringType!.FullName == "SuperNes.UniformActiveArea" && !m.IsStatic && m.Name == "SetActiveArea";

    // UniformActiveArea.Set, Remove and SetActiveArea (see SDK/Gameplay/UniformActiveArea.cs) in 65816 code,
    // with the same results as their C# bodies. The record of an ID is 8 ints in the objects array, at
    // objects + 32 * id: left, top, index in xs, index in ys, active slot + 1, dirty link, listed, registered.
    // The receiver is at f.Base and the arguments follow, four bytes each.
    bool EmitUniformArea(MethodBase m, Frame f)
    {
        if (m.Name is not ("Set" or "Remove" or "SetActiveArea")) return false;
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
        const int MinX = 0, MaxX = 1, MinY = 2, MaxY = 3, OldMinX = 4, OldMaxX = 5, OldMinY = 6, OldMaxY = 7;
        const int XLow = 8, XHigh = 9, YLow = 10, YHigh = 11, Index = 12, Low = 13, High = 14;
        string update = Fresh(), hide = Fresh(), prune = Fresh(), clearDirty = Fresh(), validate = Fresh(), finish = Fresh();
        string[] names = ["minX", "maxX", "minY", "maxY", "xLow", "xHigh", "yLow", "yHigh"];

        Code($"ldx {self}");
        Require("bne");
        // The same window with no moved object: nothing changes.
        string newWindow = Fresh();
        Code($"lda.l {Field("valid")}|and #$00ff|beq {newWindow}|lda.l {Field("dirty")}|bne {newWindow}");
        foreach (var (arg, last) in new[] { (1, "lastX"), (2, "lastY"), (3, "lastWidth"), (4, "lastHeight") })
            Code($"lda {Arg(arg)}|cmp.l {Field(last)}|bne {newWindow}|lda {Arg(arg, 2)}|cmp.l {Field(last, 2)}|bne {newWindow}");
        Code($"lda #$0000|sta.l {Field("exitCount")}|sta.l {Field("exitCount", 2)}|rts");
        Code($"{newWindow}:|lda.l {Field("xs")}|sta $0c|lda.l {Field("ys")}|sta $18|lda.l {Field("objects")}|sta $0e|lda.l {Field("active")}|sta $10");
        Code($"lda.l {Field("exited")}|sta $12|lda.l {Field("count")}|sta $14|stz $16|lda.l {Field("total")}|sta $1a");
        for (int k = 0; k < 4; k++)
            Code($"lda.l {Field(names[k])}|sta {L(OldMinX + k)}|lda.l {Field(names[k], 2)}|sta {L(OldMinX + k, 2)}");
        for (int k = 4; k < 8; k++) Code($"lda.l {Field(names[k])}|sta {L(XLow + k - 4)}");

        // An empty window gives an empty range, and every active object leaves.
        string window = Fresh(), empty = Fresh();
        Code($"lda {Arg(3, 2)}|bmi {empty}|ora {Arg(3)}|beq {empty}|lda {Arg(4, 2)}|bmi {empty}|ora {Arg(4)}|bne {window}");
        Code($"{empty}:|lda #$0001|sta {L(MinX)}|stz {L(MinX, 2)}|stz {L(MaxX)}|stz {L(MaxX, 2)}");
        for (int k = 2; k < 4; k++) Code($"lda {L(OldMinX + k)}|sta {L(k)}|lda {L(OldMinX + k, 2)}|sta {L(k, 2)}");
        Code($"jsr.local {clearDirty}|jsr.local {prune}|ldx {self}|sep #$20|lda #$00|sta.l {Field("valid")}|rep #$20|jmp {finish}");

        // minX = x - objectWidth + 1, maxX = x + width - 1, and the same on y.
        Code($"{window}:");
        foreach (var (arg, size, objectSize, min, max) in new[] { (1, 3, "objectWidth", MinX, MaxX), (2, 4, "objectHeight", MinY, MaxY) })
        {
            Code($"ldx {self}|lda {Arg(arg)}|sec|sbc.l {Field(objectSize)}|sta $06|lda {Arg(arg, 2)}|sbc.l {Field(objectSize, 2)}|sta $08");
            Code($"lda $06|clc|adc #$0001|sta {L(min)}|lda $08|adc #$0000|sta {L(min, 2)}");
            Code($"lda {Arg(arg)}|clc|adc {Arg(size)}|sta $06|lda {Arg(arg, 2)}|adc {Arg(size, 2)}|sta $08");
            Code($"lda $06|sec|sbc #$0001|sta {L(max)}|lda $08|sbc #$0000|sta {L(max, 2)}");
        }
        // Scroll when the previous window is valid, has the same size and overlaps the new one.
        string rebuild = Fresh(), scroll = Fresh();
        Code($"ldx {self}|lda.l {Field("valid")}|and #$00ff");
        Require("bne", rebuild);
        foreach (var (min, max, oldMin, oldMax) in new[] { (MinX, MaxX, OldMinX, OldMaxX), (MinY, MaxY, OldMinY, OldMaxY) })
        {
            Code($"lda {L(max)}|sec|sbc {L(min)}|sta $06|lda {L(max, 2)}|sbc {L(min, 2)}|sta $08");
            Code($"lda {L(oldMax)}|sec|sbc {L(oldMin)}|sta $0a|lda {L(oldMax, 2)}|sbc {L(oldMin, 2)}|cmp $08");
            Require("beq", rebuild);
            Code("lda $0a|cmp $06");
            Require("beq", rebuild);
            // Overlap: neither oldMax < min nor max < oldMin.
            Less(L(oldMax), L(oldMax, 2), L(min), L(min, 2));
            Require("bpl", rebuild);
            Less(L(max), L(max, 2), L(oldMin), L(oldMin, 2));
            Require("bpl", rebuild);
        }
        Code($"jmp {scroll}");

        // Rebuild: forget the moved objects, test the active ones, find the cursors, then read the narrower band.
        Code($"{rebuild}:|jsr.local {clearDirty}|jsr.local {prune}");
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
        foreach (var (low, high, list, label) in new[] { (XLow, XHigh, "$0c", ""), (YLow, YHigh, "$18", useY) })
        {
            string loop = Fresh();
            if (label != "") Code($"{label}:");
            Code($"lda {L(low)}|sta {L(Index)}");
            Code($"{loop}:|lda {L(Index)}|cmp {L(high)}");
            Require("bcc", validate);
            Code($"asl|asl|clc|adc {list}|tax|lda.l {Element}|jsr.local {update}|inc {L(Index)}|bra {loop}");
        }

        // Scroll: the moved objects, then the objects whose edges the window crossed.
        string dirtyLoop = Fresh(), dirtyDone = Fresh();
        Code($"{scroll}:|ldx {self}|lda.l {Field("dirty")}|sta $00|lda #$0000|sta.l {Field("dirty")}|sta.l {Field("dirty", 2)}");
        Code($"{dirtyLoop}:|lda $00|beq {dirtyDone}|dec|pha|{RecordOfA}|lda.l {R(Dirty)}|dec|sta $00|lda #$0000|sta.l {R(Dirty)}");
        Code($"pla|jsr.local {update}|bra {dirtyLoop}|{dirtyDone}:");
        // Each loop moves a cursor while the key next to it is on the wrong side of the bound.
        void CursorLoop(int cursor, string list, int key, int bound, bool forward, bool keyFirst, bool whileLess, string action)
        {
            string loop = Fresh(), done = Fresh();
            Code(forward ? $"{loop}:|lda {L(cursor)}|cmp $1a|bcs {done}" : $"{loop}:|lda {L(cursor)}|beq {done}|dec");
            Code($"asl|asl|clc|adc {list}|tax|lda.l {Element}|sta $00|{RecordOfA}");
            if (keyFirst) Less(R(key), R(key, 2), L(bound), L(bound, 2));
            else Less(L(bound), L(bound, 2), R(key), R(key, 2));
            Code(whileLess ? $"bpl {done}" : $"bmi {done}");
            Code($"{(forward ? "inc" : "dec")} {L(cursor)}|lda $00|jsr.local {action}|bra {loop}|{done}:");
        }
        // A window moving forward on an axis only advances its cursors, a window moving back only retreats them.
        foreach (var (low, high, list, key, min, max, oldMin) in new[] { (XLow, XHigh, "$0c", Left, MinX, MaxX, OldMinX),
            (YLow, YHigh, "$18", Top, MinY, MaxY, OldMinY) })
        {
            string moved = Fresh(), backward = Fresh(), axisDone = Fresh();
            Code($"lda {L(min)}|cmp {L(oldMin)}|bne {moved}|lda {L(min, 2)}|cmp {L(oldMin, 2)}");
            Require("bne", axisDone);
            Code($"{moved}:");
            Less(L(min), L(min, 2), L(oldMin), L(oldMin, 2));
            Require("bpl", backward);
            CursorLoop(low, list, key, min, true, true, true, hide);       // key < min: leaving at the low side
            CursorLoop(high, list, key, max, true, false, false, update);  // key <= max: entering at the high side
            Code($"jmp {axisDone}|{backward}:");
            CursorLoop(low, list, key, min, false, true, false, update);   // key >= min: entering at the low side
            CursorLoop(high, list, key, max, false, false, true, hide);    // key > max: leaving at the high side
            Code($"{axisDone}:");
        }

        // Save the window, the cursors and the counts.
        Code($"{validate}:|ldx {self}|sep #$20|lda #$01|sta.l {Field("valid")}|rep #$20");
        foreach (var (arg, last) in new[] { (1, "lastX"), (2, "lastY"), (3, "lastWidth"), (4, "lastHeight") })
            Code($"lda {Arg(arg)}|sta.l {Field(last)}|lda {Arg(arg, 2)}|sta.l {Field(last, 2)}");
        Code($"{finish}:|ldx {self}");
        for (int k = 0; k < 4; k++)
            Code($"lda {L(k)}|sta.l {Field(names[k])}|lda {L(k, 2)}|sta.l {Field(names[k], 2)}");
        for (int k = 4; k < 8; k++) Code($"lda {L(XLow + k - 4)}|sta.l {Field(names[k])}");
        Code($"lda $14|sta.l {Field("count")}|lda $16|sta.l {Field("exitCount")}|lda #$0000|sta.l {Field("count", 2)}|sta.l {Field("exitCount", 2)}|rts");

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
        string hidden = Fresh(), keep = Fresh(), lastId = Fresh();
        // An ID whose corner the window just left on one axis is hidden without further tests.
        Code($"{hide}:|sta $1c|{RecordOfA}|stx $02|jmp {hidden}");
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
        Code($"lda.l {R(Slot)}|bne {keep}|lda $14|inc|sta.l {R(Slot)}|dec|asl|asl|clc|adc $10|tax");
        Code($"lda $1c|sta.l {Element}|lda #$0000|sta.l {ElementHigh}|inc $14|{keep}:|rts.local");
        // Hidden: move the last active ID into the slot and list the exit.
        Code($"{hidden}:|lda.l {R(Slot)}|beq {keep}|sta $06|lda #$0000|sta.l {R(Slot)}|dec $14");
        Code($"lda $14|asl|asl|clc|adc $10|tax|lda.l {Element}|sta $08");
        Code($"lda $06|dec|asl|asl|clc|adc $10|tax|lda $08|sta.l {Element}");
        Code($"lda $08|cmp $1c|beq {lastId}|{RecordOfA}|lda $06|sta.l {R(Slot)}");
        Code($"{lastId}:|lda $16|asl|asl|clc|adc $12|tax|lda $1c|sta.l {Element}|lda #$0000|sta.l {ElementHigh}|inc $16|rts.local");
        return true;
    }
}
