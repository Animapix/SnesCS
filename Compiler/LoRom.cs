// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;
using System.Text;
#nullable enable annotations

// Two-pass assembler. The number of hexadecimal digits sets the operand width.
// Symbols are absolute addresses in the single LoROM bank of this milestone.
sealed class LoRom(bool multiBank = false)
{
    public bool MultiBank => multiBank;
    readonly List<LoRom> methods=[];
    public LoRom SectionMethode()
    {
        Flush();
        if(!multiBank) return this;
        var section=new LoRom();
        if (earlierSections != null && methods.Count + 1 < earlierSections.Count)
            section.earlier = earlierSections[methods.Count + 1];
        methods.Add(section);
        return section;
    }

    // Short branches. The translator writes a far conditional jump as
    // "B(not cc) ok / JMP target / ok:". With the label positions of a first translation,
    // the second one replaces it by "B(cc) target" when the target is surely within reach:
    // code only shrinks between the two translations, so distances can only get shorter.
    IReadOnlyDictionary<string, int>? earlier;
    List<IReadOnlyDictionary<string, int>>? earlierSections;
    /// <summary>Labels of this section and of each method section, before placement.</summary>
    public List<IReadOnlyDictionary<string, int>> SectionLabels()
    {
        Flush();
        foreach (var method in methods) method.Flush();
        return [new Dictionary<string, int>(labels), ..methods.Select(m => new Dictionary<string, int>(m.labels))];
    }
    /// <summary>Uses the labels of a first translation of the same program to shorten branches.</summary>
    public void UseEarlierLabels(List<IReadOnlyDictionary<string, int>> sections)
    {
        earlierSections = sections;
        earlier = sections[0];
    }
    // The direct page register stays 0, so $00xx and $xx reach the same byte. The direct
    // page form is one byte shorter, which saves a ROM read.
    static void UseDirectPage(List<string> lines)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            string[] parts = lines[i].Split(' ', 2);
            if (parts.Length != 2 || parts[0].Contains('.')) continue;
            string operand = parts[1].Trim();
            if (operand.Length < 5 || !operand.StartsWith("$00")) continue;
            string index = operand[5..];
            if (index is not ("" or ",x" or ",y") || !Uri.IsHexDigit(operand[3]) || !Uri.IsHexDigit(operand[4])) continue;
            if (!Cpu65816.HasForm(parts[0], "b" + index)) continue;
            lines[i] = parts[0] + " $" + operand[3..];
        }
    }
    static readonly Dictionary<string, string> Inverse = new()
    {
        ["bne"] = "beq", ["beq"] = "bne", ["bcc"] = "bcs", ["bcs"] = "bcc",
        ["bpl"] = "bmi", ["bmi"] = "bpl", ["bvc"] = "bvs", ["bvs"] = "bvc"
    };
    void ShortenBranches(List<string> lines)
    {
        if (earlier == null) return;
        for (int i = 0; i + 2 < lines.Count; i++)
        {
            string[] branch = lines[i].Split(' ', 2), jump = lines[i + 1].Split(' ', 2);
            if (branch.Length != 2 || jump.Length != 2 || jump[0] != "jmp" ||
                !Inverse.TryGetValue(branch[0], out string? taken)) continue;
            string ok = branch[1].Trim(), target = jump[1].Trim();
            if (lines[i + 2] != ok + ":" || !earlier.TryGetValue(ok, out int after) ||
                !earlier.TryGetValue(target, out int destination)) continue;
            // Forward: the bytes between ok and the target can only shrink.
            // Backward: the new branch starts where the old one did and is 2 bytes long.
            bool reachable = destination >= after ? destination - after <= 127 : after - 3 - destination <= 128;
            if (!reachable) continue;
            lines[i] = taken + " " + target;
            lines.RemoveAt(i + 1);
        }
    }
    readonly List<byte> bytes = [];
    readonly Dictionary<string,int> labels = [];
    readonly List<(int Position,string Symbol,int Size,bool Relative)> patches = [];
    public void Number(int value,int size)
    {
        Flush();
        for(int i=0;i<size;i++) { bytes.Add((byte)value); value >>= 8; }
    }
    public void Relocation(string symbol,int size,bool relative)
    {
        Flush();
        patches.Add((bytes.Count,symbol,size,relative));
        Number(0,size);
    }
    public bool References(string name) { Flush(); return patches.Any(p=>p.Symbol==name) || methods.Any(m=>m.References(name)); }
    public void MoveEntry(string entry,string original)
    {
        Flush();
        labels.Add(original,labels[entry]);
        labels[entry]=bytes.Count+0x8000;
    }
    readonly HashSet<string> defined=[];
    public void Define(string name,int value) { labels.Add(name,value); defined.Add(name); }
    /// <summary>Position in the ROM file of each code label, complete after Finish. Constants are left out.</summary>
    public Dictionary<string,int> RomOffsets { get; } = [];
    /// <summary>Labels and their CPU addresses. Complete after Finish.</summary>
    public IReadOnlyDictionary<string,int> Symbols => labels;
    public void EnableFastLoRom()
    {
        // Reset has already initialized DBR and the direct page in bank zero.
        // Enter the high ROM mirror for single-bank games as well as banked ones.
        MoveEntry("main", "main_before_fastrom");
        Define("fastrom_entry", labels["main_before_fastrom"] | 0x800000);
        Emit("sep #$20\nlda #$01\nsta $420d\nrep #$20\njml fastrom_entry");
    }
    public void Label(string name) { Flush(); labels.Add(name, bytes.Count + 0x8000); }
    /// <summary>Bytes emitted so far in this section.</summary>
    public int Position { get { Flush(); return bytes.Count; } }
    public void Data(byte[] data) { Flush(); bytes.AddRange(data); }

    // Lines generated by the translator wait here until something else is written,
    // so Peephole can remove their stack round trips. Hand-written assembly passed
    // to Emit is assembled as it is.
    readonly List<string> queue = [];
    (bool A, bool Index) wide = (true, true);
    public void Queue(string line) => queue.Add(line);
    void Flush()
    {
        if (queue.Count == 0) return;
        var lines = Peephole.Optimize(queue, ref wide);
        queue.Clear();
        ShortenBranches(lines);
        UseDirectPage(lines);
        foreach (string line in lines) EmitLine(line);
    }

    public void Emit(string source)
    {
        Flush();
        foreach (var raw in source.Split('\n')) EmitLine(raw);
        wide = (true, true);
    }

    void EmitLine(string raw)
    {
        string line = raw.Split(';')[0].Trim();
        if (line.Length == 0) return;
        if (line.EndsWith(':')) { Label(line[..^1]); return; }
        // .word label: the 16-bit address of a label, for jump tables.
        if (line.StartsWith(".word ", StringComparison.OrdinalIgnoreCase))
        {
            Relocation(line[6..].Trim(), 2, false);
            return;
        }
        if (line.StartsWith(".byte ", StringComparison.OrdinalIgnoreCase))
        {
            foreach (string value in line[6..].Split(','))
            {
                string literal=value.Trim();
                if (!literal.StartsWith('$') || literal.Length!=3) throw new FormatException(line);
                bytes.Add(Convert.ToByte(literal[1..],16));
            }
        }
        else Cpu65816.Assemble(this,line);
    }
    /// <summary>Code bytes of the start bank and the method sections, set by Finish.</summary>
    public int CodeBytes { get; private set; }

    public byte[] Finish(Cartridge cart, string title, bool pal, List<byte[]> banks,string chipFile)
    {
        Flush();
        foreach (var method in methods) method.Flush();
        if (bytes.Count > 0x7fb0) throw new BankFullException();
        int origin=cart.CodeStart;
        int used=origin+(1+banks.Count)*32768;
        var placements=new List<(LoRom Section,int Offset,int Address)>{(this,origin,0x8000)};
        foreach(var (symbol,value) in labels)
            if(!defined.Contains(symbol) && value>=0x8000 && value<=0x8000+bytes.Count) RomOffsets[symbol]=origin+value-0x8000;
        foreach(var method in methods)
        {
            if(method.bytes.Count>32768) throw new InvalidDataException("A method exceeds 32 KiB. Split this method.");
            if(used%32768+method.bytes.Count>32768) used=(used+32767)&~32767;
            int relative=used-origin;
            int address=cart.ResourceAddress(relative/32768,relative%32768);
            foreach(var (symbol,value) in method.labels) { labels.Add(symbol,address+(value-0x8000)); RomOffsets[symbol]=used+value-0x8000; }
            placements.Add((method,used,address));
            used+=method.bytes.Count;
        }
        if(used>cart.Limit) throw new InvalidDataException("The resources do not fit in the ROM window of the cartridge profile.");
        CodeBytes = bytes.Count + methods.Sum(m => m.bytes.Count);
        byte[] chip=File.Exists(chipFile)?File.ReadAllBytes(chipFile):[];
        if(chip.Length>0 && !cart.Spc7110Data) throw new InvalidDataException($"{chipFile} requires the SPC7110 profile.");
        if(chip.Length>0x400000) throw new InvalidDataException("SPC7110 data area larger than 4 MiB.");
        if(cart.Spc7110Data) used=Math.Max(0x200000,0x100000+chip.Length);
        int romSize=cart.MinSize;
        while(romSize<used) romSize*=2;
        var rom = new byte[romSize];
        for (int i=0;i<banks.Count;i++) banks[i].CopyTo(rom,origin+(i+1)*32768);
        if(chip.Length>0) chip.CopyTo(rom,0x100000);
        foreach(var placement in placements) placement.Section.bytes.CopyTo(rom,placement.Offset);
        void Word(int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(rom.AsSpan(origin+at), (ushort)value);
        foreach(var placement in placements)
        foreach (var (position, symbol, size, relative) in placement.Section.patches)
        {
            if (!labels.TryGetValue(symbol,out int target)) throw new InvalidDataException($"Unknown symbol: {symbol}");
            int value = relative ? target - (placement.Address + position + size) : target;
            if (relative && (size == 1 ? value < -128 || value > 127 : value < -32768 || value > 32767))
                throw new BranchRangeException(symbol);
            for(int i=0;i<size;i++) rom[placement.Offset+position+i]=(byte)(value>>(8*i));
        }
        if (title.Length is 0 or >21 || title.Any(c=>c<' ' || c>'~'))
            throw new InvalidDataException("Cartridge title: 1 to 21 ASCII characters.");
        Encoding.ASCII.GetBytes(title.PadRight(21)).CopyTo(rom, origin+0x7fc0);
        rom[origin+0x7fbf]=cart.SubType;
        rom[origin+0x7fda]=cart.Maker;
        rom[origin+0x7fd5]=cart.Mode;
        rom[origin+0x7fd6]=cart.Type;
        rom[origin+0x7fd8]=cart.Ram;
        rom[origin+0x7fd7]=(byte)System.Numerics.BitOperations.Log2((uint)(romSize/1024));
        rom[origin+0x7fd9]=(byte)(pal ? 2 : 1);
        foreach (var (address,handler) in new (int,string)[]{(0x7fe4,"cop"),(0x7fe6,"brk"),(0x7fe8,"abort"),(0x7fea,"nmi"),(0x7fee,"irq"),(0x7ff4,"cop_emulation"),(0x7ff8,"abort_emulation"),(0x7ffa,"nmi_emulation"),(0x7ffe,"irq_emulation")})
            Word(address, labels.GetValueOrDefault("vecteur_"+handler,labels["interrupt"]));
        Word(0x7ffc, labels["reset"]);
        Word(0x7fdc, 0xffff);
        int checksum = (int)(rom.Sum(b => (long)b) & 0xffff);
        Word(0x7fdc, ~checksum);
        Word(0x7fde, checksum);
        return rom;
    }
}


sealed class BranchRangeException(string symbol) : Exception($"Branch out of range: {symbol}");
sealed class BankFullException() : Exception("The bank holding the startup code, native routines and resident data exceeds 32 KiB.");
