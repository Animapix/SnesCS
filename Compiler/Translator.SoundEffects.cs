// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // Keep references to the two SDK-owned slots so Stop and the managed fallback
    // see exactly the same state. X indexes the slot currently being inspected.
    bool EmitDualEffects(MethodBase method, Frame frame)
    {
        Type owner = method.DeclaringType!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var firstField = owner.GetField("first", flags);
        var secondField = owner.GetField("second", flags);
        var preference = owner.GetField("preferSecond", flags);
        if (firstField == null || secondField?.FieldType != firstField.FieldType ||
            preference?.FieldType != typeof(bool)) return false;
        var fields = Fields(firstField.FieldType);
        int Offset(string name, Type type) =>
            Array.FindIndex(fields, field => field.Name == name && field.FieldType == type) * 4;
        int queued = Offset("Queued", typeof(bool)), priority = Offset("Priority", typeof(int));
        int remaining = Offset("Remaining", typeof(int)), instrument = Offset("Instrument", typeof(int));
        int pitch = Offset("Pitch", typeof(int)), volume = Offset("Volume", typeof(int));
        if (new[] { queued, priority, remaining, instrument, pitch, volume }.Any(i => i < 0)) return false;
        int first = StaticAddress(firstField), second = StaticAddress(secondField!), prefer = StaticAddress(preference);
        string Slot(int offset) => $"${0x7e0000 + offset:x6},x";
        if (method.Name == "Update")
        {
            void Advance(int reference, int voice)
            {
                string play = Fresh(), low = Fresh(), done = Fresh();
                Code($"ldx {Hex(reference)}|lda.l {Slot(queued)}|bne {play}|lda.l {Slot(remaining+2)}|ora.l {Slot(remaining)}|beq {done}");
                Code($"lda.l {Slot(remaining)}|bne {low}|lda.l {Slot(remaining+2)}|dec|sta.l {Slot(remaining+2)}|lda #$0000|{low}:|dec|sta.l {Slot(remaining)}|bra {done}");
                Code($"{play}:|lda #$0000|sta.l {Slot(queued)}|lda #${voice:x4}|sta $10|lda.l {Slot(instrument)}|sta $14|lda.l {Slot(pitch)}|sta $18|lda.l {Slot(volume)}|sta $1c|ldx #$0010|jsr {PlayVoiceRoutine}|{done}:");
            }
            Advance(first, 7);
            Advance(second, 6);
            Code("rts");
            return true;
        }

        int arg = frame.Base;
        string firstFree = Fresh(), selected = Fresh(), useFirst = Fresh(), useSecond = Fresh();
        string bothBusy = Fresh(), compareRequest = Fresh(), diff = Fresh(), sign = Fresh(), accept = Fresh();
        // Negative protection is normalized to zero on entry. Test all 32 bits.
        void TestBusy(int reference) =>
            Code($"ldx {Hex(reference)}|lda.l {Slot(queued)}|ora.l {Slot(remaining)}|ora.l {Slot(remaining+2)}");
        TestBusy(first);
        Code($"beq {firstFree}");
        TestBusy(second);
        Code($"bne {bothBusy}|bra {useSecond}|{firstFree}:");
        TestBusy(second);
        Code($"bne {useFirst}|lda {Hex(prefer)}|bne {useSecond}|{useFirst}:|ldx {Hex(first)}|bra {selected}|{useSecond}:|ldx {Hex(second)}|bra {selected}");

        // Both occupied: use the lower signed priority, breaking ties in favour
        // of retaining the older request. Only a strictly higher request wins.
        Code($"{bothBusy}:|lda.l {Slot(priority)}|sta $10|lda.l {Slot(priority+2)}|sta $12|ldx {Hex(first)}");
        Code($"lda.l {Slot(priority+2)}|cmp $12|bne {diff}|lda.l {Slot(priority)}|cmp $10|bne {diff}|lda {Hex(prefer)}|bne {compareRequest}|ldx {Hex(second)}|bra {compareRequest}");
        Code($"{diff}:|lda.l {Slot(priority)}|cmp $10|lda.l {Slot(priority+2)}|sbc $12|bvc {sign}|eor #$8000|{sign}:|bmi {compareRequest}|ldx {Hex(second)}");
        string ordered = Fresh();
        Code($"{compareRequest}:|lda.l {Slot(priority)}|cmp {Hex(arg+4)}|lda.l {Slot(priority+2)}|sbc {Hex(arg+6)}|bvc {ordered}|eor #$8000|{ordered}:|bmi {accept}|rts|{accept}:|{selected}:");
        Code($"lda {Hex(arg)}|ora {Hex(arg+2)}");
        Require("bne");
        string wave = Fresh(), positive = Fresh(), store = Fresh(), other = Fresh();
        Code($"lda {Hex(arg)}|sta $08|lda {Hex(arg+2)}|sta $0a|ldy #$0018|sep #$20|lda [$08],y|cmp #$06|beq {wave}|rep #$20|rts");
        Code($"{wave}:|lda [$08]|rep #$20|and #$00ff|sta.l {Slot(instrument)}|lda {Hex(arg+4)}|sta.l {Slot(priority)}|lda {Hex(arg+6)}|sta.l {Slot(priority+2)}");
        Code($"lda {Hex(arg+10)}|bpl {positive}|lda #$0000|sta.l {Slot(remaining+2)}|bra {store}|{positive}:|sta.l {Slot(remaining+2)}|lda {Hex(arg+8)}|{store}:|sta.l {Slot(remaining)}");
        Code($"lda {Hex(arg+12)}|sta.l {Slot(pitch)}|lda {Hex(arg+16)}|sta.l {Slot(volume)}|lda #$0001|sta.l {Slot(queued)}|cpx {Hex(first)}|beq {other}|dec|{other}:|sta {Hex(prefer)}|rts");
        return true;
    }
    // Match the optional SDK layout; other versions keep their managed implementation.
    bool EmitSoundEffects(MethodBase method, Frame frame)
    {
        string[] names = ["pending", "instrument", "pitch", "volume", "priority", "protection", "activePriority", "remaining"];
        var fields = names.Select(n => method.DeclaringType!.GetField(n, BindingFlags.NonPublic | BindingFlags.Static)).ToArray();
        if (fields[0]?.FieldType != typeof(bool) || fields.Skip(1).Any(f => f?.FieldType != typeof(int))) return false;
        int Field(int index) => StaticAddress(fields[index]!);
        int pending = Field(0), instrument = Field(1), pitch = Field(2), volume = Field(3);
        int priority = Field(4), protection = Field(5), active = Field(6), remaining = Field(7);
        void CopyInt(int source, int target) =>
            Code($"lda {Hex(source)}|sta {Hex(target)}|lda {Hex(source+2)}|sta {Hex(target+2)}");
        if (method.Name == "Request")
        {
            int arg = frame.Base;
            // Accept only if the stored signed Int32 is strictly less than the request.
            void RequireHigher(int stored)
            {
                string sign = Fresh(), accept = Fresh();
                Code($"lda {Hex(stored)}|cmp {Hex(arg+4)}|lda {Hex(stored+2)}|sbc {Hex(arg+6)}|bvc {sign}|eor #$8000|{sign}:|bmi {accept}|rts|{accept}:");
            }
            string checkActive = Fresh(), checkWave = Fresh(), protectedVoice = Fresh();
            Code($"lda {Hex(pending)}|beq {checkActive}");
            RequireHigher(priority);
            Code($"{checkActive}:|lda {Hex(remaining+2)}|bmi {checkWave}|bne {protectedVoice}|lda {Hex(remaining)}|beq {checkWave}|{protectedVoice}:");
            RequireHigher(active);
            Code($"{checkWave}:|lda {Hex(arg)}|ora {Hex(arg+2)}");
            Require("bne");
            Code($"lda {Hex(arg)}|sta $08|lda {Hex(arg+2)}|sta $0a|ldy #$0018|sep #$20|lda [$08],y|cmp #$06");
            string wave = Fresh();
            Code($"beq {wave}|rep #$20|rts|{wave}:|lda [$08]|rep #$20|and #$00ff|sta {Hex(instrument)}");
            CopyInt(arg+4, priority);
            CopyInt(arg+8, protection);
            // The DSP consumes only the low pitch word and low volume byte.
            Code($"lda {Hex(arg+12)}|sta {Hex(pitch)}|lda {Hex(arg+16)}|sta {Hex(volume)}|lda #$0001|sta {Hex(pending)}|rts");
        }
        else
        {
            string play = Fresh(), decrement = Fresh(), done = Fresh();
            Code($"lda {Hex(pending)}|bne {play}|lda {Hex(remaining+2)}|bmi {done}|ora {Hex(remaining)}|beq {done}|lda {Hex(remaining)}|bne {decrement}|dec {Hex(remaining+2)}|{decrement}:|dec {Hex(remaining)}|{done}:|rts");
            Code($"{play}:|lda #$0007|sta $10|lda {Hex(instrument)}|sta $14|lda {Hex(pitch)}|sta $18|lda {Hex(volume)}|sta $1c|ldx #$0010|jsr {PlayVoiceRoutine}");
            CopyInt(priority, active);
            CopyInt(protection, remaining);
            Code($"stz {Hex(pending)}|rts");
        }
        return true;
    }
}
