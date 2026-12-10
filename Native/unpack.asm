; Packed.Unpack: expands the chunks written by Compiler/Resources/Resources.Unpack.cs into a byte array in WRAM.
; X points at the Int32 arguments: directory address, array reference, offset. 16-bit A/X/Y on entry and exit.
; Tokens: 0-127 literal of n + 1 bytes; 128-255 copy of (n & 127) + 3 bytes at the distance in the next word.
; Copies stay in bank $7E, where the heap lives: MVN copies byte after byte upward, so a copy that overlaps
; its own output repeats the pattern as intended. Scratch: $0c-$0f and $10-$1f of the SDK direct page.
unpack_expand:
 lda $0000,x
 sta $1a
 lda $0002,x
 sta $1c                ; [$1a]: directory
 lda $0004,x
 clc
 adc #$0004             ; first element, after the array header
 clc
 adc $0008,x
 sta $14
 lda #$007e
 sta $16                ; [$14]: destination
 ldy #$0004
 lda [$1a],y
 sta $1e                ; chunks left
 ldy #$0006
unpack_chunk:
 lda $1e
 beq unpack_done
 dec $1e
 lda [$1a],y
 sta $10
 iny
 iny
 lda [$1a],y
 and #$00ff
 sta $12                ; [$10]: payload
 iny
 iny
 lda [$1a],y
 sta $18                ; bytes left in the chunk
 iny
 iny
 phy
 jsr unpack_tokens
 ply
 bra unpack_chunk
unpack_done:
 rts

unpack_tokens:
 lda $18
 beq unpack_end
 lda [$10]
 and #$00ff
 inc $10
 cmp #$0080
 bcs unpack_copy
 inc a                  ; literal of n + 1 bytes, copied by words
 sta $0e
 lda $18
 sec
 sbc $0e
 sta $18
 ldy #$0000
 lda $0e
 lsr a
 tax
 beq unpack_odd
unpack_words:
 lda [$10],y
 sta [$14],y
 iny
 iny
 dex
 bne unpack_words
unpack_odd:
 lda $0e
 lsr a
 bcc unpack_advance
 sep #$20
 lda [$10],y
 sta [$14],y
 rep #$20
 iny
unpack_advance:
 tya
 clc
 adc $10
 sta $10
 tya
 clc
 adc $14
 sta $14
 bra unpack_tokens
unpack_end:
 rts
unpack_copy:
 and #$007f
 clc
 adc #$0003
 sta $0e
 lda $18
 sec
 sbc $0e
 sta $18
 lda [$10]
 sta $0c                ; distance
 inc $10
 inc $10
 lda $14
 sec
 sbc $0c
 tax
 ldy $14
 lda $0e
 dec a
 phb
 mvn $7e,$7e
 plb
 sty $14
 bra unpack_tokens
