// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    bool EmitNumberTiles(MethodBase method, Frame frame)
    {
        if (method.Name != "WriteNumberTiles" || !method.IsStatic ||
            method is not MethodInfo info || info.ReturnType != typeof(bool) ||
            !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(
                new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(bool), typeof(int), typeof(int) }))
            return false;

        string Arg(int i, int word = 0) => Hex(frame.Base + i * 4 + word);
        string invalid = Fresh(), overflow = Fresh();
        string magnitude = Fresh(), scan = Fresh(), found = Fresh(), pad = Fresh();
        string padding = Fresh(), sign = Fresh(), digits = Fresh(), subtract = Fresh(), digit = Fresh();
        string next = Fresh(), hashes = Fresh(), powers = Fresh();

        Code($"lda {Arg(1,2)}|ora {Arg(2,2)}|ora {Arg(4,2)}"); Require("beq", invalid);
        Code($"lda {Arg(1)}|cmp #$0020"); Require("bcc", invalid);
        Code($"lda {Arg(2)}|cmp #$0020"); Require("bcc", invalid);
        Code($"lda {Arg(4)}"); Require("bne", invalid);
        Code($"lda #$0020|sec|sbc {Arg(1)}|cmp {Arg(4)}"); Require("bcs", invalid);

        // Configure the sequential tilemap write. A word store writes both the tile and its attributes.
        Code($"lda {Arg(2)}|asl|asl|asl|asl|asl|clc|adc {Arg(1)}|clc|adc {Arg(0)}|tay");
        Code("sep #$20|lda #$80|sta $2115|rep #$20|sty $2116");
        Code($"lda {Arg(7)}|xba|and #$ff00|ora {Arg(6)}|sta $14");

        // Unsigned magnitude represents Int32.MinValue exactly.
        Code($"stz $12|lda {Arg(3)}|sta $08|lda {Arg(3,2)}|sta $0a|bpl {magnitude}");
        Code("inc $12|lda #$0000|sec|sbc $08|sta $08|lda #$0000|sbc $0a|sta $0a");
        Code($"{magnitude}:|ldx #$0000|lda #$000a|sta $10");
        string low = powers + "_low", high = powers + "_high";
        Code($"{scan}:|lda $0a|cmp.l {high},x|bcc {next}|bne {found}|lda $08|cmp.l {low},x|bcs {found}");
        Code($"{next}:|cpx #$0024|beq {found}|inx|inx|inx|inx|dec $10|bra {scan}");
        Code($"{found}:|lda $10|clc|adc $12|sta $16|lda {Arg(4)}|sec|sbc $16"); Require("bcs", overflow);
        Code($"tay|lda {Arg(5)}|beq {pad}|lda $12|beq {pad}|lda #$000d|clc|adc $14|sta $2118");
        Code($"{pad}:|cpy #$0000|beq {sign}|lda {Arg(5)}|beq {padding}|lda #$0010");
        Code($"{padding}:|clc|adc $14|{padding}_loop:|sta $2118|dey|bne {padding}_loop");
        Code($"{sign}:|lda {Arg(5)}|bne {digits}|lda $12|beq {digits}|lda #$000d|clc|adc $14|sta $2118");

        Code($"{digits}:|lda.l {low},x|sta $0c|lda.l {high},x|sta $0e|ldy #$0010");
        Code($"{subtract}:|lda $08|sec|sbc $0c|sta $16|lda $0a|sbc $0e|bcc {digit}");
        Code($"sta $0a|lda $16|sta $08|iny|bra {subtract}");
        Code($"{digit}:|tya|clc|adc $14|sta $2118|inx|inx|inx|inx|dec $10|bne {digits}");
        Code("lda #$0001|sta $00|stz $02|rts");
        Code($"{overflow}:|ldy {Arg(4)}|lda #$0003|clc|adc $14|{hashes}:|sta $2118|dey|bne {hashes}");
        Code($"{invalid}:|stz $00|stz $02|rts");

        // Keep both halves in the same code bank as the routine.
        rom.Label(low);
        rom.Number(1000000000 & 65535, 2);
        rom.Label(high);
        rom.Number(1000000000 >> 16, 2);
        for (int power = 100000000; power != 0; power /= 10) rom.Number(power, 4);
        return true;
    }
}
