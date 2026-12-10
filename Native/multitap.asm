; Multitap.ReadSockets: reads sockets C and D of a multitap in port 2 through $4017.
; WRIO bit 7 low selects them; it goes back high for the next automatic reading.
; Returns socket C in $00 and socket D in $02, first bit read (B) in bit 15. 16-bit A/X/Y on entry and exit.
; The 16-bit read of $4017 also reads $4018, which has no effect.
multitap_sockets:
 sep #$20
 lda #$7f
 sta $4201
 lda #$01
 sta $4016
 stz $4016
 rep #$20
 stz $00
 stz $02
 ldx #$0010
multitap_bit:
 lda $4017
 lsr a
 rol $00
 lsr a
 rol $02
 dex
 bne multitap_bit
 sep #$20
 lda #$ff
 sta $4201
 rep #$20
 rts
