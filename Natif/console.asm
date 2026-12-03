; A et les index sont sur 16 bits à chaque frontière de méthode.
; $0000/$0002 = temporaire 32 bits, $0004 = prochain objet, $0006 = temporaire.
; $0200..$041f = image OAM. Les objets résident en banque $7e à partir de $2000.
reset:
 sei
 clc
 xce
 cld
 rep #$30
 ldx #$1fff
 txs
 lda #$0000
 tcd
 phk
 plb
 sep #$20
 lda #$80
 sta $2100
 stz $4200
 stz $420b
 stz $420c
 rep #$20
 lda #$2000
 sta $0004
 jmp main
interrupt:
 rti
fault:
 sep #$20
 lda #$80
 sta $2100
 stz $2121
 lda #$1f
 sta $2122
 stz $2122
 stz $212c
 lda #$0f
 sta $2100
stop:
 stp
 jmp stop

video:
 sep #$20
 lda #$80
 sta $2100
 sta $2115
 stz $2116
 stz $2117
 ; DMA 0, mode 1 vers les deux ports VRAM.
 lda #$01
 sta $4300
 lda #$18
 sta $4301
 stz $4304
 rep #$20
 lda #tiles
 sta $4302
 lda #$1800
 sta $4305
 sep #$20
 lda #$01
 sta $420b
 stz $2121
 lda #$c4
 sta $2122
 lda #$28
 sta $2122
 lda #$80
 sta $2121
 stz $4300
 lda #$22
 sta $4301
 rep #$20
 lda #palette
 sta $4302
 lda #$0020
 sta $4305
 sep #$20
 lda #$01
 sta $420b
 lda #$a0
 sta $2101
 lda #$01
 sta $2105
 stz $2133
 stz $2130
 stz $2131
 stz $212d
 stz $212e
 stz $212f
 lda #$10
 sta $212c
 rep #$20
 ldx #$0000
hide:
 lda #$e000
 sta $0200,x
 stz $0202,x
 inx
 inx
 inx
 inx
 cpx #$0200
 bne hide
clear_high:
 stz $0200,x
 inx
 inx
 cpx #$0220
 bne clear_high
 sep #$20
 lda #$01
 sta $4200
 jsr upload
 lda #$0f
 sta $2100
 rep #$20
 rts

frame:
 sep #$20
visible_wait:
 lda $4212
 bmi visible_wait
blank_wait:
 lda $4212
 bpl blank_wait
 jsr upload
pad_wait:
 lda $4212
 and #$01
 bne pad_wait
 rep #$20
 rts

upload:
 stz $2102
 stz $2103
 stz $4300
 lda #$04
 sta $4301
 rep #$20
 lda #$0200
 sta $4302
 lda #$0220
 sta $4305
 sep #$20
 stz $4304
 lda #$01
 sta $420b
 rts
