; Transfer queue entries for PoseSheet.ShowPose, see transfer-queue.asm for the queue layout.
; Emitted only in games that use it; the compiler fills {q+n} and {budget} the same way.

; In: A = pose in the block (negative when unknown), $14 = new pose, $18/$1a = run table
; address and bank, $1c/$1e = tiles address and bank, $16 = VRAM word of the block.
; The table comes from a [PoseSheet] (Compiler/Resources/Resources.PoseSheets.cs).
; Queues every run of the transition, or of the whole pose when the transition is not in
; the table, or nothing when the queue lacks entries or a run exceeds the budget.
; Returns 1 in $00 when queued. 16-bit registers. Uses $10-$1f, X and Y.
pose_queue:
 stz $00
 stz $02
 cmp #$0000
 bmi pose_whole
 sec                    ; word 1 + pose count + previous pose
 adc [$18]
 asl
 tay
 lda [$18],y
 beq pose_whole
 tay
pose_find:
 lda [$18],y
 cmp #$ffff
 beq pose_whole
 cmp $14
 beq pose_found
 iny
 iny
 iny
 iny
 bra pose_find
pose_found:
 iny
 iny
 lda [$18],y
 bra pose_list
pose_whole:
 lda $14
 inc a
 asl
 tay
 lda [$18],y
pose_list:
 tay
 lda [$18],y            ; run count
 beq pose_queued
 sta $12
 clc
 adc {q+4}
 cmp #$0011
 bcs pose_refused
 ldx {q+6}
 bne pose_budget
 ldx #{budget}
pose_budget:
 stx $10
 phy
 ldx $12
pose_check:
 iny
 iny
 iny
 iny
 iny
 iny
 lda [$18],y            ; bytes of the run
 cmp $10
 beq pose_fits
 bcs pose_too_large
pose_fits:
 dex
 bne pose_check
 ply
 iny
 iny
 ldx {q+0}
pose_store:
 lda [$18],y
 clc
 adc $16
 sta {q+8},x
 iny
 iny
 lda [$18],y
 clc
 adc $1c
 sta {q+10},x
 lda $1e
 and #$00ff
 sta {q+12},x
 iny
 iny
 lda [$18],y
 sta {q+14},x
 iny
 iny
 txa
 clc
 adc #$0008
 and #$007f
 tax
 inc {q+4}
 dec $12
 bne pose_store
 stx {q+0}
pose_queued:
 inc $00
 rts
pose_too_large:
 ply
pose_refused:
 rts
