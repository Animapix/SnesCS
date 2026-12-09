// SPDX-License-Identifier: MPL-2.0
using System.Globalization;

// Removes stack round trips from the code the translator generates. The translator
// keeps every C# value on the hardware stack; a value pushed and pulled a few
// instructions later can often be loaded directly where it is pulled. Each rewrite
// keeps the registers, the memory and the N and Z flags that later code can observe.
// Only 16-bit sections (REP #$30) are rewritten. Labels, branches, calls and
// anything that reads the stack pointer end the search window.
static class Peephole
{
    sealed record Line(string Text)
    {
        public string Op { get; } = Text.Split(' ', 2)[0].ToLowerInvariant();
        public string Arg { get; } = Text.Contains(' ') ? Text.Split(' ', 2)[1].Replace(" ", "") : "";
        public bool IsLabel => Text.EndsWith(':');
    }

    /// <summary>Optimizes a run of translator lines. <paramref name="wide"/> tells whether
    /// A and X/Y are 16-bit at the first line, and receives the state after the last one.</summary>
    public static List<string> Optimize(List<string> source, ref (bool A, bool Index) wide)
    {
        var lines = source.Select(l => new Line(l)).ToList();
        var start = wide;
        bool changed = true;
        while (changed)
        {
            changed = false;
            var modes = Modes(lines, start);
            for (int i = 0; i < lines.Count && !changed; i++)
            {
                if (!modes[i].A || !modes[i].Index) continue;
                changed = ForwardPush(lines, i) || PushConstant(lines, i) || StoreBack(lines, i) || StoreWords(lines, i) || DeadLoad(lines, i) || StoreZero(lines, i);
            }
        }
        var final = Modes(lines, start);
        wide = lines.Count == 0 ? start : Next(final[^1], lines[^1]);
        return lines.Select(l => l.Text).ToList();
    }

    static List<(bool A, bool Index)> Modes(List<Line> lines, (bool A, bool Index) mode)
    {
        var modes = new List<(bool, bool)>(lines.Count);
        foreach (var line in lines) { modes.Add(mode); mode = Next(mode, line); }
        return modes;
    }

    static (bool A, bool Index) Next((bool A, bool Index) mode, Line line)
    {
        if (line.Op is not ("sep" or "rep") || !line.Arg.StartsWith("#$")) return mode;
        int bits = int.Parse(line.Arg[2..], NumberStyles.HexNumber);
        bool set = line.Op == "sep";
        if ((bits & 0x20) != 0) mode.A = !set;
        if ((bits & 0x10) != 0) mode.Index = !set;
        return mode;
    }

    // push V ... pull  =>  ... load V, when nothing in between uses the stack or changes V.
    static bool ForwardPush(List<Line> lines, int i)
    {
        var push = lines[i];
        if (push.Op is not ("pea" or "pei" or "pha" or "phx" or "phy")) return false;
        // LDA m / PHA can also be read again from m, even after A changes.
        string memory = null;
        if (push.Op == "pha" && i > 0 && lines[i - 1].Op == "lda" && Rereadable(lines[i - 1].Arg))
            memory = lines[i - 1].Arg;
        if (push.Op == "pei") memory = push.Arg[1..^1];
        // LDA.L $7Exxxx,X / PHA: an object field or array element on the heap, which
        // starts at $7E2000. It reads the same while X stays and nothing is stored
        // through an index or a long address.
        string field = null;
        if (push.Op == "pha" && i > 0 && lines[i - 1].Op is "lda" or "lda.l" && HeapRead(lines[i - 1].Arg))
            field = lines[i - 1].Text;
        bool registerKept = push.Op is "pha" or "phx" or "phy";
        bool memoryKept = memory != null;
        bool fieldKept = field != null;
        for (int j = i + 1; j < lines.Count; )
        {
            var line = lines[j];
            if (line.Op is "pla" or "plx" or "ply")
            {
                char target = line.Op[2];
                // The pulled value is overwritten at once: drop the push and the pull.
                if (Overwritten(lines, j + 1, target))
                {
                    lines.RemoveAt(j);
                    lines.RemoveAt(i);
                    return true;
                }
                string load = null;
                if (push.Op == "pea") load = $"ld{target} #{push.Arg}";
                else if (registerKept)
                {
                    load = Transfer(push.Op[2], target);
                    // The same register is pushed and pulled: the pull only sets N and Z.
                    if (load == "" && !FlagsDead(lines, j + 1)) load = null;
                }
                if (load == null && memoryKept)
                    load = $"ld{target} {memory}";
                if (load == null && fieldKept && target == 'a')
                    load = field;
                if (load == null) return false;
                if (load.Length == 0) lines.RemoveAt(j);
                else lines[j] = new Line(load);
                lines.RemoveAt(i);
                return true;
            }
            int unit = Unit(lines, j);
            if (unit == 0) return false;
            for (int k = j; k < j + unit; k++)
            {
                if (memoryKept && !memory.StartsWith('#') && WritesMemory(lines[k], Address(memory))) memoryKept = false;
                if (fieldKept && (Writes(lines[k], 'x') || WritesThroughPointer(lines[k]))) fieldKept = false;
                if (registerKept && Writes(lines[k], push.Op[2])) registerKept = false;
            }
            j += unit;
        }
        return false;
    }

    static bool HeapRead(string arg)
    {
        if (!arg.EndsWith(",x")) return false;
        int value = Address(arg[..^2]);
        return arg.Length == 9 && (value >> 16) is 0x7e or 0x7f;
    }

    // A store whose target is not a fixed address below $2000.
    static bool WritesThroughPointer(Line line)
    {
        if (!WritesMemory(line, -1)) return false;
        int target = Address(line.Arg);
        return line.Arg.Contains(',') || line.Arg.Contains('(') || line.Arg.Contains('[') || target < 0 || line.Arg.Length == 7 || target >= 0x2000;
    }

    // PHA / TYA / STA low / PLA / STA high  =>  STA high / TYA / STA low (/ LDA high):
    // a 32-bit result whose words are in A and Y is stored without the stack.
    static bool StoreWords(List<Line> lines, int i)
    {
        if (i + 4 >= lines.Count || lines[i].Op != "pha" || lines[i + 1].Op is not ("tya" or "txa")) return false;
        var (low, pull, high) = (lines[i + 2], lines[i + 3], lines[i + 4]);
        if (low.Op is not ("sta" or "sta.l") || pull.Op != "pla" || high.Op is not ("sta" or "sta.l")) return false;
        if (!PlainRead(low.Arg) || !PlainRead(high.Arg)) return false;
        if (!Separate(low.Arg, high.Arg)) return false;
        var rewritten = new List<Line> { high, lines[i + 1], low };
        if (!Overwritten(lines, i + 5, 'a')) rewritten.Add(new Line((high.Op == "sta" ? "lda " : "lda.l ") + high.Arg));
        lines.RemoveRange(i, 5);
        lines.InsertRange(i, rewritten);
        return true;
    }

    // Whether two 16-bit stores with these operands write different bytes.
    static bool Separate(string a, string b)
    {
        bool ax = a.EndsWith(",x"), bx = b.EndsWith(",x");
        if (ax != bx) return false;
        int first = Address(ax ? a[..^2] : a), second = Address(bx ? b[..^2] : b);
        if (first < 0 || second < 0) return false;
        if ((a.Length == 7 || a.Length == 9) != (b.Length == 7 || b.Length == 9)) { first &= 0xffff; second &= 0xffff; }
        return first + 1 < second || second + 1 < first;
    }

    // LDA m / STA m  =>  LDA m: the store writes back the value just read.
    static bool StoreBack(List<Line> lines, int i)
    {
        if (i + 1 >= lines.Count) return false;
        var (load, store) = (lines[i], lines[i + 1]);
        if (load.Op is not ("lda" or "lda.l") || store.Op != (load.Op == "lda" ? "sta" : "sta.l")) return false;
        if (load.Arg != store.Arg || load.Arg.StartsWith('#') || !PlainRead(load.Arg)) return false;
        lines.RemoveAt(i + 1);
        return true;
    }

    // An operand that LDA, LDX and LDY can read again with the same result while
    // memory is unchanged: an immediate value or a plain address in low WRAM.
    static bool Rereadable(string arg)
    {
        if (arg.StartsWith('#')) return true;
        if (arg.Contains(',') || arg.Contains('(') || arg.Contains('[')) return false;
        int value = Address(arg);
        return arg.Length is 3 or 5 && value >= 0 && value < 0x2000;
    }

    // The number of lines at j that run straight through without touching the stack:
    // one ordinary instruction, or a safety check "Bxx ok / JMP fault / ok:" whose
    // label is reached only by its own branch. Multi-bank games use JML fault.
    static int Unit(List<Line> lines, int j)
    {
        if (Neutral(lines[j])) return 1;
        if (j + 2 < lines.Count && lines[j].Op.Length == 3 && lines[j].Op[0] == 'b' && lines[j].Op != "bit"
            && lines[j + 1].Text is "jmp fault" or "jml fault" && lines[j + 2].Text == lines[j].Arg + ":"
            && lines[j].Arg.StartsWith("internal_"))
            return 3;
        return 0;
    }

    // Whether the instruction at k replaces the register and N and Z without reading them.
    static bool Overwritten(List<Line> lines, int k, char register)
    {
        if (k >= lines.Count) return false;
        var line = lines[k];
        return register switch
        {
            'a' => line.Op is "lda" or "lda.l" or "pla" or "txa" or "tya" or "tdc" or "tsc",
            'x' => line.Op is "ldx" or "plx" or "tax" or "tyx" or "tsx",
            'y' => line.Op is "ldy" or "ply" or "tay" or "txy",
            _ => false
        };
    }

    static string Transfer(char source, char target)
    {
        if (source == target) return "";
        return (source, target) switch
        {
            ('a', 'x') => "tax", ('a', 'y') => "tay",
            ('x', 'a') => "txa", ('y', 'a') => "tya",
            ('x', 'y') => "txy", ('y', 'x') => "tyx",
            _ => null
        };
    }

    // LDA #v / PHA  =>  PEA v, when A, N and Z are overwritten right after.
    static bool PushConstant(List<Line> lines, int i)
    {
        if (i + 2 >= lines.Count || lines[i].Op != "lda" || !lines[i].Arg.StartsWith("#$") || lines[i].Arg.Length != 6) return false;
        if (lines[i + 1].Op != "pha" || !Overwritten(lines, i + 2, 'a')) return false;
        lines[i] = new Line("pea " + lines[i].Arg[1..]);
        lines.RemoveAt(i + 1);
        return true;
    }

    // LDA, LDX or LDY whose value is overwritten by the next instruction before any use.
    static bool DeadLoad(List<Line> lines, int i)
    {
        var line = lines[i];
        if (line.Op is not ("lda" or "lda.l") || i + 1 >= lines.Count) return false;
        if (!PlainRead(line.Arg)) return false;
        var next = lines[i + 1];
        // These overwrite A, N and Z without reading them.
        if (next.Op is not ("lda" or "lda.l" or "pla" or "txa" or "tya" or "tdc" or "tsc")) return false;
        if (next.Arg.Contains('a', StringComparison.Ordinal) && next.Arg.EndsWith(",a")) return false;
        lines.RemoveAt(i);
        return true;
    }

    // LDA #$0000 / STA m  =>  STZ m, when A, N and Z are overwritten next.
    static bool StoreZero(List<Line> lines, int i)
    {
        if (i + 2 >= lines.Count) return false;
        var (load, store, next) = (lines[i], lines[i + 1], lines[i + 2]);
        if (load.Op != "lda" || load.Arg != "#$0000" || store.Op != "sta") return false;
        if (store.Arg.EndsWith(",y") || store.Arg.Contains('(') || store.Arg.Contains('[') || store.Arg.EndsWith(",s")) return false;
        string address = store.Arg.EndsWith(",x") ? store.Arg[..^2] : store.Arg;
        if (address.Length is not (3 or 5) || !address.StartsWith('$')) return false;
        if (next.Op is not ("lda" or "lda.l" or "pla" or "txa" or "tya")) return false;
        lines[i] = new Line("stz " + store.Arg);
        lines.RemoveAt(i + 1);
        return true;
    }

    // Reading this operand has no side effect: an immediate value, a direct page or
    // absolute address in low WRAM, or a long address in WRAM.
    static bool PlainRead(string arg)
    {
        if (arg.StartsWith('#')) return true;
        if (arg.Contains('(') || arg.Contains('[') || arg.EndsWith(",s")) return false;
        string address = arg.EndsWith(",x") || arg.EndsWith(",y") ? arg[..^2] : arg;
        int value = Address(address);
        if (value < 0) return false;
        if (address.Length == 7) return (value >> 16) is 0x7e or 0x7f;
        return value < 0x2000;
    }

    static int Address(string arg)
    {
        if (!arg.StartsWith('$') || arg.Length is not (3 or 5 or 7)) return -1;
        return int.TryParse(arg[1..], NumberStyles.HexNumber, null, out int value) ? value : -1;
    }

    // An instruction that leaves the stack, the stack pointer and the processor mode alone,
    // and does not leave the straight line of code.
    static bool Neutral(Line line)
    {
        if (line.IsLabel || line.Text.StartsWith('.')) return false;
        if (line.Arg.EndsWith(",s") || line.Arg.Contains(",s)")) return false;
        return line.Op is "lda" or "lda.l" or "ldx" or "ldy" or "sta" or "sta.l" or "stx" or "sty" or "stz"
            or "adc" or "adc.l" or "sbc" or "sbc.l" or "and" or "and.l" or "ora" or "ora.l" or "eor" or "eor.l"
            or "cmp" or "cmp.l" or "cpx" or "cpy" or "bit" or "inc" or "dec" or "inx" or "iny" or "dex" or "dey"
            or "asl" or "lsr" or "rol" or "ror" or "tax" or "tay" or "txa" or "tya" or "txy" or "tyx"
            or "xba" or "clc" or "sec" or "nop";
    }

    // Whether the instruction changes register A, X or Y.
    static bool Writes(Line line, char register) => register switch
    {
        'a' => line.Op is "lda" or "lda.l" or "txa" or "tya" or "xba" or "adc" or "adc.l" or "sbc" or "sbc.l"
            or "and" or "and.l" or "ora" or "ora.l" or "eor" or "eor.l"
            || (line.Op is "inc" or "dec" or "asl" or "lsr" or "rol" or "ror" && line.Arg is "" or "a"),
        'x' => line.Op is "ldx" or "inx" or "dex" or "tax" or "tyx",
        'y' => line.Op is "ldy" or "iny" or "dey" or "tay" or "txy",
        _ => true
    };

    // Whether the instruction may write the 16-bit word at the address.
    static bool WritesMemory(Line line, int address)
    {
        bool store = line.Op is "sta" or "sta.l" or "stx" or "sty" or "stz"
            || (line.Op is "inc" or "dec" or "asl" or "lsr" or "rol" or "ror" && line.Arg is not ("" or "a"));
        if (!store) return false;
        if (line.Arg.Contains(',') || address < 0) return true;
        int target = Address(line.Arg);
        if (target < 0) return true;
        if (line.Arg.Length == 7) { if ((target >> 16) is not (0x00 or 0x7e)) return false; target &= 0xffff; }
        return target <= address + 1 && address <= target + 1;
    }

    // Whether N and Z are overwritten before any instruction reads them.
    static bool FlagsDead(List<Line> lines, int from)
    {
        for (int k = from; k < lines.Count; k++)
        {
            var line = lines[k];
            if (line.Op is "lda" or "lda.l" or "ldx" or "ldy" or "pla" or "plx" or "ply" or "tax" or "tay" or "txa"
                or "tya" or "txy" or "tyx" or "adc" or "adc.l" or "sbc" or "sbc.l" or "and" or "and.l" or "ora"
                or "ora.l" or "eor" or "eor.l" or "cmp" or "cmp.l" or "cpx" or "cpy" or "inx" or "iny" or "dex"
                or "dey" || (line.Op is "inc" or "dec" or "asl" or "lsr" or "rol" or "ror" && line.Arg is "" or "a"))
                return true;
            if (line.Op is "sta" or "sta.l" or "stx" or "sty" or "stz" or "pha" or "phx" or "phy" or "pea" or "pei"
                or "clc" or "sec" or "nop")
                continue;
            return false;
        }
        return false;
    }
}
