; The accumulator and index registers are 16-bit at method entry and return.
; $0000/$0002 hold a 32-bit temporary, $0004 points to the next free object slot, and $0006 is scratch space.
; $0200..$041f holds the OAM shadow buffer. Objects start at $7e:2000.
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
 stz $420c              ; HDMA off: nothing redraws over the red screen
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

; X addresses the caller's stack: flipY +1, flipX +5, frame +9.
; $0c points to the tile index vector. Ignore invalid frames as SpriteImage.Draw does.
draw_sheet_frame:
 lda $000b,x
 bne sheet_done
 stx $0e
 lda $0009,x
 ldx $0c
 cmp.l $7e0000,x
 bcs sheet_done
 asl
 asl
 clc
 adc $0c
 tax
 lda.l $7e0004,x
 and #$01ff
 sta $0c
 lda $08
 and #$3e00
 ora $0c
 sta $08
 ; Read booleans from the original argument stack saved by the caller.
 ; DynamicSprite.Draw enters here with $08, $0a and $0e set.
sheet_flips:
 ldx $0e
 lda $0005,x
 beq sheet_vertical
 lda $08
 ora #$4000
 sta $08
sheet_vertical:
 lda $0001,x
 beq sheet_draw
 lda $08
 ora #$8000
 sta $08
sheet_draw:
 txa
 clc
 adc #$000c
 tax
 bra set_packed_sprite
sheet_done:
 rts

; X addresses the caller's stack: y +1, x +5, slot +9, receiver +13.
; $08 holds the resident tile/attributes and $0a the size flag.
set_packed_sprite:
 lda $000b,x
 bne sprite_ignore
 lda $0009,x
 cmp #$0080
 bcs sprite_ignore
 asl
 asl
 tay
 lda $08
 sta $0202,y
 sep #$20
 lda $0005,x
 sta $0200,y
 lda $0001,x
 sta $0201,y
 lda $0006,x
 and #$01
 sta $0000
 lda $0a
 bra sprite_apply_size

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
sprite_apply_size:
 beq sprite_small
 lda $0000
 ora #$02
 sta $0000
sprite_small:
 stz $01
; Also entered with $00 = the two new high-table bits, $01 = 0 and Y = slot * 4 (PoseSheet.Draw).
sprite_high_bits:
 rep #$20
 tya
 and #$000c
 ora $00
 tax
 tya
 lsr
 lsr
 lsr
 lsr
 tay
 sep #$20
 lda.l sprite_clear_bits,x
 and $0400,y
 ora.l sprite_set_bits,x
 sta $0400,y
 rep #$20
 rts
; Indexed by (slot modulo 4) * 4 + the two new OAM bits.
sprite_clear_bits:
 .byte $fc,$fc,$fc,$fc,$f3,$f3,$f3,$f3,$cf,$cf,$cf,$cf,$3f,$3f,$3f,$3f
sprite_set_bits:
 .byte $00,$01,$02,$03,$00,$04,$08,$0c,$00,$10,$20,$30,$00,$40,$80,$c0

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
tile_tag_masks:
 .byte $01,$02,$04,$08,$10,$20,$40,$80

frame:
 sep #$20
visible_wait:
 lda $4212
 bmi visible_wait
blank_wait:
 lda $4212
 bpl blank_wait
 jsr upload
 jsr frame_transfers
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

; Group, first effect voice, and absolute gain (0..128).
audio_group_volume:
 sep #$20
 lda $0000,x
 ora #$d0
 sta $2143
 lda $0004,x
 sta $2141
 lda $0008,x
 sta $2142
 jsr audio_commit_register
 stz $2143
 rep #$20
 rts

; Standard driver MIDI command: stage sample/pitch low, then commit pitch high/volume.
; The second acknowledgement follows KON. Restore the ordinary register-write mode.
audio_play_note:
 sep #$20
 lda #$80
 sta $2143
 lda $0004,x
 sta $2141
 lda $0008,x
 sta $2142
 jsr audio_commit_register
 lda $0000,x
 and #$07
 ora #$90
 sta $2143
 lda $0009,x
 sta $2141
 lda $000c,x
 sta $2142
 jsr audio_commit_register
 stz $2143
 rep #$20
 rts

; A8 = WAV index. X16 = validated PlayWithEnvelope argument frame.
; The default sustain/decay lets the stage-note command carry the attack nibble.
audio_start_wav_envelope:
 sta $10
 lda $0010,x
 cmp #$07
 bne audio_stage_full_envelope
 lda $000c,x
 ora $0014,x
 bne audio_stage_full_envelope
 lda $0008,x
 ora #$c0
 bra audio_stage_wav
audio_stage_full_envelope:
 lda #$b0
 sta $2143
 lda $000c,x
 asl
 asl
 asl
 asl
 ora $0008,x
 ora #$80
 sta $2141
 lda $0010,x
 asl
 asl
 asl
 asl
 asl
 ora $0014,x
 sta $2142
 jsr audio_commit_register
 lda #$80
audio_stage_wav:
 sta $2143
 lda $10
 sta $2141
 lda $0018,x
 sta $2142
 jsr audio_commit_register
 lda $0004,x
 and #$07
 ora #$98
 sta $2143
 lda $0019,x
 sta $2141
 lda $001c,x
 sta $2142
 jsr audio_commit_register
 stz $2143
 rep #$20
 rts

; A = WAV number, X = private PlayPanned argument frame (path,voice,pan,pitch,volume).
; Reuse the consumed arguments as the driver's (voice,sample,pitch,left,right) frame.
audio_play_panned:
 tay
 lda $0004,x
 sta $0000,x
 tya
 sta $0004,x
 lda $0008,x
 sta $00
 lda $000a,x
 sta $02
 lda $000c,x
 sta $0008,x
 lda $0010,x
 sta $000c,x
 lda $0002
 bmi pan_negative
 bne pan_full_right
 lda $0000
 beq pan_center
 cmp #$0080
 bcs pan_full_right
 eor #$ffff
 inc
 clc
 adc #$0080
 ldy #$0000
 bra pan_attenuate
pan_negative:
 cmp #$ffff
 bne pan_full_left
 lda $0000
 cmp #$ff80
 bcc pan_full_left
 clc
 adc #$0080
 beq pan_full_left
 ldy #$0001
pan_attenuate:
 ; A = linear gain (1..127). Only the low 16 product bits contribute
 ; to the DSP byte after rounding and shifting. Leave the hardware multiplier free.
 phy
 sta $00
 lda $0010,x
 sta $08
 lda #$0040
pan_product:
 lsr $0000
 bcc pan_no_add
 clc
 adc $0008
pan_no_add:
 asl $0008
 ldy $0000
 bne pan_product
 ply
 asl
 xba
 and #$00ff
 cpy #$0000
 beq pan_store_left
 sta $0010,x
 jmp audio_play_stereo_note
pan_store_left:
 sta $000c,x
 jmp audio_play_stereo_note
pan_full_left:
 stz $0010,x
 jmp audio_play_stereo_note
pan_full_right:
 stz $000c,x
 jmp audio_play_stereo_note
pan_center:
 jmp audio_play_note

; Stereo: stage voice/sample/pitch low, then commit pitch high and both levels.
audio_play_stereo_note:
 sep #$20
 lda $0000,x
 and #$07
 ora #$a0
 sta $2143
 lda $0004,x
 sta $2141
 lda $0008,x
 sta $2142
 jsr audio_commit_register
 lda $0009,x
 and #$3f
 ora #$40
 sta $2143
 lda $000c,x
 sta $2141
 lda $0010,x
 sta $2142
 jsr audio_commit_register
 stz $2143
 rep #$20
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

; Unsigned word magnitudes in $08 and $00. Return quotient in $08, remainder in $18.
; Consume the numerator MSB first. Byte-sized numerators need only eight rounds.
divide_u16:
 lda $08
 cmp $00
 bcs divide_word_setup
 sta $18
 stz $1a
 stz $08
 rts
divide_word_setup:
 ldx #$0010
 cmp #$0100
 bcs divide_word_start
 xba
 sta $08
 ldx #$0008
divide_word_start:
 lda #$0000
divide_word_bit:
 asl $08
 rol
 cmp $00
 bcc divide_word_next
 sbc $00
 inc $08
divide_word_next:
 dex
 bne divide_word_bit
 sta $18
 stz $1a
 rts

; Low 32 bits of $08 * $00, returned at $0c. Avoid the hardware multiplier:
; user code may own its registers. Two byte-sized operands fit in a word.
multiply_i32:
 ; A cell index times a runtime tile size often fits entirely in A.
 lda $02
 ora $0a
 bne multiply_i32_wide
 lda $08
 cmp #$1000
 bcs multiply_i32_wide
 ldx $00
 cpx #$0008
 beq multiply_by_eight
 cpx #$0010
 bne multiply_check_bytes
 asl
multiply_by_eight:
 asl
 asl
 asl
 sta $0c
 stz $0e
 rts
multiply_check_bytes:
 lda $0000
 ora $0008
 and #$ff00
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

; Y = byte offset in buffered OAM. The batch writer supplies x/y in $0c/$0e,
; packed tile/attributes in $08 and the size flag in $0a. Only $00 is scratch.
set_metasprite_part:
 lda $08
 sta $0202,y
 sep #$20
 lda $0c
 sta $0200,y
 lda $0e
 sta $0201,y
 lda $0d
 and #$01
 sta $00
 lda $0a
 jmp sprite_apply_size
