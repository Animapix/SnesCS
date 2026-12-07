// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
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
