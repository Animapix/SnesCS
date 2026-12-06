// SPDX-License-Identifier: MPL-2.0
// Limites du placement implémenté par le SDK, en octets.
sealed record Cartridge(byte Mode, byte Type, byte Ram=0, byte SousType=0, bool HiRom=false,
                        int Limite=0x400000, bool DonneesSPC7110=false, bool Etendue=false, int TailleMin=32768, byte Fabricant=0)
{
    public int DebutCode => Etendue ? 0x408000 : HiRom ? 0x8000 : 0;
    public int AdresseRessource(int banque,int offset) => Etendue ? DebutCode + banque*32768 + offset : HiRom
        ? 0xc00000 + DebutCode + banque*32768 + offset
        : ((0x80+banque)<<16) + 0x8000 + offset;
    public static Cartridge Profil(string nom) => nom switch
    {
        "Standard" => new(0x20,0,TailleMin:256 * 1024),
        "LoROM-FastROM" => new(0x30,0,TailleMin:256 * 1024),
        "LoROM-SRAM" => new(0x20,2,3,Limite:0x200000),
        "HiROM" => new(0x21,0,HiRom:true),
        "HiROM-SRAM" => new(0x21,2,3,HiRom:true),
        "SA1" => new(0x23,0x35,5,Limite:0x200000),
        "SuperFX" => new(0x20,0x15,5,Limite:0x200000),
        "ExHiROM" => new(0x35,0,HiRom:true,Etendue:true,Limite:0x7e0000),
        "SRTC" => new(0x35,0x55,3,HiRom:true,Etendue:true,Limite:0x7e0000),
        "DSP1" => new(0x20,0x03,Limite:0x100000),
        "DSP2" => new(0x20,0x05,3,Limite:0x100000),
        "DSP3" => new(0x30,0x05,3,Limite:0x100000,Fabricant:0xb2),
        "DSP4" => new(0x30,0x03,Limite:0x100000),
        "ST010" => new(0x30,0xf6,2,1,Limite:0x100000,TailleMin:0x100000),
        "ST011" => new(0x30,0xf6,2,1,Limite:0x80000,TailleMin:0x80000),
        "ST018" => new(0x30,0xf5,2,2,Limite:0x200000),
        "OBC1" => new(0x30,0x25,3,Limite:0x200000),
        "CX4" => new(0x20,0xf3,SousType:0x10,Limite:0x200000),
        "SDD1" => new(0x32,0x43,Limite:0x200000),
        "SPC7110" => new(0x3a,0xf5,3,HiRom:true,Limite:0x100000,DonneesSPC7110:true),
        "SPC7110-RTC" => new(0x3a,0xf9,3,HiRom:true,Limite:0x100000,DonneesSPC7110:true),
        _ => throw new InvalidDataException($"Profil de cartouche inconnu : {nom}")
    };
}
