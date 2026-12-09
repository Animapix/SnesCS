// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;
using System.Text;

// Two-pass assembler. The number of hexadecimal digits sets the operand width.
// Symbols are absolute addresses in the single LoROM bank of this milestone.
sealed class LoRom(bool multiBank = false)
{
    public bool MultiBank => multiBank;
    readonly List<LoRom> methods=[];
    public LoRom SectionMethode()
    {
        if(!multiBank) return this;
        var section=new LoRom();
        methods.Add(section);
        return section;
    }
    readonly List<byte> bytes = [];
    readonly Dictionary<string,int> labels = [];
    readonly List<(int Position,string Symbol,int Size,bool Relative)> patches = [];
    public void Number(int value,int size)
    {
        for(int i=0;i<size;i++) { bytes.Add((byte)value); value >>= 8; }
    }
    public void Relocation(string symbol,int size,bool relative)
    {
        patches.Add((bytes.Count,symbol,size,relative));
        Number(0,size);
    }
    public bool References(string name) => patches.Any(p=>p.Symbol==name) || methods.Any(m=>m.References(name));
    public void MoveEntry(string entry,string original)
    {
        labels.Add(original,labels[entry]);
        labels[entry]=bytes.Count+0x8000;
    }
    public void Define(string name,int value) => labels.Add(name,value);
    public void EnableFastLoRom()
    {
        // Reset has already initialized DBR and the direct page in bank zero.
        // Enter the high ROM mirror for single-bank games as well as banked ones.
        MoveEntry("main", "main_before_fastrom");
        Define("fastrom_entry", labels["main_before_fastrom"] | 0x800000);
        Emit("sep #$20\nlda #$01\nsta $420d\nrep #$20\njml fastrom_entry");
    }
    public void Label(string name) => labels.Add(name, bytes.Count + 0x8000);
    /// <summary>Bytes emitted so far in this section.</summary>
    public int Position => bytes.Count;
    public void Data(byte[] data) => bytes.AddRange(data);
    public void Emit(string source)
    {
        foreach (var raw in source.Split('\n'))
        {
            string line = raw.Split(';')[0].Trim();
            if (line.Length == 0) continue;
            if (line.EndsWith(':')) { Label(line[..^1]); continue; }
            // .word label: the 16-bit address of a label, for jump tables.
            if (line.StartsWith(".word ", StringComparison.OrdinalIgnoreCase))
            {
                Relocation(line[6..].Trim(), 2, false);
                continue;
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
    }
    /// <summary>Code bytes of the start bank and the method sections, set by Finish.</summary>
    public int CodeBytes { get; private set; }

    public byte[] Finish(Cartridge cart, string title, bool pal, List<byte[]> banks,string chipFile)
    {
        if (bytes.Count > 0x7fb0) throw new BankFullException();
        int origin=cart.CodeStart;
        int used=origin+(1+banks.Count)*32768;
        var placements=new List<(LoRom Section,int Offset,int Address)>{(this,origin,0x8000)};
        foreach(var method in methods)
        {
            if(method.bytes.Count>32768) throw new InvalidDataException("A method exceeds 32 KiB. Split this method.");
            if(used%32768+method.bytes.Count>32768) used=(used+32767)&~32767;
            int relative=used-origin;
            int address=cart.ResourceAddress(relative/32768,relative%32768);
            foreach(var (symbol,value) in method.labels) labels.Add(symbol,address+(value-0x8000));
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
                throw new InvalidDataException($"Branch out of range: {symbol}");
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


sealed class BankFullException() : Exception("The bank holding the startup code, native routines and resident data exceeds 32 KiB.");
