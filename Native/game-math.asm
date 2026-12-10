; GameMath: square root, angle and distance. X points at the Int32 arguments. 16-bit A, X and Y.
; The result goes to $00/$02. Scratch: $06, $08-$0f and $10-$1f of the SDK direct page; $04 is the heap pointer.

; Sqrt(value): bit by bit, two result bits per step. A negative value gives 0.
game_sqrt:
 stz $00
 stz $02
 lda $0002,x
 bpl sqrt_positive
 rts                    ; negative: 0
sqrt_positive:
 sta $12
 lda $0000,x
 sta $10                ; value left
 stz $14
 stz $16                ; result
 ; First power of four to try: 1 << 30, 1 << 14 below 65536, 1 << 6 below 256.
 stz $18
 lda #$4000
 sta $1a
 lda $12
 bne sqrt_shrink
 stz $1a
 lda #$4000
 sta $18
 lda $10
 cmp #$0100
 bcs sqrt_shrink
 lda #$0040
 sta $18
sqrt_shrink:
 ; Largest power of four not above the value.
 lda $1a
 cmp $12
 bcc sqrt_step
 bne sqrt_down
 lda $18
 cmp $10
 beq sqrt_step
 bcc sqrt_step
sqrt_down:
 lsr $1a
 ror $18
 lsr $1a
 ror $18
 lda $18
 ora $1a
 bne sqrt_shrink
 rts                    ; value 0
sqrt_step:
 lda $14
 clc
 adc $18
 sta $1c
 lda $16
 adc $1a
 sta $1e                ; result + bit
 lsr $16
 ror $14
 lda $10
 sec
 sbc $1c
 tay
 lda $12
 sbc $1e
 bcc sqrt_next          ; value < result + bit
 sta $12
 sty $10
 lda $14
 clc
 adc $18
 sta $14
 lda $16
 adc $1a
 sta $16
sqrt_next:
 lsr $1a
 ror $18
 lsr $1a
 ror $18
 lda $18
 ora $1a
 bne sqrt_step
 lda $14
 sta $00
 lda $16
 sta $02
 rts

; Angle(dx, dy): octant, then the arc tangent of the smaller side over the larger one from a table.
game_angle:
 stz $02
 lda $0002,x
 sta $1c                ; sign of dx
 lda $0006,x
 sta $1e                ; sign of dy
 jsr math_load
 lda #$0100
 sta $08
 jsr math_fit
 lda $10
 ora $14
 bne angle_ratio
 stz $00
 rts
angle_ratio:
 lda $14
 cmp $10
 beq angle_low
 bcs angle_high
angle_low:
 ldy $10
 jsr math_ratio         ; dy / dx: 0 to 32 steps
 jsr angle_table
 bra angle_quadrant
angle_high:
 lda $10
 ldy $14
 jsr math_ratio         ; dx / dy: 64 minus 0 to 32 steps
 jsr angle_table
 eor #$ffff
 sec
 adc #$0040
angle_quadrant:
 ldy $1c
 bpl angle_right
 eor #$ffff
 sec
 adc #$0080             ; 128 - angle
angle_right:
 ldy $1e
 bpl angle_down
 eor #$ffff
 inc a                  ; -angle
angle_down:
 and #$00ff
 sta $00
 rts
angle_table:
 phx
 tax
 lda.l game_atan,x
 plx
 and #$00ff
 rts

; Distance(dx, dy): larger side × sqrt(1 + ratio²), the factor from a table, with the hardware multiplier.
game_distance:
 jsr math_load
 ; On an axis, the other side is the exact distance.
 lda $14
 ora $16
 bne distance_dx
 lda $10
 sta $00
 lda $12
 sta $02
 rts
distance_dx:
 lda $10
 ora $12
 bne distance_fit
 lda $14
 sta $00
 lda $16
 sta $02
 rts
distance_fit:
 lda #$8000
 sta $08
 jsr math_fit
 lda $0a
 sta $0c                ; shifts to apply to the result
 lda $10
 cmp $14
 bcs distance_order
 ldy $14
 sty $18
 sta $1a
 bra distance_ratio
distance_order:
 sta $18                ; larger side, below 32768
 lda $14
 sta $1a                ; smaller side
distance_ratio:
 lda $18
 bne distance_factor
 stz $00
 stz $02
 rts
distance_factor:
 sta $10
 lda $1a
 sta $14
 lda #$0100
 sta $08
 jsr math_fit           ; both below 256 for the divider
 lda $14
 ldy $10
 jsr math_ratio
 phx
 tax
 lda.l game_hypot,x
 plx
 ; larger × factor / 256, rounded, in two 8 × 8 products: factor is 0 to 106.
 sep #$20
 sta $4202
 lda $18
 sta $4203
 rep #$20
 nop
 nop
 lda $4216
 clc
 adc #$0080
 xba
 and #$00ff
 sta $1c
 sep #$20
 lda $19
 sta $4203
 rep #$20
 nop
 nop
 lda $4216
 clc
 adc $1c
 clc
 adc $18
 sta $00
 stz $02
 ldy $0c
 beq distance_done
distance_shift:
 asl $00
 rol $02
 dey
 bne distance_shift
distance_done:
 rts

; VelocityX and VelocityY(angle, speed): A = 64 for the horizontal part, 0 for the vertical one.
; speed × sine / 256, rounded toward zero, in three 8 × 8 products: speed fits in 24 bits.
game_velocity:
 clc
 adc $0000,x
 and #$00ff
 asl a
 phx
 tax
 lda.l game_sine,x
 plx
 sta $18
 eor $0006,x
 sta $1c                ; bit 15: negative result
 lda $18
 bpl velocity_size
 eor #$ffff
 inc a
velocity_size:
 sta $18                ; |sine|, 0 to 256
 lda $0004,x
 sta $10
 lda $0006,x
 sta $12
 bpl velocity_speed
 lda $10
 eor #$ffff
 clc
 adc #$0001
 sta $10
 lda $12
 eor #$ffff
 adc #$0000
 sta $12
velocity_speed:
 lda $18
 cmp #$0100
 bcc velocity_multiply
 lda $10
 sta $00
 lda $12
 sta $02
 bra velocity_sign
velocity_multiply:
 sep #$20
 sta $4202
 lda $10
 sta $4203
 rep #$20
 nop
 nop
 lda $4216
 xba
 and #$00ff
 sta $00                ; low byte × sine / 256
 stz $02
 sep #$20
 lda $11
 sta $4203
 rep #$20
 nop
 nop
 lda $4216
 clc
 adc $00
 sta $00
 lda $02
 adc #$0000
 sta $02                ; + middle byte × sine
 sep #$20
 lda $12
 sta $4203
 rep #$20
 nop
 nop
 lda $4216
 sta $1a
 and #$00ff
 xba
 clc
 adc $00
 sta $00
 lda $1a
 xba
 and #$00ff
 adc $02
 sta $02                ; + high byte × sine × 256
velocity_sign:
 lda $1c
 bpl velocity_done
 lda $00
 eor #$ffff
 clc
 adc #$0001
 sta $00
 lda $02
 eor #$ffff
 adc #$0000
 sta $02
velocity_done:
 rts

; |dx| to $10/$12 and |dy| to $14/$16. The absolute value of int.MinValue reads as 2^31, unsigned.
math_load:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 bpl load_dy
 lda $10
 eor #$ffff
 clc
 adc #$0001
 sta $10
 lda $12
 eor #$ffff
 adc #$0000
 sta $12
load_dy:
 lda $0004,x
 sta $14
 lda $0006,x
 sta $16
 bpl load_done
 lda $14
 eor #$ffff
 clc
 adc #$0001
 sta $14
 lda $16
 eor #$ffff
 adc #$0000
 sta $16
load_done:
 rts

; Shifts $10/$12 and $14/$16 right together until both are below $08, a power of two below 65536.
; Counts the shifts in $0a.
math_fit:
 stz $0a
fit_test:
 lda $12
 ora $16
 bne fit_shift
 lda $10
 ora $14
 cmp $08
 bcc fit_done
fit_shift:
 lsr $12
 ror $10
 lsr $16
 ror $14
 inc $0a
 bra fit_test
fit_done:
 rts

; A = smaller side, Y = larger side, 1 to 255. Returns (smaller × 128 + larger / 2) / larger, 0 to 128.
math_ratio:
 sty $06
 xba
 lsr a                  ; smaller × 128
 sta $08
 lda $06
 lsr a
 clc
 adc $08
 sta $4204
 sep #$20
 lda $06
 sta $4206
 rep #$20
 ; The divider needs 16 CPU cycles.
 nop
 nop
 nop
 nop
 nop
 nop
 nop
 lda $4214
 rts
