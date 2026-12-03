norom
org $000000
arch spc700
base $0200
mov x,$f4
mov $f4,x
mov $f7,#$53
attente:
cmp x,$f4
beq attente
mov $f2,$f5
mov $f3,$f6
mov x,$f4
mov $f4,x
bra attente
