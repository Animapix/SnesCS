; While the GSU uses the ROM, the S-CPU runs the loop in WRAM.
start_chip:
 sep #$20
 stz $3034
 stz $3037
 lda #$18
 sta $303a
 ldx #$0000
copy_wait_loop:
 lda gsu_wait_loop,x
 sta.l $7f1000,x
 inx
 cpx #$000f
 bne copy_wait_loop
 rep #$20
 lda #gsu_program
 jsl $7f1000
 rts

gsu_wait_loop:
 sta $301e
 sep #$20
wait_go:
 lda $3030
 and #$20
 bne wait_go
 rep #$20
 rtl

