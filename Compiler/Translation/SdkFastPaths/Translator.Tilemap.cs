// SPDX-License-Identifier: MPL-2.0
sealed partial class Translator
{
    // Address of a static of SuperNes.Video: display, the copy of INIDISP XOR $80, or pendingDisplay.
    int DisplayStatic(System.Reflection.MethodBase method, string name)
    {
        var field = method.DeclaringType!.Assembly.GetType("SuperNes.Video")?.GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException($"Missing Video.{name}");
        return StaticAddress(field);
    }

    /// <summary>Addresses of Video.display, Video.pendingDisplay and the flag of Native/display-reload.asm when a
    /// streamed background uses them: Program then emits that file, and WaitForFrame restores INIDISP.</summary>
    public (int Display, int Pending, int Blanked)? DisplayReload { get; private set; }

    // A reload of more than two columns or rows of a streamed background, while the game shows the picture: forced
    // blank during the transfers, so that none is lost if they run past vertical blank. Then the display the game set
    // comes back at once if vertical blank is not over, else at the next WaitForFrame, with the sprites of that frame.
    // A move of two cells or less never blanks. The game may have forced blank itself: nothing changes then.
    // In: A = cells moved on one axis (signed), Y = on the other. The routines are in Native/display-reload.asm.
    void EmitReloadBlank(System.Reflection.MethodBase method)
    {
        DisplayReload ??= (DisplayStatic(method, "display"), DisplayStatic(method, "pendingDisplay"), ReserveStatic());
        Code("jsr reload_blank");
    }

    void EmitReloadShow() => Code("jsr reload_show");
    // A holds the one-based atlas slot and X still points to the layer.
    // Tag records form one ROM block: advance a byte offset within that bank.
    void EmitTileTag(System.Reflection.FieldInfo[] fields, Frame frame, string empty)
    {
        string Field(string name, int word = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new InvalidOperationException($"Missing LdtkLayer.{name}");
            return $"${0x7e0000 + index * 4 + word:x6},x";
        }
        string tag = Hex(frame.Base + 12), bank = Hex(frame.Base + 14);
        string search = Fresh(), loop = Fresh(), next = Fresh(), test = Fresh(), found = Fresh();
        Code($"beq {empty}|dec|sta $0c|lda {Field("tags")}|sta $10|lda {Field("tags", 2)}|sta $12|ora $10|beq {empty}");
        Code($"lda {tag}|ora {bank}"); Require("bne");
        Code($"lda {tag}|cmp {Field("cachedTagName")}|bne {search}|lda {bank}|cmp {Field("cachedTagName", 2)}|bne {search}");
        Code($"lda {Field("cachedTileBits")}|sta $10|lda {Field("cachedTileBits", 2)}|sta $12|bra {test}");
        Code($"{search}:|ldy #$0000|{loop}:|lda [$10],y|cmp {tag}|bne {next}|iny|iny|lda [$10],y|dey|dey|cmp {bank}|beq {found}");
        // A name can have a zero low word. Check both words of the terminator.
        Code($"{next}:|lda [$10],y|iny|iny|ora [$10],y");
        Require("bne", empty);
        Code($"dey|dey|tya|clc|adc {Field("tagStride")}|tay|bra {loop}");
        Code($"{found}:|lda {tag}|sta {Field("cachedTagName")}|lda {bank}|sta {Field("cachedTagName", 2)}");
        Code($"tya|clc|adc #$0004|clc|adc $10|sta $10|sta {Field("cachedTileBits")}|lda $12|sta {Field("cachedTileBits", 2)}");
        Code($"{test}:|lda $0c|lsr|lsr|lsr|tay|sep #$20|lda [$10],y|rep #$20|sta $08");
        Code("lda $0c|and #$0007|tax|sep #$20|lda.l tile_tag_masks,x|and $08|rep #$20|and #$00ff");
        string clear = Fresh();
        Code($"beq {clear}|lda #$0001|{clear}:");
    }

    // Camera inputs are clamped world pixels (0..8191). All bounds fit in a word.
    // Keep the new bounds across Upload calls; that routine owns its direct-page scratch.
    void EmitTileWindow(System.Reflection.MethodBase method, Frame frame)
    {
        var type = method.DeclaringType!;
        var fields = Fields(type);
        string Field(string name) => $"$7e{4 * Array.FindIndex(fields, field => field.Name == name):x4},x";
        var upload = type.GetMethod("Upload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var target = Register(upload);
        calls[method].Add(upload);
        string Arg(int i) => Hex(frame.Base + 4*i);
        string Dest(int i) => Hex(target.Base + 4*i);
        int xBounds = ReserveStatic(), yBounds = ReserveStatic(), overlap = ReserveStatic();
        string left = Hex(xBounds), right = Hex(xBounds+2), north = Hex(yBounds), south = Hex(yBounds+2);
        string sharedLeft = Hex(overlap), sharedRight = Hex(overlap+2);
        string oldLeft = Field("first"), oldRight = Field("end"), oldTop = Field("top"), oldBottom = Field("bottom");
        string small = Fresh(), bounds = Fresh(), clipped = Fresh(), full = Fresh(), save = Fresh();
        void Bounds(int shift)
        {
            string divide = string.Join("|", Enumerable.Repeat("lsr", shift));
            Code($"lda {Arg(1)}|{divide}|sta {left}|lda {Arg(1)}|clc|adc #$00ff|{divide}|inc|sta {right}");
            Code($"lda {Arg(2)}|{divide}|sta {north}|lda {Arg(2)}|clc|adc #$00df|{divide}|inc|sta {south}");
        }
        void Transfer(string l, string r, string n, string s)
        {
            Code($"lda {l}|sta {Dest(1)}|lda {r}|sta {Dest(2)}|lda {n}|sta {Dest(3)}|lda {s}|sta {Dest(4)}");
            Code($"jsr {Name(upload)}|ldx {Arg(0)}");
        }
        Code($"ldx {Arg(0)}|lda {Field("secondBlockBit")}|bne {small}");
        Bounds(4);
        Code($"bra {bounds}|{small}:");
        Bounds(3);
        Code($"{bounds}:|lda {right}|cmp {Field("columns")}|bcc {clipped}|lda {Field("columns")}|sta {right}|{clipped}:");
        string changed = Fresh();
        Code($"lda {left}|cmp {oldLeft}|bne {changed}|lda {right}|cmp {oldRight}|bne {changed}|lda {north}|cmp {oldTop}|bne {changed}|lda {south}|cmp {oldBottom}|bne {changed}|rts");
        Code($"{changed}:|lda {north}|sec|sbc {oldTop}|tay|lda {left}|sec|sbc {oldLeft}");
        EmitReloadBlank(method);
        Code($"stx {Dest(0)}");
        for (int i=0; i<=4; i++) Code($"stz {Hex(target.Base+4*i+2)}");
        string lReady = Fresh(), rReady = Fresh();
        Code($"lda {left}|cmp {oldLeft}|bcs {lReady}|lda {oldLeft}|{lReady}:|sta {sharedLeft}");
        Code($"lda {right}|cmp {oldRight}|bcc {rReady}|lda {oldRight}|{rReady}:|sta {sharedRight}");
        Code($"lda {sharedLeft}|cmp {sharedRight}"); Require("bcc", full);
        Code($"lda {north}|cmp {oldBottom}"); Require("bcc", full);
        Code($"lda {oldTop}|cmp {south}"); Require("bcc", full);
        // Vertical strips take the corners. Horizontal strips span only the common columns.
        void Edge(string start, string end, string l, string r, string n, string s)
        {
            string skip = Fresh();
            Code($"lda {start}|cmp {end}|bcs {skip}");
            Transfer(l,r,n,s);
            Place(skip);
        }
        Edge(left, sharedLeft, left, sharedLeft, north, south);
        Edge(sharedRight, right, sharedRight, right, north, south);
        Edge(north, oldTop, sharedLeft, sharedRight, north, oldTop);
        Edge(oldBottom, south, sharedLeft, sharedRight, oldBottom, south);
        Code($"bra {save}|{full}:");
        Transfer(left,right,north,south);
        Code($"{save}:|lda {left}|sta {oldLeft}|lda {right}|sta {oldRight}|lda {north}|sta {oldTop}|lda {south}|sta {oldBottom}");
        EmitReloadShow();
        Code("rts");
    }

    // A row needs one DMA per physical 32-column block it intersects.
    void EmitTileRow(System.Reflection.MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        string Field(string name, int word = 0) => $"$7e{4 * Array.FindIndex(fields, field => field.Name == name) + word:x4},x";
        string Arg(int i) => Hex(frame.Base + 4 * i);
        string loop = Fresh(), clipped = Fresh();
        Code($"ldx {Arg(0)}|lda {Field("rowDirectory")}|sta $10|lda {Field("rowDirectory", 2)}|sta $12|lda {Field("secondBlockBit")}|sta $18");
        Code($"lda {Arg(1)}|sta $0e|asl|sta $08|lda {Arg(3)}|asl|asl|tay|lda [$10],y|clc|adc $08|sta $4312|iny|iny|sep #$20|lda [$10],y|sta $4314|lda #$80|sta $2115|rep #$20");
        Code($"lda {Arg(3)}|and #$001f|asl|asl|asl|asl|asl|ora {Field("mapBase")}|sta $0c|lda #$1801|sta $4310");
        Code($"{loop}:|lda $0e|and $18|asl|asl|asl|asl|asl|ora $0c|sta $08|lda $0e|and #$001f|ora $08|sta $2116");
        Code($"lda $0e|ora #$001f|inc|cmp {Arg(2)}|bcc {clipped}|lda {Arg(2)}|{clipped}:|tax|sec|sbc $0e|asl|sta $4315|stx $0e|sep #$20|lda #$02|sta $420b|rep #$20|lda $0e|cmp {Arg(2)}|bcc {loop}|rts");
    }

    // Upload [left,right) x [north,south) with no vertical VRAM wrap inside the strip.
    // Each directory pointer addresses a bank-local column in ROM or edited WRAM.
    void EmitTileStrip(System.Reflection.MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        string Field(string name, int word = 0) => $"$7e{4 * Array.FindIndex(fields, field => field.Name == name) + word:x4},x";
        string Arg(int i) => Hex(frame.Base + 4 * i);
        string loop = Fresh(), single = Fresh(), next = Fresh();
        Code($"ldx {Arg(0)}|lda {Field("directory")}|sta $10|lda {Field("directory", 2)}|sta $12");
        Code($"lda {Field("secondBlockBit")}|sta $18|lda {Arg(3)}|asl|sta $08|lda {Arg(4)}|asl|sec|sbc $08|sta $0a");
        Code($"lda {Arg(3)}|and #$001f|asl|asl|asl|asl|asl|ora {Field("mapBase")}|sta $0c|lda {Arg(1)}|sta $0e");
        Code("lda #$1801|sta $4310|sep #$20|lda #$81|sta $2115|rep #$20");
        Code($"{loop}:|lda $0e|and $18|asl|asl|asl|asl|asl|ora $0c|sta $16|lda $0e|and #$001f|ora $16|sta $2116");
        Code("lda $0e|asl|asl|tay|lda [$10],y|clc|adc $08|sta $14|iny|iny|lda [$10],y|sta $16");
        Code($"lda $0a|cmp #$0002|beq {single}|sta $4315|lda $14|sta $4312|sep #$20|lda $16|sta $4314|lda #$02|sta $420b|rep #$20|bra {next}");
        Code($"{single}:|lda [$14]|sta $2118|{next}:|inc $0e|lda $0e|cmp {Arg(2)}|bcc {loop}|sep #$20|lda #$80|sta $2115|rep #$20|rts");
    }

    // Directory entries are bank-local ROM columns of native 16-bit BG1 entries.
    // VMAIN increments by 32 words after each pair. A complete teleport uses the
    // same loop, bounded by one viewport plus its partially visible edge tile.
    void EmitTileColumns(System.Reflection.MethodBase method, Frame frame)
    {
        var fields = Fields(method.DeclaringType!);
        string Field(string name, int extra = 0)
        {
            int index = Array.FindIndex(fields, field => field.Name == name);
            if (index < 0) throw new InvalidOperationException($"Missing TilemapStream.{name}");
            return $"${0x7e0000 + index * 4 + extra:x6},x";
        }
        string camera = Hex(frame.Base + 4);
        string large = Fresh(), bounds = Fresh(), full = Fresh(), left = Fresh(), range = Fresh(), upload = Fresh(), finish = Fresh();
        Code($"ldx {Hex(frame.Base)}|lda {Field("secondBlockBit")}|beq {large}");
        Code($"lda {camera}|lsr|lsr|lsr|sta $08|lda {camera}|clc|adc #$0107|lsr|lsr|lsr|bra {bounds}");
        Code($"{large}:|lda {camera}|lsr|lsr|lsr|lsr|sta $08|lda {camera}|clc|adc #$010f|lsr|lsr|lsr|lsr");
        // [first,end) is the old visible interval. A non-overlapping jump reads only the new viewport.
        Code($"{bounds}:|sta $0a|lda {Field("first")}|sta $0c|lda {Field("end")}|sta $0e");
        Code("ldy #$0000|lda $08|sec|sbc $0c");
        EmitReloadBlank(method);
        Code($"lda $08|sta {Field("first")}|cmp $0e|bcs {full}|lda $0a|cmp $0c|bcc {full}|beq {full}");
        Code($"lda $08|cmp $0c|bcc {left}|lda $0e|sta $08|bra {full}|{left}:|lda $0c|bra {range}");
        Code($"{full}:|lda $0a|{range}:|asl|asl|sta $0c|lda $0a|sta {Field("end")}|lda $08|asl|asl|cmp $0c|bcc {upload}|jmp {finish}");
        Code($"{upload}:|tay|lda {Field("directory")}|sta $10|lda {Field("directory", 2)}|sta $12");
        Code($"lda {Field("secondBlockBit")}|asl|asl|asl|asl|asl|sta $1a|lda $08|and {Field("secondBlockBit")}|asl|asl|asl|asl|asl|sta $0a");
        Code("lda $08|and #$001f|ora $0a|ora #$4000|tax|lda #$1801|sta $4310|stz $4315|sep #$20|lda #$81|sta $2115|rep #$20");
        // X is the physical BG1 address, Y the directory offset. Each ROM record
        // directly programs A1T, A1B and DASL. A transfer leaves DASH at zero.
        string loop = Fresh(), next = Fresh();
        Code($"{loop}:|stx $2116|lda [$10],y|sta $4312|iny|iny|lda [$10],y|sta $4314|sep #$20|lda #$02|sta $420b|rep #$20");
        Code($"iny|iny|cpy $0c|bcs {next}|inx|txa|and #$001f|bne {loop}|txa|eor $1a|and #$4400|tax|bra {loop}");
        Code($"{next}:|sep #$20|lda #$80|sta $2115|rep #$20|{finish}:");
        EmitReloadShow();
        Code("rts");
    }
}
