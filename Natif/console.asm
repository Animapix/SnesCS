; A et les index sont sur 16 bits à chaque frontière de méthode.
; $0000/$0002 = temporaire 32 bits, $0004 = prochain objet, $0006 = temporaire.
; $0200..$041f = image OAM. Les objets résident en banque $7e à partir de $2000.
reset:
 sei
 clc
 xce
 cld
 rep #$30
 ldx #$1fff
 txs
 lda #$0000
 tcd
 phk
 plb
 sep #$20
 lda #$80
 sta $2100
 stz $4200
 stz $420b
 stz $420c
 rep #$20
 lda #$2000
 sta $0004
 jmp main
interrupt:
 rti
fault:
 sep #$20
 lda #$80
 sta $2100
 stz $2121
 lda #$1f
 sta $2122
 stz $2122
 stz $212c
 lda #$0f
 sta $2100
stop:
 stp
 jmp stop

video:
 jsr video_blank
 sep #$20
 lda #$0f
 sta $2100
 rep #$20
 rts

video_blank:
 sep #$20
 lda #$80
 sta $2100
 sta $2115
 ; Start with a black backdrop. Sprite tiles and palettes belong to the game.
 stz $2121
 stz $2122
 stz $2122
 jsr video_setup
 rep #$20
 rts

video_setup:
 lda #$a0
 sta $2101
 lda #$01
 sta $2105
 stz $2133
 stz $2130
 stz $2131
 stz $212d
 stz $212e
 stz $212f
 lda #$10
 sta $212c
 rep #$20
 ldx #$0000
hide:
 lda #$e000
 sta $0200,x
 stz $0202,x
 inx
 inx
 inx
 inx
 cpx #$0200
 bne hide
clear_high:
 stz $0200,x
 inx
 inx
 cpx #$0220
 bne clear_high
 sep #$20
 lda #$01
 sta $4200
 jsr upload
 rts

; X points to the C# argument frame (four bytes per argument):
; slot, x, y, tile, palette, priority, flipX, flipY, large.
set_sprite:
 lda $0002,x
 bne sprite_ignore
 lda $0000,x
 cmp #$0080
 bcc sprite_write
sprite_ignore:
 rts
sprite_write:
 asl
 asl
 tay
 sep #$20
 lda $0004,x
 sta $0200,y
 lda $0008,x
 sta $0201,y
 lda $000c,x
 sta $0202,y
 lda $0014,x
 and #$03
 asl
 asl
 asl
 asl
 sta $0000
 lda $0010,x
 and #$07
 asl
 ora $0000
 sta $0000
 lda $000d,x
 and #$01
 ora $0000
 sta $0000
 lda $0018,x
 beq sprite_no_flip_x
 lda $0000
 ora #$40
 sta $0000
sprite_no_flip_x:
 lda $001c,x
 beq sprite_no_flip_y
 lda $0000
 ora #$80
 sta $0000
sprite_no_flip_y:
 lda $0000
 sta $0203,y
 lda $0005,x
 and #$01
 sta $0000
 lda $0020,x
 beq sprite_small
 lda $0000
 ora #$02
 sta $0000
sprite_small:
 rep #$20
 lda $0000,x
 lsr
 lsr
 tay
 lda $0000,x
 and #$0003
 tax
 sep #$20
 lda #$03
 cpx #$0000
 beq sprite_merge
sprite_shift:
 asl
 asl
 asl $0000
 asl $0000
 dex
 bne sprite_shift
sprite_merge:
 eor #$ff
 and $0400,y
 ora $0000
 sta $0400,y
 rep #$20
 rts

; X points at the caller's stack. Int32 arguments, in reverse order:
; height +1, width +5, y +9, x +13, slot +17. All registers are 16-bit.
cull_sprite:
 lda $000f,x
 bmi cull_left
 bne cull_out
 lda $000d,x
 cmp #$0100
 bcs cull_out
cull_left:
 lda $0007,x
 bmi cull_out
 lda $0005,x
 ora $0007,x
 beq cull_out
 ; For negative x, x + width must be strictly positive. Mixed signs cannot overflow.
 lda $000f,x
 bpl cull_vertical
 clc
 lda $000d,x
 adc $0005,x
 tay
 lda $000f,x
 adc $0007,x
 bmi cull_out
 bne cull_vertical
 cpy #$0000
 beq cull_out
cull_vertical:
 lda $000b,x
 bmi cull_top
 bne cull_out
 lda $0009,x
 cmp #$00e0
 bcs cull_out
cull_top:
 lda $0003,x
 bmi cull_out
 lda $0001,x
 ora $0003,x
 beq cull_out
 lda $000b,x
 bpl cull_visible
 clc
 lda $0009,x
 adc $0001,x
 tay
 lda $000b,x
 adc $0003,x
 bmi cull_out
 bne cull_visible
 cpy #$0000
 beq cull_out
cull_visible:
 ldy #$0000
 rts
cull_out:
 lda $0013,x
 bne cull_done
 lda $0011,x
 jsr hide_sprite
cull_done:
 ldy #$0001
 rts

; A = slot. Park it at x=-128 so even a 64-pixel OBJ cannot wrap on screen.
; Read the shared OAM buffer: raw PPU writes and recycled slots stay coherent.
hide_sprite:
 cmp #$0080
 bcs hide_sprite_done
 pha
 and #$0003
 tay
 pla
 pha
 lsr
 lsr
 tax
 sep #$20
 lda sprite_x_masks,y
 ora $0400,x
 cmp $0400,x
 beq hide_sprite_check
 sta $0400,x
hide_sprite_check:
 rep #$20
 pla
 asl
 asl
 tax
 lda $0200,x
 cmp #$e080
 beq hide_sprite_done
 lda #$e080
 sta $0200,x
hide_sprite_done:
 rts
sprite_x_masks:
 .byte $01,$04,$10,$40

frame:
 sep #$20
visible_wait:
 lda $4212
 bmi visible_wait
blank_wait:
 lda $4212
 bpl blank_wait
 jsr upload
pad_wait:
 lda $4212
 and #$01
 bne pad_wait
 rep #$20
 rts

upload:
 stz $2102
 stz $2103
 stz $4300
 lda #$04
 sta $4301
 rep #$20
 lda #$0200
 sta $4302
 lda #$0220
 sta $4305
 sep #$20
 stz $4304
 lda #$01
 sta $420b
 rts

; A is 8-bit. Publish the command after both data ports are ready, and wait
; for the matching SPC700 acknowledgement, including token rollover.
audio_commit_register:
 lda $2140
 inc
 sta $2140
audio_commit_wait:
 cmp $2140
 bne audio_commit_wait
 rts

; X points at four Int32 arguments: voice, instrument, pitch and volume.
; Write the same nine DSP registers as individual commands, preserving their
; order and acknowledgement. The game may also use its own SPC driver.
audio_play_voice:
 lda $0000,x
 and #$0007
 tay
 asl
 asl
 asl
 asl
 sep #$20
 sta $0000
 sta $2141
 lda $000c,x
 sta $2142
 jsr audio_commit_register
 ; CPU reads of $2141 come from the SPC, so keep the register base in WRAM.
 lda $0000
 inc
 sta $2141
 lda $000c,x
 sta $2142
 jsr audio_commit_register
 lda $0000
 ora #$02
 sta $2141
 lda $0008,x
 sta $2142
 jsr audio_commit_register
 lda $0000
 ora #$03
 sta $2141
 lda $0009,x
 sta $2142
 jsr audio_commit_register
 lda $0000
 ora #$04
 sta $2141
 lda $0004,x
 sta $2142
 jsr audio_commit_register
 lda $0000
 ora #$05
 sta $2141
 stz $2142
 jsr audio_commit_register
 lda $0000
 ora #$07
 sta $2141
 lda #$7f
 sta $2142
 jsr audio_commit_register
 lda #$5c
 sta $2141
 stz $2142
 jsr audio_commit_register
 lda #$4c
 sta $2141
 tyx
 lda.l audio_voice_masks,x
 sta $2142
 jsr audio_commit_register
 rep #$20
 rts
audio_voice_masks:
 .byte $01,$02,$04,$08,$10,$20,$40,$80

; Low 32 bits of $08 * $00, returned at $0c. Avoid the hardware multiplier:
; user code may own its registers. Two byte-sized operands fit in a word.
multiply_i32:
 lda $0000
 ora $0008
 and #$ff00
 ora $0002
 ora $000a
 bne multiply_i32_wide
 lda $0008
 cmp $0000
 bcs multiply_bytes
 ldx $0000
 sta $0000
 stx $0008
multiply_bytes:
 lda #$0000
multiply_bytes_loop:
 lsr $0000
 bcc multiply_bytes_next
 clc
 adc $0008
multiply_bytes_next:
 asl $0008
 ldx $0000
 bne multiply_bytes_loop
 sta $000c
 stz $000e
 rts
multiply_i32_wide:
 stz $000c
 stz $000e
multiply_i32_loop:
 lsr $0002
 ror $0000
 bcc multiply_i32_next
 clc
 lda $000c
 adc $0008
 sta $000c
 lda $000e
 adc $000a
 sta $000e
multiply_i32_next:
 asl $0008
 rol $000a
 lda $0000
 ora $0002
 bne multiply_i32_loop
 rts
