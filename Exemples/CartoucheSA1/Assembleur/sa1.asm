; Le S-CPU choisit l'adresse de démarrage et relâche le reset.
demarrer_puce:
 lda #programme_sa1
 sta $2203
 sep #$20
 stz $2200
 rep #$20
 rts

; Exécuté par le SA-1. Le S-CPU lit le message dans $2300.
programme_sa1:
 sei
 sep #$20
 lda #$07
 sta $2209
sa1_repos:
 bra sa1_repos
