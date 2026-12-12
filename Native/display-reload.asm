; Forced blank around a large reload of a streamed background, see Compiler/Translation/SdkFastPaths/Translator.Tilemap.cs.
; Emitted only in games that use it. The compiler replaces {display} with the address of Video.display (INIDISP as the
; game set it, XOR $80), {pending} with Video.pendingDisplay and {blanked} with a flag of its own.

; In: A = cells moved on one axis, Y = cells moved on the other, signed. 16-bit registers. Keeps X.
; More than two cells on either axis while the display is on: forced blank, and {blanked} = 1.
reload_blank:
 stz {blanked}
 cmp #$8000
 bcc reload_x
 eor #$ffff
 inc
reload_x:
 cmp #$0003
 bcs reload_large
 tya
 cmp #$8000
 bcc reload_y
 eor #$ffff
 inc
reload_y:
 cmp #$0003
 bcc reload_small
reload_large:
 lda {display}
 and #$0080
 beq reload_small
 inc {blanked}
 sep #$20
 lda #$80
 sta $2100
 rep #$20
reload_small:
 rts

; After the transfers: the display the game set comes back at once if vertical blank is not over, else
; {pending} = 1 and the next WaitForFrame puts it back. 16-bit registers. Keeps X.
reload_show:
 lda {blanked}
 beq reload_shown
 lda {display}
 eor #$0080
 sep #$20
 bit $4212
 bpl reload_later
 sta $2100
 rep #$20
 rts
reload_later:
 rep #$20
 lda #$0001
 sta {pending}
reload_shown:
 rts
