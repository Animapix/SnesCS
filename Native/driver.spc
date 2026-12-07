norom
org $000000
arch spc700
base $0200
mov x,$f4
mov $f4,x
; Timer 0 counts at 8 kHz. Publish a 100 Hz clock on output port 2.
mov $fa,#80
mov $f1,#1
mov y,#0
mov $f6,y
mov $f7,#$53
poll_loop:
mov a,$fd
beq check_command
mov $00,y
clrc
adc a,$00
mov y,a
mov $f6,y
check_command:
cmp x,$f4
beq poll_loop
; Port 3 is normally zero (or the IPL start address high byte at boot).
mov a,$f7
cmp a,#$80
beq stage_note
and a,#$f8
cmp a,#$90
beq play_note
cmp a,#$a0
beq stage_stereo
cmp a,#$98
beq play_note
cmp a,#$b0
beq stage_envelope
and a,#$f0
cmp a,#$c0
beq stage_attack
and a,#$c0
cmp a,#$40
beq play_stereo
mov $f2,$f5
mov $f3,$f6
ack:
mov x,$f4
mov $f4,x
bra poll_loop

stage_envelope:
mov $07,$f5
mov $08,$f6
bra ack

stage_attack:
mov a,$f7
and a,#$0f
or a,#$80
mov $07,a
mov $08,#$e0
bra stage_note

stage_stereo:
mov a,$f7
and a,#7
mov $04,a
stage_note:
mov $01,$f5
mov $02,$f6
bra ack

play_stereo:
mov a,$f7
and a,#$3f
mov $05,a
mov $06,$f5
mov a,$04
bra voice_setup

play_note:
mov $05,$f5
mov $06,$f6
mov a,$f7
and a,#7
voice_setup:
mov x,a
mov a,voice_masks+x
mov $03,a
mov a,x
xcn a
mov x,a
; Commit both levels before key-on.
mov $f2,x
mov $f3,$06
inc x
mov $f2,x
mov $f3,$f6
inc x
mov $f2,x
mov $f3,$02
inc x
mov $f2,x
mov $f3,$05
inc x
mov $f2,x
mov $f3,$01
inc x
mov a,$f7
and a,#$f8
cmp a,#$98
bne direct_gain
mov $f2,x
mov $f3,$07
inc x
mov $f2,x
mov $f3,$08
bra key_on
direct_gain:
mov $f2,x
mov $f3,#0
inc x
inc x
mov $f2,x
mov $f3,#$7f
key_on:
mov $f2,#$5c
mov $f3,#0
mov $f2,#$4c
mov $f3,$03
jmp ack

voice_masks:
db $01,$02,$04,$08,$10,$20,$40,$80
