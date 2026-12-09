; RasterEffect: HDMA tables written in WRAM (bank $7E) while the game runs.
; X points at the Int32 arguments. 16-bit A, X and Y.
; Scratch: $06, $08-$0f and $10-$1f of the SDK direct page; $04 is the heap pointer.
; Tables are rebuilt whole and only as long as the effect: one entry for the lines above it,
; one line per line where it changes, one entry below it, then the final 0.

; WriteScroll(address, x, y): the 4 bytes of one scroll entry.
raster_scroll:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 lda $0004,x
 sta [$10]
 ldy #$0002
 lda $0008,x
 sta [$10],y
 rts

; A = 0 to 224 lines that keep the two window edges in $1e: entries of 127 lines at most.
window_run:
 cmp #$0000
 beq window_run_done
 cmp #$0080
 bcc window_entry
 pha
 lda #$007f
 jsr window_entry
 pla
 sec
 sbc #$007f
window_entry:
 sep #$20
 sta [$10],y
 rep #$20
 iny
 lda $1e
 sta [$10],y
 iny
 iny
window_run_done:
 rts

; Ends a window table: one line with an empty window (left 255, right 0), then 0.
window_end:
 lda #$00ff
 sta $1e
 lda #$0001
 jsr window_entry
 sep #$20
 lda #$00
 sta [$10],y
 rep #$20
 rts

; WriteWindow(address, left, top, right, bottom) for transfer pattern 1 (left, right).
; Lines top to bottom get left and right, the others an empty window. top is 0 to 224,
; bottom top - 1 to 223.
raster_rectangle:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 ldy #$0000
 lda #$00ff
 sta $1e
 lda $0008,x
 jsr window_run
 lda $000c,x
 xba
 and #$ff00
 ora $0004,x
 sta $1e
 lda $0010,x
 sec
 sbc $0008,x
 inc a
 jsr window_run
 jmp window_end

; WriteCircle(address, centerX, centerY, radius, widths, sameRadius). widths is a 256-byte buffer,
; computed again unless sameRadius is not 0.
; Midpoint method: the half width dx at distance dy from the center is the largest with
; dx * dx + dy * dy <= radius * radius + radius. Centers are -512 to 767, radius 0 to 255.
raster_circle:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 lda $0010,x
 sta $08
 lda $0012,x
 sta $0a
 lda $000c,x
 sta $1e                ; radius
 lda $0014,x            ; same radius as the last call: the widths are ready
 bne width_done
 lda $1e
 sta $14                ; dx
 sta $18                ; radius * radius + radius - dx * dx - dy * dy
 stz $16                ; dy
 ldy #$0000
width_row:
 lda $16
 cmp $1e
 beq width_shrink
 bcs width_done
width_shrink:
 lda $18
 bpl width_store
 lda $14
 beq width_store
 asl
 dec a
 clc
 adc $18
 sta $18
 dec $14
 bra width_shrink
width_store:
 sep #$20
 lda $14
 sta [$08],y
 rep #$20
 iny
 inc $16
 lda $16
 asl
 dec a
 eor #$ffff
 inc a
 clc
 adc $18
 sta $18
 bra width_row
width_done:
 lda $0004,x
 sta $1a                ; centerX
 lda $0008,x
 sta $1c                ; centerY
 ldy #$0000
 sec
 sbc $1e
 bpl circle_top
 lda #$0000
circle_top:
 sta $14                ; first line of the disc
 lda $1c
 clc
 adc $1e
 bmi circle_empty
 cmp #$00e0
 bcc circle_bottom
 lda #$00df
circle_bottom:
 sta $16                ; last line of the disc
 lda $14
 cmp #$00e0
 bcs circle_empty
 lda $16
 cmp $14
 bcc circle_empty
 lda #$00ff
 sta $1e
 lda $14
 jsr window_run
 lda $16
 sec
 sbc $14
 inc a
 sta $18                ; disc lines left
 bra circle_entry
; Within branch range of the checks above and below.
circle_empty:
 jmp window_end
circle_entry:
 lda $18
 beq circle_empty
 cmp #$0080
 bcc circle_entry_size
 lda #$007f
circle_entry_size:
 sta $06
 lda $18
 sec
 sbc $06
 sta $18
 lda $06
 ora #$0080
 sep #$20
 sta [$10],y
 rep #$20
 iny
circle_line:
 lda $14
 sec
 sbc $1c
 bpl circle_distance
 eor #$ffff
 inc a
circle_distance:
 phy
 tay
 lda [$08],y
 ply
 and #$00ff
 sta $0c                ; half width
 lda $1a
 sec
 sbc $0c
 bpl circle_left
 lda #$0000
circle_left:
 cmp #$0100
 bcs circle_off
 sta $0e
 lda $1a
 clc
 adc $0c
 bmi circle_off
 cmp #$0100
 bcc circle_right
 lda #$00ff
circle_right:
 xba
 ora $0e
 bra circle_write
circle_off:
 lda #$00ff
circle_write:
 sta [$10],y
 iny
 iny
 inc $14
 dec $06
 bne circle_line
 bra circle_entry
