; Expands the blocks written by Compiler/Resources/Resources.Packed.cs into VRAM.
; X points at the directory address and block count. 16-bit A/X/Y on entry and exit.
; Scratch: $10-$1d in the SDK direct page. Uses DMA channel 1. Each payload and directory fits one bank.
; The compiler already chose how each packet is written: the header indexes a jump table,
; and CPU packets jump into unrolled loops, so the routine never compares counts.
write_packed_blocks:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 lda $0004,x
 sta $14
 lda #$1801             ; DMA mode 1 (VMDATAL then VMDATAH), destination $2118
 sta $4310
packed_next_block:
 ldy #$0000
 lda [$10],y
 sta $16
 iny
 iny
 lda [$10],y
 sta $18
 sep #$20
 sta $4314              ; DMA source bank for the whole block
 rep #$20
 iny
 iny
 lda [$10],y
 bmi packed_raw         ; bit 15 marks a block stored as it is
 ldy #$0000
packed_packet:
 lda [$16],y
 iny
 and #$00ff
 asl
 tax
 lda [$16],y            ; first word of the packet, used by CPU literals and repeats
 jmp (packed_table,x)

packed_raw:
 and #$7fff
 sta $4315
 lda $16
 sta $4312
 sep #$20
 lda #$02
 sta $420b
 rep #$20
packed_block_done:
 lda $10
 clc
 adc #$0006
 sta $10
 dec $14
 beq packed_finished
 jmp packed_next_block
packed_finished:
 rts

; Headers 128-191: X = 2 * header, so the byte count is X - 254.
packed_dma_literal:
 txa
 sec
 sbc #$00fe
 sta $4315
 sta $1c
 tya
 clc
 adc $16
 sta $4312
 sep #$20
 lda #$02
 sta $420b
 rep #$20
 tya
 clc
 adc $1c
 tay
 jmp packed_packet

; Headers 192-255: the byte count is X - 382. A fixed source repeats one byte in both halves.
packed_dma_repeat:
 txa
 sec
 sbc #$017e
 sta $4315
 lda #$1809
 sta $4310
 tya
 clc
 adc $16
 sta $4312
 sep #$20
 lda #$02
 sta $420b
 rep #$20
 lda #$1801
 sta $4310
 iny
 iny
 jmp packed_packet

; Literal of n words: enter n copies before the end, after the first LDA (A holds that word).
packed_literal:
 lda [$16],y
packed_literal_63:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_62:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_61:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_60:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_59:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_58:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_57:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_56:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_55:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_54:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_53:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_52:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_51:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_50:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_49:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_48:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_47:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_46:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_45:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_44:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_43:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_42:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_41:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_40:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_39:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_38:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_37:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_36:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_35:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_34:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_33:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_32:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_31:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_30:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_29:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_28:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_27:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_26:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_25:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_24:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_23:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_22:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_21:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_20:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_19:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_18:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_17:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_16:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_15:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_14:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_13:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_12:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_11:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_10:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_9:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_8:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_7:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_6:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_5:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_4:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_3:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_2:
 sta $2118
 iny
 iny
 lda [$16],y
packed_literal_1:
 sta $2118
 iny
 iny
packed_literal_end:
 jmp packed_packet

; Repeat of n words: enter n stores before the end. A holds the word.
packed_repeat:
packed_repeat_64:
 sta $2118
packed_repeat_63:
 sta $2118
packed_repeat_62:
 sta $2118
packed_repeat_61:
 sta $2118
packed_repeat_60:
 sta $2118
packed_repeat_59:
 sta $2118
packed_repeat_58:
 sta $2118
packed_repeat_57:
 sta $2118
packed_repeat_56:
 sta $2118
packed_repeat_55:
 sta $2118
packed_repeat_54:
 sta $2118
packed_repeat_53:
 sta $2118
packed_repeat_52:
 sta $2118
packed_repeat_51:
 sta $2118
packed_repeat_50:
 sta $2118
packed_repeat_49:
 sta $2118
packed_repeat_48:
 sta $2118
packed_repeat_47:
 sta $2118
packed_repeat_46:
 sta $2118
packed_repeat_45:
 sta $2118
packed_repeat_44:
 sta $2118
packed_repeat_43:
 sta $2118
packed_repeat_42:
 sta $2118
packed_repeat_41:
 sta $2118
packed_repeat_40:
 sta $2118
packed_repeat_39:
 sta $2118
packed_repeat_38:
 sta $2118
packed_repeat_37:
 sta $2118
packed_repeat_36:
 sta $2118
packed_repeat_35:
 sta $2118
packed_repeat_34:
 sta $2118
packed_repeat_33:
 sta $2118
packed_repeat_32:
 sta $2118
packed_repeat_31:
 sta $2118
packed_repeat_30:
 sta $2118
packed_repeat_29:
 sta $2118
packed_repeat_28:
 sta $2118
packed_repeat_27:
 sta $2118
packed_repeat_26:
 sta $2118
packed_repeat_25:
 sta $2118
packed_repeat_24:
 sta $2118
packed_repeat_23:
 sta $2118
packed_repeat_22:
 sta $2118
packed_repeat_21:
 sta $2118
packed_repeat_20:
 sta $2118
packed_repeat_19:
 sta $2118
packed_repeat_18:
 sta $2118
packed_repeat_17:
 sta $2118
packed_repeat_16:
 sta $2118
packed_repeat_15:
 sta $2118
packed_repeat_14:
 sta $2118
packed_repeat_13:
 sta $2118
packed_repeat_12:
 sta $2118
packed_repeat_11:
 sta $2118
packed_repeat_10:
 sta $2118
packed_repeat_9:
 sta $2118
packed_repeat_8:
 sta $2118
packed_repeat_7:
 sta $2118
packed_repeat_6:
 sta $2118
packed_repeat_5:
 sta $2118
packed_repeat_4:
 sta $2118
packed_repeat_3:
 sta $2118
packed_repeat_2:
 sta $2118
packed_repeat_1:
 sta $2118
packed_repeat_end:
 iny
 iny
 jmp packed_packet

packed_table:
 .word packed_block_done
 .word packed_literal_1
 .word packed_literal_2
 .word packed_literal_3
 .word packed_literal_4
 .word packed_literal_5
 .word packed_literal_6
 .word packed_literal_7
 .word packed_literal_8
 .word packed_literal_9
 .word packed_literal_10
 .word packed_literal_11
 .word packed_literal_12
 .word packed_literal_13
 .word packed_literal_14
 .word packed_literal_15
 .word packed_literal_16
 .word packed_literal_17
 .word packed_literal_18
 .word packed_literal_19
 .word packed_literal_20
 .word packed_literal_21
 .word packed_literal_22
 .word packed_literal_23
 .word packed_literal_24
 .word packed_literal_25
 .word packed_literal_26
 .word packed_literal_27
 .word packed_literal_28
 .word packed_literal_29
 .word packed_literal_30
 .word packed_literal_31
 .word packed_literal_32
 .word packed_literal_33
 .word packed_literal_34
 .word packed_literal_35
 .word packed_literal_36
 .word packed_literal_37
 .word packed_literal_38
 .word packed_literal_39
 .word packed_literal_40
 .word packed_literal_41
 .word packed_literal_42
 .word packed_literal_43
 .word packed_literal_44
 .word packed_literal_45
 .word packed_literal_46
 .word packed_literal_47
 .word packed_literal_48
 .word packed_literal_49
 .word packed_literal_50
 .word packed_literal_51
 .word packed_literal_52
 .word packed_literal_53
 .word packed_literal_54
 .word packed_literal_55
 .word packed_literal_56
 .word packed_literal_57
 .word packed_literal_58
 .word packed_literal_59
 .word packed_literal_60
 .word packed_literal_61
 .word packed_literal_62
 .word packed_literal_63
 .word packed_repeat_1
 .word packed_repeat_2
 .word packed_repeat_3
 .word packed_repeat_4
 .word packed_repeat_5
 .word packed_repeat_6
 .word packed_repeat_7
 .word packed_repeat_8
 .word packed_repeat_9
 .word packed_repeat_10
 .word packed_repeat_11
 .word packed_repeat_12
 .word packed_repeat_13
 .word packed_repeat_14
 .word packed_repeat_15
 .word packed_repeat_16
 .word packed_repeat_17
 .word packed_repeat_18
 .word packed_repeat_19
 .word packed_repeat_20
 .word packed_repeat_21
 .word packed_repeat_22
 .word packed_repeat_23
 .word packed_repeat_24
 .word packed_repeat_25
 .word packed_repeat_26
 .word packed_repeat_27
 .word packed_repeat_28
 .word packed_repeat_29
 .word packed_repeat_30
 .word packed_repeat_31
 .word packed_repeat_32
 .word packed_repeat_33
 .word packed_repeat_34
 .word packed_repeat_35
 .word packed_repeat_36
 .word packed_repeat_37
 .word packed_repeat_38
 .word packed_repeat_39
 .word packed_repeat_40
 .word packed_repeat_41
 .word packed_repeat_42
 .word packed_repeat_43
 .word packed_repeat_44
 .word packed_repeat_45
 .word packed_repeat_46
 .word packed_repeat_47
 .word packed_repeat_48
 .word packed_repeat_49
 .word packed_repeat_50
 .word packed_repeat_51
 .word packed_repeat_52
 .word packed_repeat_53
 .word packed_repeat_54
 .word packed_repeat_55
 .word packed_repeat_56
 .word packed_repeat_57
 .word packed_repeat_58
 .word packed_repeat_59
 .word packed_repeat_60
 .word packed_repeat_61
 .word packed_repeat_62
 .word packed_repeat_63
 .word packed_repeat_64
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_literal
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
 .word packed_dma_repeat
