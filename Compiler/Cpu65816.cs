// SPDX-License-Identifier: MPL-2.0
using System.Text.RegularExpressions;

// Table indexed directly by the opcode byte. b/w/l stand for 1/2/3 bytes.
// i follows the explicit width of the immediate; r and R are relative to the end of the instruction.
static partial class Cpu65816
{
    const string Table = """
    brk:#b ora:(b,x) cop:#b ora:b,s tsb:b ora:b asl:b ora:[b] php ora:i asl phd tsb:w ora:w asl:w ora:l
    bpl:r ora:(b),y ora:(b) ora:(b,s),y trb:b ora:b,x asl:b,x ora:[b],y clc ora:w,y inc tcs trb:w ora:w,x asl:w,x ora:l,x
    jsr:w and:(b,x) jsl:l and:b,s bit:b and:b rol:b and:[b] plp and:i rol pld bit:w and:w rol:w and:l
    bmi:r and:(b),y and:(b) and:(b,s),y bit:b,x and:b,x rol:b,x and:[b],y sec and:w,y dec tsc bit:w,x and:w,x rol:w,x and:l,x
    rti eor:(b,x) wdm:#b eor:b,s mvp:b,b eor:b lsr:b eor:[b] pha eor:i lsr phk jmp:w eor:w lsr:w eor:l
    bvc:r eor:(b),y eor:(b) eor:(b,s),y mvn:b,b eor:b,x lsr:b,x eor:[b],y cli eor:w,y phy tcd jml:l eor:w,x lsr:w,x eor:l,x
    rts adc:(b,x) per:R adc:b,s stz:b adc:b ror:b adc:[b] pla adc:i ror rtl jmp:(w) adc:w ror:w adc:l
    bvs:r adc:(b),y adc:(b) adc:(b,s),y stz:b,x adc:b,x ror:b,x adc:[b],y sei adc:w,y ply tdc jmp:(w,x) adc:w,x ror:w,x adc:l,x
    bra:r sta:(b,x) brl:R sta:b,s sty:b sta:b stx:b sta:[b] dey bit:i txa phb sty:w sta:w stx:w sta:l
    bcc:r sta:(b),y sta:(b) sta:(b,s),y sty:b,x sta:b,x stx:b,y sta:[b],y tya sta:w,y txs txy stz:w sta:w,x stz:w,x sta:l,x
    ldy:i lda:(b,x) ldx:i lda:b,s ldy:b lda:b ldx:b lda:[b] tay lda:i tax plb ldy:w lda:w ldx:w lda:l
    bcs:r lda:(b),y lda:(b) lda:(b,s),y ldy:b,x lda:b,x ldx:b,y lda:[b],y clv lda:w,y tsx tyx ldy:w,x lda:w,x ldx:w,y lda:l,x
    cpy:i cmp:(b,x) rep:#b cmp:b,s cpy:b cmp:b dec:b cmp:[b] iny cmp:i dex wai cpy:w cmp:w dec:w cmp:l
    bne:r cmp:(b),y cmp:(b) cmp:(b,s),y pei:(b) cmp:b,x dec:b,x cmp:[b],y cld cmp:w,y phx stp jml:[w] cmp:w,x dec:w,x cmp:l,x
    cpx:i sbc:(b,x) sep:#b sbc:b,s cpx:b sbc:b inc:b sbc:[b] inx sbc:i nop xba cpx:w sbc:w inc:w sbc:l
    beq:r sbc:(b),y sbc:(b) sbc:(b,s),y pea:w sbc:b,x inc:b,x sbc:[b],y sed sbc:w,y plx xce jsr:(w,x) sbc:w,x inc:w,x sbc:l,x
    """;
    static readonly Dictionary<string,byte> Codes = Table.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
        .Select((form, index) => (form, code:checked((byte)index))).ToDictionary(t => t.form,t => t.code);
    [GeneratedRegex(@"\$([a-f0-9]+)|[a-z_][a-z0-9_]*", RegexOptions.IgnoreCase)]
    private static partial Regex Tokens();
    /// <summary>Whether the instruction has this addressing form, such as "b,x".</summary>
    public static bool HasForm(string name, string form) => Codes.ContainsKey(name + ":" + form);
    public static void Assemble(LoRom rom, string line)
    {
        string[] pieces = line.Split((char[])null, 2, StringSplitOptions.RemoveEmptyEntries);
        string name = pieces[0].ToLowerInvariant();
        bool forceLong = name.EndsWith(".l");
        if (forceLong) name = name[..^2];
        string arg = pieces.Length == 1 ? "" : string.Concat(pieces[1].Where(c => !char.IsWhiteSpace(c)));
        if (arg.Equals("a", StringComparison.OrdinalIgnoreCase) && name is "inc" or "dec" or "asl" or "lsr" or "rol" or "ror") arg = "";
        bool shortBranch = Codes.ContainsKey(name+":r"), longBranch = Codes.ContainsKey(name+":R");
        var operands = new List<(string Token,int Size)>();
        string form = Tokens().Replace(arg, match =>
        {
            string token = match.Value;
            if (match.Index > 0 && arg[match.Index-1]==',' && token.ToLowerInvariant() is "x" or "y" or "s")
                return token.ToLowerInvariant();
            int size = token.StartsWith('$') ? (token.Length-1) switch {2=>1,4=>2,6=>3,_=>throw new FormatException("Use 2, 4 or 6 hexadecimal digits.")} :
                shortBranch ? 1 : forceLong || ((name is "jml" or "jsl") && !arg.Contains('[')) ? 3 : 2;
            operands.Add((token,size));
            return size switch {1=>"b",2=>"w",_=>"l"};
        });
        if ((shortBranch || longBranch) && operands.Count==1 && form is "w" or "b")
            form = shortBranch ? "r" : "R";
        string key = form=="" ? name : name+":"+form;
        if ((form is "#b" or "#w") && Codes.ContainsKey(name+":i")) key=name+":i";
        if (!Codes.TryGetValue(key,out byte opcode) || (forceLong && !form.StartsWith("l")))
            throw new InvalidDataException($"Invalid instruction or addressing mode: {line}");
        rom.Data([opcode]);
        if (name is "mvn" or "mvp") operands.Reverse(); // source,destination order in the source
        foreach (var (token,size) in operands)
        {
            if (token.StartsWith('$'))
            {
                if ((shortBranch && size!=1) || (longBranch && size!=2)) throw new FormatException(line);
                rom.Number(Convert.ToInt32(token[1..],16),size);
            }
            else rom.Relocation(token,size,shortBranch || longBranch);
        }
    }
}

