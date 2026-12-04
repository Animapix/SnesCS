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
attente:
mov a,$fd
beq commande
mov $00,y
clrc
adc a,$00
mov y,a
mov $f6,y
commande:
cmp x,$f4
beq attente
mov $f2,$f5
mov $f3,$f6
mov x,$f4
mov $f4,x
bra attente
