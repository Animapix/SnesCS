// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // Dispatch adjacent nine-byte MIDI events directly from their single ROM bank.
    // Keep the handshake and note order identical to the standard driver's Audio.Play.
    bool EmitMidiEvents(Type type)
    {
        string[] names = ["position", "frame", "nextEvent", "activeVoices"];
        var fields = names.Select(name => type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
        if (fields.Any(field => field?.FieldType != typeof(int))) return false;
        int Address(FieldInfo field)
        {
            if (!staticFields.TryGetValue(field, out int addr)) staticFields[field] = addr = ReserveStatic();
            return addr;
        }
        int position = Address(fields[0]!), frame = Address(fields[1]!);
        int nextEvent = Address(fields[2]!), voices = Address(fields[3]!);
        string dispatch = Fresh(), note = Fresh(), release = Fresh(), advance = Fresh(), sign = Fresh();
        Code($"lda {Hex(position)}|sta $08|lda {Hex(position + 2)}|sta $0a");
        Code($"{dispatch}:|ldy #$0004|sep #$20|lda [$08],y|cmp #$ff|bne {note}|rep #$20|lda #$0001|sta $00|stz $02|rts");
        Code($"{note}:|cmp #$80|bcs {release}");

        // audio_play_note accepts voice, instrument, pitch and volume at $10..$1f.
        Code("rep #$20|and #$0007|sta $10|tax|sep #$20|lda.l audio_voice_masks,x");
        Code($"ora {Hex(voices)}|sta {Hex(voices)}|iny|rep #$20|lda [$08],y|sta $18");
        Code("iny|iny|sep #$20|lda [$08],y|sta $1c|iny|lda [$08],y|sta $14|rep #$20|ldx #$0010|jsr audio_play_note");
        Code($"bra {advance}");

        // A release writes the voice mask to KOFF and waits for its acknowledgement.
        Code($"{release}:|rep #$20|and #$0007|tax|sep #$20|lda #$5c|sta $2141|lda.l audio_voice_masks,x|sta $2142");
        Code($"eor #$ff|and {Hex(voices)}|sta {Hex(voices)}|jsr audio_commit_register|rep #$20");
        Code($"{advance}:|lda $08|clc|adc #$0009|sta $08|sta {Hex(position)}|lda [$08]|sta {Hex(nextEvent)}");
        Code($"ldy #$0002|lda [$08],y|sta {Hex(nextEvent + 2)}|lda {Hex(frame)}|cmp {Hex(nextEvent)}|lda {Hex(frame + 2)}|sbc {Hex(nextEvent + 2)}|bvc {sign}|eor #$8000|{sign}:");
        // The loop can exceed the range of a short branch.
        string future = Fresh();
        Code($"bmi {future}|jmp {dispatch}|{future}:|stz $00|stz $02|rts");
        return true;
    }
}
