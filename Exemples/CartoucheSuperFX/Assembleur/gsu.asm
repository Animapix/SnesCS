; Pendant que le GSU utilise la ROM, le S-CPU exécute la boucle en WRAM.
demarrer_puce:
 sep #$20
 stz $3034
 stz $3037
 lda #$18
 sta $303a
 ldx #$0000
copie_attente:
 lda attente_gsu,x
 sta.l $7f1000,x
 inx
 cpx #$000f
 bne copie_attente
 rep #$20
 lda #programme_gsu
 jsl $7f1000
 rts

attente_gsu:
 sta $301e
 sep #$20
attente_go:
 lda $3030
 and #$20
 bne attente_go
 rep #$20
 rtl

