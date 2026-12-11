; SpriteBatch.Apply. 16-bit A/X/Y on entry and exit. Scratch: $00-$03 and $06-$17 of the SDK direct page.
; The C# side leaves the address of the first command in $00 and the end of the commands in $0c (bank $7e),
; and the OBSEL size value in $02. Each command has eight words (see SDK/Sprites/SpriteBatch.cs):
;  +0 OAM offset of the slot to write the sprite, the same with bit 15 to hide the slot, or $ffff for nothing
;  +2 x, +4 y, +6 OAM bytes 2 and 3, +8 offset in the high OAM table,
;  +10 keep mask and size bit, +12 x bit and large flag, +14 OAM offset of the slot (used by the C# side).
; Writes give the same OAM bytes as Ppu.SetSprite, and hides the same as Graphics.HideSprite.
; DP: $06 culling, $08/$0a offset minus one, $0e x on screen, $10-$16 one minus the width and height of both sizes.

; X points at the arguments: receiver +0, offsetX +4, offsetY +8. Sprites entirely outside 256 x 224 are
; hidden, as Graphics.CullSprite does. Offsets keep 16 bits: others are clamped to -32767..32767.
sprite_batch_apply:
 lda $0004,x
 ldy $0006,x
 jsr sprite_batch_clamp
 sta $08
 lda $0008,x
 ldy $000a,x
 jsr sprite_batch_clamp
 sta $0a
 lda #$0001
 bra sprite_batch_start
; Screen coordinates, without culling.
sprite_batch_screen:
 lda #$ffff
 sta $08
 sta $0a
 lda #$0000
sprite_batch_start:
 sta $06
 lda $00
 cmp $0c
 bne sprite_batch_begin
 rts
sprite_batch_begin:
 lda $02
 and #$00e0
 lsr
 lsr
 tax
 lda.l sprite_batch_sizes,x
 sta $10
 inx
 inx
 lda.l sprite_batch_sizes,x
 sta $12
 inx
 inx
 lda.l sprite_batch_sizes,x
 sta $14
 inx
 inx
 lda.l sprite_batch_sizes,x
 sta $16
 phb
 pea $7e7e
 plb
 plb
 ldx $00
 clc
; The carry is clear on each pass: SBC with offset minus one subtracts the offset.
sprite_batch_loop:
 ldy $0000,x
 bmi sprite_batch_special
 lda $0002,x
 sbc $08
 bvs sprite_batch_cull
 cmp #$0100
 bcs sprite_batch_x_far
 sta $0e
 lda $0004,x
 sbc $0a
 bvs sprite_batch_cull
 cmp #$00e0
 bcs sprite_batch_y_edge
sprite_batch_y_ok:
 xba
 sep #$20
 lda $0e
 rep #$20
 sta $0200,y
 lda $0006,x
 sta $0202,y
 ; Entirely on the right of x = 0: the x bit is clear, the size bit comes from the command.
 ldy $0008,x
 sep #$20
 lda $0400,y
 and $000a,x
 ora $000b,x
 sta $0400,y
 rep #$20
sprite_batch_next:
 txa
 clc
 adc #$0010
 tax
 cpx $0c
 bne sprite_batch_loop
 plb
sprite_batch_done:
 rts
sprite_batch_x_far:
 jmp sprite_batch_x_edge

; Bit 15: $ffff does nothing, other values hide the slot once.
sprite_batch_special:
 iny
 beq sprite_batch_next
 dey
 tya
 and #$01ff
 tay
 lda #$ffff
 sta $0000,x
 bra sprite_batch_hide
; Y = OAM offset of a sprite outside the screen. A slot already parked keeps its low bytes.
sprite_batch_cull:
 lda $0200,y
 cmp #$e080
 beq sprite_batch_parked
; Park the slot at x = -128, y = 224, as Graphics.HideSprite does.
sprite_batch_hide:
 lda #$e080
 sta $0200,y
; The x bit is set again: x = 128, y = 224 with a clear x bit is a sprite that shows when y wraps.
sprite_batch_parked:
 ldy $0008,x
 sep #$20
 lda $0400,y
 ora $000c,x
 sta $0400,y
 rep #$20
 bra sprite_batch_next

; A = y on screen, from 224 to 65535. Above the screen, the sprite shows while y + height > 0.
sprite_batch_y_edge:
 sta $02
 lda $06
 beq sprite_batch_y_keep
 lda $000c,x
 and #$ff00
 bne sprite_batch_y_large
 lda $02
 cmp $12
 bcc sprite_batch_cull
 bra sprite_batch_y_keep
sprite_batch_y_large:
 lda $02
 cmp $16
 bcc sprite_batch_cull
sprite_batch_y_keep:
 lda $02
 jmp sprite_batch_y_ok

; A = x on screen, from 256 to 65535. Left of the screen, the sprite shows while x + width > 0.
; The high bits then take bit 8 of x.
sprite_batch_x_edge:
 sta $0e
 lda $06
 beq sprite_batch_x_keep
 lda $000c,x
 and #$ff00
 bne sprite_batch_x_large
 lda $0e
 cmp $10
 bcc sprite_batch_x_cull
 bra sprite_batch_x_keep
sprite_batch_x_large:
 lda $0e
 cmp $14
 bcc sprite_batch_x_cull
sprite_batch_x_keep:
 lda $0004,x
 clc
 sbc $0a
 bvs sprite_batch_x_cull
 cmp #$00e0
 bcc sprite_batch_edge_y_ok
 sta $02
 lda $06
 beq sprite_batch_edge_y_keep
 lda $000c,x
 and #$ff00
 bne sprite_batch_edge_y_large
 lda $02
 cmp $12
 bcc sprite_batch_x_cull
 bra sprite_batch_edge_y_keep
sprite_batch_edge_y_large:
 lda $02
 cmp $16
 bcc sprite_batch_x_cull
sprite_batch_edge_y_keep:
 lda $02
sprite_batch_edge_y_ok:
 xba
 sep #$20
 lda $0e
 rep #$20
 sta $0200,y
 lda $0006,x
 sta $0202,y
 ldy $0008,x
 sep #$20
 lda $0f
 lsr
 lda $0400,y
 and $000a,x
 ora $000b,x
 bcc sprite_batch_edge_store
 ora $000c,x
sprite_batch_edge_store:
 sta $0400,y
 rep #$20
 jmp sprite_batch_next
sprite_batch_x_cull:
 jmp sprite_batch_cull

; A = low word, Y = high word of an Int32. Returns it clamped to -32767..32767, minus one.
sprite_batch_clamp:
 cpy #$0000
 beq sprite_batch_clamp_positive
 cpy #$ffff
 beq sprite_batch_clamp_negative
 cpy #$8000
 bcs sprite_batch_clamp_min
sprite_batch_clamp_max:
 lda #$7ffe
 rts
sprite_batch_clamp_positive:
 cmp #$8000
 bcs sprite_batch_clamp_max
 dec
 rts
sprite_batch_clamp_negative:
 cmp #$8002
 bcc sprite_batch_clamp_min
 dec
 rts
sprite_batch_clamp_min:
 lda #$8000
 rts

; One minus the width and height of the small then the large size, for each OBSEL size value (bits 5 to 7).
sprite_batch_sizes:
 .byte $f9,$ff,$f9,$ff,$f1,$ff,$f1,$ff
 .byte $f9,$ff,$f9,$ff,$e1,$ff,$e1,$ff
 .byte $f9,$ff,$f9,$ff,$c1,$ff,$c1,$ff
 .byte $f1,$ff,$f1,$ff,$e1,$ff,$e1,$ff
 .byte $f1,$ff,$f1,$ff,$c1,$ff,$c1,$ff
 .byte $e1,$ff,$e1,$ff,$c1,$ff,$c1,$ff
 .byte $f1,$ff,$e1,$ff,$e1,$ff,$c1,$ff
 .byte $f1,$ff,$e1,$ff,$e1,$ff,$e1,$ff
