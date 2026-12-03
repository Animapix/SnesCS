; Pont S-CPU -> IPL SPC700. Les écritures dans les ports APU sont sur 8 bits.
installer_audio:
 lda $2140
 cmp #$bbaa
 bne installer_audio
 sep #$20
 stz $2142
 lda #$02
 sta $2143
 lda #$01
 sta $2141
 lda #$cc
 sta $2140
audio_pret:
 cmp $2140
 bne audio_pret
 rep #$20
 stz $0024
 ldx #$0000
audio_bloc:
 phx
 ldx $0024
 lda table_audio,x
 sta $0020
 ; L'adresse longue occupe quatre octets dans la table.
 inx
 inx
 lda table_audio,x
 sta $0022
 inx
 inx
 stx $0024
 plx
 ldy #$0000
 sep #$20
audio_octet:
 lda [$20],y
 sta $2141
 txa
 sta $2140
audio_ack:
 cmp $2140
 bne audio_ack
 inx
 cpx #taille_audio
 beq audio_fin
 iny
 cpy #$1000
 bne audio_octet
 rep #$20
 bra audio_bloc
audio_fin:
 stz $2142
 lda #$02
 sta $2143
 stz $2141
 txa
 inc
 bne audio_lancer
 inc
audio_lancer:
 sta $2140
audio_demarre:
 lda $2143
 cmp #$53
 bne audio_demarre
 rep #$20
 rts
