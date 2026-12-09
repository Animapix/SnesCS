; The S-CPU sets the start address and releases the reset.
start_chip:
 lda #sa1_program
 sta $2203
 sep #$20
 stz $2200
 rep #$20
 rts

; Run by the SA-1. The S-CPU reads the message at $2300.
sa1_program:
 sei
 sep #$20
 lda #$07
 sta $2209
sa1_repos:
 bra sa1_repos
