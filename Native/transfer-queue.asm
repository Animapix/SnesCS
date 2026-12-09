; Transfer queue for Video.QueueVram, QueuePalette and QueueTiles.
; The compiler replaces {q+n} with addresses in low WRAM and {budget} with the default
; bytes per frame of the region. Header: write offset +0, read offset +2, count +4,
; budget +6 (0 = default). Then 16 entries of 8 bytes from +8: destination +0,
; source address +2, source bank +4, kind +5 (0 VRAM, 1 CGRAM), byte count +6.
; Scratch: $10-$13 in the SDK direct page. Uses DMA channel 1.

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

; Called by WaitForFrame at the start of vertical blank, after the OAM copy.
; 8-bit A and 16-bit X/Y on entry and exit. Sends the queued copies in order while they
; fit in the budget. A copy larger than the budget goes alone at the start of a frame.
frame_transfers:
 rep #$20
 lda {q+4}
 beq transfers_exit
 ldy {q+6}
 bne transfers_budget
 ldy #{budget}
transfers_budget:
 sty $10                ; bytes still allowed in this frame
 stz $12                ; nonzero once a copy has been sent
 ldx {q+2}
transfers_next:
 lda $10
 sec
 sbc {q+14},x
 bcs transfers_send
 lda $12
 bne transfers_stop
 lda #$0000
transfers_send:
 sta $10
 inc $12
 lda {q+14},x
 sta $4315
 lda {q+10},x
 sta $4312
 sep #$20
 lda {q+12},x
 sta $4314
 lda {q+13},x
 bne transfers_cgram
 lda #$80
 sta $2115
 rep #$20
 lda {q+8},x
 sta $2116
 lda #$1801             ; two registers, VMDATAL then VMDATAH
 bra transfers_start
transfers_cgram:
 lda {q+8},x
 sta $2121
 rep #$20
 lda #$2200             ; one register, CGDATA
transfers_start:
 sta $4310
 sep #$20
 lda #$02
 sta $420b
 rep #$20
 txa
 clc
 adc #$0008
 and #$007f
 tax
 dec {q+4}
 bne transfers_next
transfers_stop:
 stx {q+2}
transfers_exit:
 sep #$20
 rts
