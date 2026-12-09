; RasterEffect waves. X points at the Int32 arguments. 16-bit A, X and Y.
; Scratch: $06, $08-$0f and $10-$1f of the SDK direct page; $04 is the heap pointer.

; WriteShifts(address, amplitude): 256 words, (amplitude * sine) >> 8 for each angle.
raster_shifts:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 lda $0004,x
 sta $18                ; amplitude, 0 to 127
 ldy #$0000
shifts_angle:
 phx
 tyx
 lda.l raster_sine,x
 plx
 jsr raster_scale
 sta [$10],y
 iny
 iny
 cpy #$0200
 bne shifts_angle
 rts

; WriteWave(address, x, y, first, last, shifts, step, phase) for transfer pattern 3 (x twice, y twice).
; Lines first to last - 1 get x plus the shift of their angle; the angle starts at phase and grows by
; step / 256 per line. first and last are 0 to 224. shifts comes from WriteShifts.
raster_wave:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 lda $0014,x
 sta $08
 lda $0016,x
 sta $0a                ; shifts
 lda $0004,x
 sta $0c                ; x
 lda $0008,x
 sta $0e                ; y
 ldy #$0000
 lda $001c,x
 xba
 and #$ff00
 sta $14                ; angle in 1/256 of a step
 lda $0018,x
 sta $16                ; step
 lda $000c,x            ; lines above the wave
 beq wave_top_done
 cmp #$0080
 bcc wave_top_last
 lda #$007f
 jsr wave_flat
 lda $000c,x
 sec
 sbc #$007f
wave_top_last:
 jsr wave_flat
wave_top_done:
 lda $0010,x
 sec
 sbc $000c,x
 sta $1a                ; wave lines left
wave_entry:
 lda $1a
 beq wave_bottom
 cmp #$0080
 bcc wave_entry_size
 lda #$007f
wave_entry_size:
 sta $1c                ; lines of this repeat entry
 lda $1a
 sec
 sbc $1c
 sta $1a
 lda $1c
 ora #$0080
 sep #$20
 sta [$10],y
 rep #$20
 iny
wave_line:
 lda $15
 and #$00ff
 asl
 phy
 tay
 lda [$08],y
 ply
 clc
 adc $0c
 sta [$10],y
 iny
 iny
 lda $0e
 sta [$10],y
 iny
 iny
 lda $14
 clc
 adc $16
 sta $14
 dec $1c
 bne wave_line
 bra wave_entry
wave_bottom:
 lda #$0001
 jsr wave_flat
 sep #$20
 lda #$00
 sta [$10],y
 rep #$20
 rts
; A = 1 to 127 lines that keep x and y.
wave_flat:
 sep #$20
 sta [$10],y
 rep #$20
 iny
 lda $0004,x
 sta [$10],y
 iny
 iny
 lda $0008,x
 sta [$10],y
 iny
 iny
 rts

; A = sine, -256 to 256. Returns (amplitude * sine) >> 8, rounded down like C#.
; The caller's last instruction may not have set the flags from A.
raster_scale:
 cmp #$0000
 bpl scale_up
 eor #$ffff
 inc a
 jsr scale_product
 clc
 adc #$00ff
 xba
 and #$00ff
 eor #$ffff
 inc a
 rts
scale_up:
 jsr scale_product
 xba
 and #$00ff
 rts
; A = 0 to 256. Returns amplitude * A with the hardware multiplier.
scale_product:
 cmp #$0100
 bcc scale_multiply
 lda $18
 xba
 and #$ff00
 rts
scale_multiply:
 sta $06
 sep #$20
 lda $18
 sta $4202
 lda $06
 sta $4203
 rep #$20
 nop
 nop
 lda $4216
 rts

