// SPDX-License-Identifier: MPL-2.0
// Limits of the placement implemented by the SDK, in bytes.
sealed record Cartridge(byte Mode, byte Type, byte Ram=0, byte SubType=0, bool HiRom=false,
                        int Limit=0x400000, bool Spc7110Data=false, bool Extended=false, int MinSize=32768, byte Maker=0)
{
    public int CodeStart => Extended ? 0x408000 : HiRom ? 0x8000 : 0;
    public int ResourceAddress(int bank,int offset) => Extended ? CodeStart + bank*32768 + offset : HiRom
        ? 0xc00000 + CodeStart + bank*32768 + offset
        : ((0x80+bank)<<16) + 0x8000 + offset;
    public static Cartridge Profile(string name) => name switch
    {
        "Standard" => new(0x20,0,MinSize:256 * 1024),
        "LoROM-FastROM" => new(0x30,0,MinSize:256 * 1024),
        "LoROM-SRAM" => new(0x20,2,3,Limit:0x200000),
        "HiROM" => new(0x21,0,HiRom:true),
        "HiROM-SRAM" => new(0x21,2,3,HiRom:true),
        "SA1" => new(0x23,0x35,5,Limit:0x200000),
        "SuperFX" => new(0x20,0x15,5,Limit:0x200000),
        "ExHiROM" => new(0x35,0,HiRom:true,Extended:true,Limit:0x7e0000),
        "SRTC" => new(0x35,0x55,3,HiRom:true,Extended:true,Limit:0x7e0000),
        "DSP1" => new(0x20,0x03,Limit:0x100000),
        "DSP2" => new(0x20,0x05,3,Limit:0x100000),
        "DSP3" => new(0x30,0x05,3,Limit:0x100000,Maker:0xb2),
        "DSP4" => new(0x30,0x03,Limit:0x100000),
        "ST010" => new(0x30,0xf6,2,1,Limit:0x100000,MinSize:0x100000),
        "ST011" => new(0x30,0xf6,2,1,Limit:0x80000,MinSize:0x80000),
        "ST018" => new(0x30,0xf5,2,2,Limit:0x200000),
        "OBC1" => new(0x30,0x25,3,Limit:0x200000),
        "CX4" => new(0x20,0xf3,SubType:0x10,Limit:0x200000),
        "SDD1" => new(0x32,0x43,Limit:0x200000),
        "SPC7110" => new(0x3a,0xf5,3,HiRom:true,Limit:0x100000,Spc7110Data:true),
        "SPC7110-RTC" => new(0x3a,0xf9,3,HiRom:true,Limit:0x100000,Spc7110Data:true),
        _ => throw new InvalidDataException($"Unknown cartridge profile: {name}")
    };
}
