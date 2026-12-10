; MemoryView natives. X points at the Int32 arguments. 16-bit A/X/Y on entry and exit.
; Scratch: $10-$1b of the SDK direct page.

; AddressOf(array): first element of a byte array on the WRAM heap, after its 4-byte header.
memory_address_of:
 lda $0000,x
 clc
 adc #$0004
 sta $00
 lda #$007e
 sta $02
 rts

; Copy(source, target, count): count from 1 to 65,535 within the checks of MemoryView.CopyTo.
; [$10] source, [$14] target, $18 count. Copies upward, or downward when the target starts inside the
; source, so that overlapping ranges behave as through a buffer. Long pointers carry into the next bank.
memory_copy:
 lda $0000,x
 sta $10
 lda $0002,x
 sta $12
 lda $0004,x
 sta $14
 lda $0006,x
 sta $16
 lda $0008,x
 sta $18
 ; Downward when source < target < source + count (24-bit compare of target - source with count).
 lda $14
 sec
 sbc $10
 sta $1a
 lda $16
 sbc $12
 bne memory_up          ; target below the source or 64 KB away or more
 lda $1a
 beq memory_done        ; same place
 cmp $18
 bcc memory_down
memory_up:
 sep #$20
 ldy #$0000
memory_up_byte:
 lda [$10],y
 sta [$14],y
 iny
 cpy $18
 bne memory_up_byte
 rep #$20
memory_done:
 rts
memory_down:
 sep #$20
 ldy $18
memory_down_byte:
 dey
 lda [$10],y
 sta [$14],y
 cpy #$0000
 bne memory_down_byte
 rep #$20
 rts
