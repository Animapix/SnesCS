norom
org $000000
arch spc700
base $0200
if defined("group_mixer")
call mixer_init
endif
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
if defined("scene_banks") && not(defined("group_mixer"))
cmp a,#$e0
bne regular_command
jmp scene_receive
regular_command:
endif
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
if defined("group_mixer")
if defined("scene_banks")
jmp mixer_command
else
mov a,$f7
cmp a,#$20
bne check_group
jmp mixer_pan
check_group:
and a,#$fe
cmp a,#$d0
bne raw_register
jmp mixer_group
endif
raw_register:
endif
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
if defined("group_mixer")
call mixer_note
else
mov $f2,x
mov $f3,$06
inc x
mov $f2,x
mov $f3,$f6
endif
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

if defined("group_mixer")
; The DSP directory occupies $0300-$06ff. Place the optional mixer after it;
; AudioCompiler appends BRR samples after the assembled image.
assert pc() <= $0300
org $000500
base $0700
if defined("scene_banks")
mixer_command:
mov a,$f7
cmp a,#$e0
bne mixer_check_pan
jmp scene_receive
mixer_check_pan:
cmp a,#$20
beq mixer_pan_jump
and a,#$fe
cmp a,#$d0
beq mixer_group_jump
jmp raw_register
mixer_pan_jump:
jmp mixer_pan
mixer_group_jump:
jmp mixer_group
endif
mixer_init:
mov $09,#$80
mov $0a,#$80
mov $0b,#$70
mov x,#$73
mov a,#0
mixer_clear:
mov $20+x,a
dec x
bpl mixer_clear
ret

; X = voice register base. Keep both original levels and an initialized flag.
mixer_note:
mov a,$06
mov $20+x,a
mov a,$f6
mov $21+x,a
mov a,#1
mov $22+x,a
; An unset attenuation flag means unity. Both channels can be copied directly.
mov a,$23+x
bne mixer_note_scaled
mov $f2,x
mov $f3,$06
inc x
mov $f2,x
mov $f3,$f6
ret
mixer_note_scaled:
; The low byte of twice (gain XOR $80) is twice the DSP gain.
asl a
mov $0e,a
push y
mov y,a
mov a,$20+x
mul ya
mov $f2,x
mov $f3,y
inc x
mov y,$0e
mov a,$20+x
mul ya
mov $f2,x
mov $f3,y
pop y
ret
; Scale only managed volume writes. Y is the published timer accumulator.
mixer_channel:
cmp x,$0b
bcs mixer_effect_gain
mov a,$09
bra mixer_scale
mixer_effect_gain:
mov a,$0a
mixer_scale:
cmp a,#$80
beq mixer_unity
asl a
push y
mov y,a
mov a,$20+x
mul ya
mov a,y
pop y
bra mixer_write
mixer_unity:
mov a,$20+x
mixer_write:
mov $f2,x
mov $f3,a
ret

mixer_pan:
mov x,$f5
mov a,$f6
mov $20+x,a
call mixer_channel
mov a,x
and a,#$f0
mov x,a
mov a,#1
mov $22+x,a
jmp ack

mixer_group:
mov a,$f5
xcn a
mov $0b,a
mov a,$f7
and a,#1
bne mixer_effects
mov a,$f6
cmp a,$09
beq mixer_done
mov $09,a
mov $0c,$0b
mov x,#0
bra mixer_prepare
mixer_effects:
mov a,$f6
cmp a,$0a
beq mixer_done
mov $0a,a
mov $0c,#$80
mov x,$0b
mixer_prepare:
mov a,$f6
eor a,#$80
mov $0d,a
mixer_loop:
mov a,$0d
mov $23+x,a
mov a,$22+x
beq mixer_next
mov a,$0d
bne mixer_group_scaled
mov a,$20+x
mov $f2,x
mov $f3,a
inc x
mov a,$20+x
mov $f2,x
mov $f3,a
bra mixer_group_advance
mixer_group_scaled:
call mixer_note_scaled
mixer_group_advance:
dec x
mixer_next:
mov a,x
clrc
adc a,#$10
mov x,a
cmp x,$0c
bne mixer_loop
mixer_done:
jmp ack
endif
if defined("scene_banks")
if not(defined("group_mixer"))
assert pc() <= $0300
org $000500
base $0700
endif
; Three data ports and one handshake per packet. Y never wraps inside a
; packet: advance the base every 252 bytes, preserving arbitrary destinations.
scene_receive:
mov $10,$f5
mov $11,$f6
mov y,#0
mov $f7,#0
mov x,$f4
mov $f4,x
scene_wait:
cmp x,$f4
beq scene_wait
mov x,$f4
mov a,x
bmi scene_end
mov a,$f5
mov ($10)+y,a
inc y
mov a,$f6
mov ($10)+y,a
inc y
mov a,$f7
mov ($10)+y,a
mov $f4,x
inc y
cmp y,#252
bne scene_wait
mov a,$10
clrc
adc a,#252
mov $10,a
bcc scene_next_page
inc $11
scene_next_page:
mov y,#0
bra scene_wait
scene_end:
cmp a,#$82
beq scene_restart
jmp ack
scene_restart:
jmp $0200
endif
