; Transfer queue for Video.QueueVram, QueuePalette and QueueTiles.
; The compiler replaces {q+n} with addresses in low WRAM and {budget} with the default
; bytes per frame of the region. Header: write offset +0, read offset +2, count +4,
; budget +6 (0 = default). Then 16 entries of 8 bytes from +8: destination +0,
; source address +2, source bank +4, kind +5 (0 VRAM, 1 CGRAM, 2 OBJ block), byte count +6.
; Kind 2 is a square OBJ block: +6 tiles per side, +7 source stride in tiles.
; Scratch: $10-$1f in the SDK direct page. Uses DMA channel 1.

; X = frame of Video.Enqueue: address +0, destination +4, byte count +8, kind +12.
; 16-bit registers. Returns 1 in $00 when the copy is queued, 0 when it is refused.
; The exit comes first so that every check reaches it with a short branch.
push_done:
 rts
transfer_push:
 stz $00
 stz $02
 lda {q+4}
 cmp #$0010
 bcs push_done
 ldy {q+6}
 bne push_budget
 ldy #{budget}
push_budget:
 sty $10
 lda $000a,x            ; byte count: 1 to the budget
 bne push_done
 lda $0008,x
 beq push_done
 cmp $10
 beq push_size
 bcs push_done
push_size:
 lda $0002,x            ; source: 24 bits, within one bank
 and #$ff00
 bne push_done
 lda $0000,x
 clc
 adc $0008,x
 bcc push_source
 bne push_done
push_source:
 lda $0006,x
 bne push_done
 lda $000c,x
 bne push_cgram
 lda $0004,x            ; VRAM word address
 cmp #$8000
 bcs push_done
 bra push_store
push_cgram:
 lda $0004,x            ; palette entry, and the colors must end at entry 255
 cmp #$0100
 bcs push_done
 asl
 clc
 adc $0008,x
 cmp #$0201
 bcs push_done
push_store:
 ldy {q+0}
 lda $0004,x
 sta {q+8},y
 lda $0000,x
 sta {q+10},y
 lda $000c,x
 xba
 and #$ff00
 sta $10
 lda $0002,x
 and #$00ff
 ora $10
 sta {q+12},y
 lda $0008,x
 sta {q+14},y
 tya
 clc
 adc #$0008
 and #$007f
 sta {q+0}
 inc {q+4}
 inc $00
 rts

; X = frame of Video.EnqueueBlock: address +0, VRAM word +4, side +8, source stride +12.
; Returns 1 in $00 when the block is queued, 0 when it is refused.
transfer_push_block:
 stz $00
 stz $02
 lda $0000,x
 sta $18
 lda $0002,x
 sta $1a
 lda $0004,x
 sta $1c
 lda $000c,x
 xba
 ora $0008,x
 sta $1e
 jsr queue_block
 bcc push_block_end
 inc $00
push_block_end:
 rts

; Queues a square OBJ block of side × side tiles: side rows of side tiles, 256 VRAM words
; apart, read from rows of the PNG tiles that are stride tiles apart. The caller checks
; the geometry. In: $18 source address, $1a source bank, $1c VRAM word, $1e side in the
; low byte and stride in the high byte. Out: carry set when queued. Uses $10, $14 and Y.
queue_block:
 lda {q+4}
 cmp #$0010
 bcs queue_block_refused
 lda $1e
 and #$00ff
 asl
 tay
 lda block_bytes,y
 sta $14
 ldy {q+6}
 bne queue_block_budget
 ldy #{budget}
queue_block_budget:
 sty $10
 lda $14
 cmp $10
 beq queue_block_store
 bcs queue_block_refused
queue_block_store:
 ldy {q+0}
 lda $1c
 sta {q+8},y
 lda $18
 sta {q+10},y
 lda $1a
 and #$00ff
 ora #$0200
 sta {q+12},y
 lda $1e
 sta {q+14},y
 tya
 clc
 adc #$0008
 and #$007f
 sta {q+0}
 inc {q+4}
 sec
 rts
queue_block_refused:
 clc
 rts

; Bytes of a square OBJ block of 0 to 8 tiles per side: 32 × side × side.
block_bytes:
 .byte $00,$00,$20,$00,$80,$00,$20,$01,$00,$02,$20,$03,$80,$04,$20,$06,$00,$08

; Called by WaitForFrame at the start of vertical blank, after the OAM copy.
; 8-bit A and 16-bit X/Y on entry and exit. Sends the queued copies in order while they
; fit in the budget. A copy larger than the budget goes alone at the start of a frame.
frame_transfers:
 rep #$20
 lda {q+4}
 bne transfers_start
 sep #$20
 rts
transfers_start:
 ldy {q+6}
 bne transfers_budget
 ldy #{budget}
transfers_budget:
 sty $10                ; bytes still allowed in this frame
 stz $12                ; nonzero once a copy has been sent
 ldx {q+2}
transfers_next:
 lda {q+12},x           ; kind in the high byte
 cmp #$0200
 bcc transfers_linear
 lda {q+14},x           ; OBJ block: bytes from the side
 and #$00ff
 asl
 tay
 lda block_bytes,y
 bra transfers_length
transfers_linear:
 lda {q+14},x
transfers_length:
 sta $14
 lda $10
 sec
 sbc $14
 bcs transfers_send
 lda $12
 beq transfers_alone
 jmp transfers_stop
transfers_alone:
 lda #$0000
transfers_send:
 sta $10
 inc $12
 sep #$20
 lda {q+12},x
 sta $4314
 lda {q+13},x
 beq transfers_vram
 cmp #$02
 beq transfers_block
 lda {q+8},x            ; palette entry
 sta $2121
 rep #$20
 lda #$2200             ; one register, CGDATA
 bra transfers_linear_start
transfers_vram:
 lda #$80
 sta $2115
 rep #$20
 lda {q+8},x
 sta $2116
 lda #$1801             ; two registers, VMDATAL then VMDATAH
transfers_linear_start:
 sta $4310
 lda $14
 sta $4315
 lda {q+10},x
 sta $4312
 sep #$20
 lda #$02
 sta $420b
 rep #$20
 bra transfers_advance
transfers_block:
 lda #$80
 sta $2115
 rep #$20
 lda {q+14},x
 and #$00ff
 sta $16                ; rows left
 asl
 asl
 asl
 asl
 asl
 sta $18                ; bytes per row
 lda {q+15},x
 and #$00ff
 asl
 asl
 asl
 asl
 asl
 sta $1a                ; source bytes between two rows
 lda {q+10},x
 sta $1c
 lda {q+8},x
 sta $1e
 lda #$1801
 sta $4310
transfers_block_row:
 lda $1e
 sta $2116
 lda $1c
 sta $4312
 lda $18
 sta $4315
 sep #$20
 lda #$02
 sta $420b
 rep #$20
 lda $1c
 clc
 adc $1a
 sta $1c
 lda $1e
 clc
 adc #$0100             ; next row of 16 OBJ tiles
 sta $1e
 dec $16
 bne transfers_block_row
transfers_advance:
 txa
 clc
 adc #$0008
 and #$007f
 tax
 dec {q+4}
 beq transfers_stop
 jmp transfers_next
transfers_stop:
 stx {q+2}
 sep #$20
 rts
