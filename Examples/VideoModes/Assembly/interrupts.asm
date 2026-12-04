activer_interruptions:
 sep #$20
 lda #$60
 sta $4209
 stz $420a
 lda #$a1
 sta $4200
 rep #$20
 cli
 rts
vecteur_irq:
 php
 rep #$20
 pha
 sep #$20
 lda.l $004211
 lda.l $7f2000
 inc
 sta.l $7f2000
 rep #$20
 pla
 plp
 rti
vecteur_nmi:
 php
 rep #$20
 pha
 sep #$20
 lda.l $004210
 lda.l $7f2001
 inc
 sta.l $7f2001
 rep #$20
 pla
 plp
 rti
