// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    // Use the ordinary IL body when no specialized implementation applies.
    bool EmitSdkBody(MethodBase m, Frame f)
    {
        string type = m.DeclaringType!.FullName!;
        if (type == "SuperNes.Ppu" && m.Name == "SetSprite")
        {
            Code($"ldx #{Hex(f.Base)}|jsr set_sprite|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "WriteRegister")
        {
            // The port pair receives the DSP register and value before the token is published.
            Code($"sep #$20|lda {Hex(f.Base)}|sta $2141|lda {Hex(f.Base + 4)}|sta $2142|jsr audio_commit_register|rep #$20|rts");
            return true;
        }
        if (type == "SuperNes.Audio" && m.Name == "Play" &&
            m.GetParameters() is { Length: 4 } parameters && parameters.All(p => p.ParameterType == typeof(int)))
        {
            Code($"ldx #{Hex(f.Base)}|jsr audio_play_voice|rts");
            return true;
        }
        if (type == "SuperNes.Music" && m.Name == "PlayNote")
        {
            // The MIDI compiler packs each note inside a single ROM bank:
            // pitch (little endian), volume, instrument. Stage only the bytes the DSP reads.
            Code($"lda {Hex(f.Base)}|sta $0010|lda {Hex(f.Base + 4)}|sta $0008|lda {Hex(f.Base + 6)}|sta $000a");
            Code("lda [$08]|sta $0018|ldy #$0002|sep #$20|lda [$08],y|sta $001c|iny|lda [$08],y|sta $0014|rep #$20");
            Code("ldx #$0010|jsr audio_play_voice|rts");
            return true;
        }
        if (type == "SuperNes.Graphics" && m.Name == "ReadInt32")
        {
            // ROM metadata is little endian; retain four sequential byte reads and the
            // original checked Bus.Read8 path if the range might leave the 24-bit bus.
            string fast = Fresh(), fallback = Fresh();
            Code($"lda {Hex(f.Base + 2)}|cmp #$00ff|bcc {fast}|bne {fallback}|lda {Hex(f.Base)}|cmp #$fffd|bcs {fallback}|{fast}:");
            Code($"lda {Hex(f.Base + 2)}|sta $0012|lda {Hex(f.Base)}|sta $0010|ldy #$0000|sep #$20");
            for (int offset = 0; offset < 4; offset++)
                Code($"lda [$10],y|sta {Hex(offset)}" + (offset < 3 ? "|iny" : ""));
            Code("rep #$20|rts");
            rom.Label(fallback);
        }
        if (type == "SuperNes.Ppu" && m.Name == "SetScroll")
        {
            Code($"lda {Hex(f.Base)}|and #$0003|asl|tax|sep #$20");
            for (int axis = 0; axis < 2; axis++)
            {
                int value = f.Base + 4 + 4 * axis;
                string port = Hex(0x210d + axis);
                Code($"lda {Hex(value)}|sta {port},x|lda {Hex(value + 1)}|sta {port},x");
            }
            Code("rep #$20|rts");
            return true;
        }
        if (type == "SuperNes.Ppu" && m.Name == "SetTilemap")
        {
            Code($"lda {Hex(f.Base)}|and #$0003|tax|sep #$20|lda {Hex(f.Base + 5)}|and #$fc|sta $0000");
            Code($"lda {Hex(f.Base + 8)}|and #$03|ora $0000|sta $2107,x|rep #$20|rts");
            return true;
        }
        return false;
    }
}
