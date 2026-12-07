; X points at four Int32 arguments. Preserve the signed clamp for every Int32 zoom.
; All eight Mode 7 latch pairs are written only after both coefficients are ready.
mode7_camera:
 lda $000e,x
 bmi mode7_min_zoom
 bne mode7_max_zoom
 lda $000c,x
 cmp #$0040
 bcc mode7_min_zoom
 cmp #$0401
 bcc mode7_have_zoom
mode7_max_zoom:
 lda #$0400
 bra mode7_have_zoom
mode7_min_zoom:
 lda #$0040
mode7_have_zoom:
 sta $14
 lda $0008,x
 and #$00ff
 asl
 phx
 tax
 lda.l mode7_camera_sine,x
 jsr mode7_scale
 sta $12
 txa
 clc
 adc #$0080
 and #$01ff
 tax
 lda.l mode7_camera_sine,x
 jsr mode7_scale
 sta $10
 plx
 lda $0000,x
 sec
 sbc #$0080
 sep #$20
 sta $210d
 xba
 sta $210d
 rep #$20
 lda $0004,x
 sec
 sbc #$0070
 sep #$20
 sta $210e
 xba
 sta $210e
 lda $10
 sta $211b
 lda $11
 sta $211b
 lda $12
 sta $211c
 lda $13
 sta $211c
 rep #$20
 lda #$0000
 sec
 sbc $12
 sep #$20
 sta $211d
 xba
 sta $211d
 lda $10
 sta $211e
 lda $11
 sta $211e
 lda $0000,x
 sta $211f
 lda $0001,x
 sta $211f
 lda $0004,x
 sta $2120
 lda $0005,x
 sta $2120
 rep #$20
 rts

; Exactly trunc(value * 256 / zoom). The magnitude is at most 256, so
; the integer part is at most four, followed by eight fractional bits.
mode7_scale:
 cmp #$0000
 beq mode7_scale_done
 ldy $14
 cpy #$0100
 beq mode7_scale_done
 cmp #$8000
 bcc mode7_scale_positive
 eor #$ffff
 inc
 jsr mode7_scale_positive
 eor #$ffff
 inc
mode7_scale_done:
 rts
mode7_scale_positive:
 stz $16
mode7_scale_integer:
 cmp $14
 bcc mode7_scale_fraction
 sbc $14
 inc $16
 bra mode7_scale_integer
mode7_scale_fraction:
 ldy #$0008
mode7_scale_bit:
 asl
 cmp $14
 bcc mode7_scale_next
 sbc $14
mode7_scale_next:
 rol $16
 dey
 bne mode7_scale_bit
 lda $16
 rts
