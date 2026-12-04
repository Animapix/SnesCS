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
 jsr video_blank
 sep #$20
 lda #$0f
 sta $2100
 rep #$20
 rts

video_blank:
 sep #$20
 lda #$80
 sta $2100
 sta $2115
 ; Start with a black backdrop. Sprite tiles and palettes belong to the game.
 stz $2121
 stz $2122
 stz $2122
 jsr video_setup
 rep #$20
 rts

video_setup:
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
 rts

; X points to the C# argument frame (four bytes per argument):
; slot, x, y, tile, palette, priority, flipX, flipY, large.
set_sprite:
 lda $0002,x
 bne sprite_ignore
 lda $0000,x
 cmp #$0080
 bcc sprite_write
sprite_ignore:
 rts
sprite_write:
 asl
 asl
 tay
 sep #$20
 lda $0004,x
 sta $0200,y
 lda $0008,x
 sta $0201,y
 lda $000c,x
 sta $0202,y
 lda $0014,x
 and #$03
 asl
 asl
 asl
 asl
 sta $0000
 lda $0010,x
 and #$07
 asl
 ora $0000
 sta $0000
 lda $000d,x
 and #$01
 ora $0000
 sta $0000
 lda $0018,x
 beq sprite_no_flip_x
 lda $0000
 ora #$40
 sta $0000
sprite_no_flip_x:
 lda $001c,x
 beq sprite_no_flip_y
 lda $0000
 ora #$80
 sta $0000
sprite_no_flip_y:
 lda $0000
 sta $0203,y
 lda $0005,x
 and #$01
 sta $0000
 lda $0020,x
 beq sprite_small
 lda $0000
 ora #$02
 sta $0000
sprite_small:
 rep #$20
 lda $0000,x
 lsr
 lsr
 tay
 lda $0000,x
 and #$0003
 tax
 sep #$20
 lda #$03
 cpx #$0000
 beq sprite_merge
sprite_shift:
 asl
 asl
 asl $0000
 asl $0000
 dex
 bne sprite_shift
sprite_merge:
 eor #$ff
 and $0400,y
 ora $0000
 sta $0400,y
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
