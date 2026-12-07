; X points to the address, horizon and depth Int32 arguments.
mode7_perspective:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 inx
 inx
 inx
 inx
 jsr perspective_clamp
 sta $14
 lda #$00e0
 sec
 sbc $14
 sta $18
 inx
 inx
 inx
 inx
 jsr perspective_clamp
 xba
 sta $4204
 ldy #$0000
 lda $14
 sta [$10],y
 iny
 lda #$0000
 sta [$10],y
 iny
 iny
 ldx #$0010
perspective_chunk:
 lda $18
 cmp #$0080
 bcc perspective_length
 lda #$007f
perspective_length:
 sta $14
 txa
 clc
 adc $14
 sta $16
 lda $18
 sec
 sbc $14
 sta $18
 lda $14
 ora #$0080
 sep #$20
 sta [$10],y
 iny
perspective_row:
 txa
 sta $4206
 ; Allow 16 CPU cycles for division before reading the quotient.
 inx
 rep #$20
 nop
 nop
 nop
 nop
 nop
 nop
 lda $4214
 sta [$10],y
 iny
 iny
 cpx $16
 sep #$20
 bne perspective_row
 rep #$20
 lda $18
 bne perspective_chunk
 sep #$20
 lda #$00
 sta [$10],y
 rep #$20
 rts

perspective_clamp:
 lda $0002,x
 bmi perspective_min
 bne perspective_max
 lda $0000,x
 beq perspective_min
 cmp #$0080
 bcc perspective_return
perspective_max:
 lda #$007f
 rts
perspective_min:
 lda #$0001
perspective_return:
 rts
