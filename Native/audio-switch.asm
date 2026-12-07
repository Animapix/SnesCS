; The boot uploader installed the driver and initialized all 256 directory
; entries. Replace only registered directory entries and BRR data.
switch_audio_bank:
 asl a
 tax
 lda audio_bank_offsets,x
 tax
scene_block:
 lda audio_block_table,x
 sta $0026
 inx
 inx
 lda audio_block_table,x
 sta $2141
 inx
 inx
 lda audio_block_table,x
 sta $0020
 inx
 inx
 lda audio_block_table,x
 sta $0022
 inx
 inx
 sep #$20
 lda #$e0
 sta $2143
 jsr audio_commit_register
 ldy #$0000
scene_packet:
 rep #$20
 lda [$20],y
 sta $2141
 iny
 iny
 sep #$20
 lda [$20],y
 sta $2143
 lda $2140
 inc
 and #$7f
 sta $2140
scene_packet_ack:
 cmp $2140
 bne scene_packet_ack
 iny
 cpy $0026
 bne scene_packet
 rep #$20
 lda audio_block_table,x
 beq scene_last
 sep #$20
 lda #$81
 sta $2140
scene_block_ack:
 cmp $2140
 bne scene_block_ack
 rep #$20
 bra scene_block
scene_last:
 sep #$20
 lda #$82
 sta $2140
scene_wait_restart:
 lda $2143
 cmp #$53
 bne scene_wait_restart
 stz $2143
 rep #$20
 rts
