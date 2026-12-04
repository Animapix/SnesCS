; The main CPU uploads audio through the SPC700 boot ROM using 8-bit APU port writes.
install_audio_driver:
 lda $2140
 cmp #$bbaa
 bne install_audio_driver
 sep #$20
 stz $2142
 lda #$02
 sta $2143
 lda #$01
 sta $2141
 lda #$cc
 sta $2140
audio_wait_ready:
 cmp $2140
 bne audio_wait_ready
 rep #$20
 stz $0024
 ldx #$0000
audio_upload_block:
 phx
 ldx $0024
 lda audio_block_table,x
 sta $0020
 ; Each long address occupies four bytes in the table.
 inx
 inx
 lda audio_block_table,x
 sta $0022
 inx
 inx
 stx $0024
 plx
 ldy #$0000
 sep #$20
audio_upload_byte:
 lda [$20],y
 sta $2141
 txa
 sta $2140
audio_ack:
 cmp $2140
 bne audio_ack
 inx
 cpx #audio_image_size
 beq audio_upload_done
 iny
 cpy #$1000
 bne audio_upload_byte
 rep #$20
 bra audio_upload_block
audio_upload_done:
 stz $2142
 lda #$02
 sta $2143
 stz $2141
 txa
 inc
 bne audio_start_driver
 inc
audio_start_driver:
 sta $2140
audio_wait_started:
 lda $2143
 cmp #$53
 bne audio_wait_started
 rep #$20
 rts
