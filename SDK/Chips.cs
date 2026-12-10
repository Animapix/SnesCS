// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Sdd1
{
    /// <summary>Decompresses a LoROM resource into work RAM using the S-DD1 and DMA channel 3. wramOffset selects the destination and length specifies the number of output bytes.</summary>
    /// <param name="source">LoROM bus address of the compressed data.</param>
    /// <param name="wramOffset">Destination offset in work RAM, from 0 to 0x1FFFF.</param>
    /// <param name="length">Number of decompressed bytes to transfer. A DMA count of 0 represents 65536 bytes.</param>
    public static void Decompress(int source,int wramOffset,int length)
    {
        // Channel 3 becomes the S-DD1's at the first call. Taken by another holder, it is left alone.
        if (Dma.OwnerOf(3)!=HardwareOwner.Sdd1 && Dma.Claim(3,HardwareOwner.Sdd1)<0) return;
        int position=(((source>>16)&127)<<15)|(source&32767);
        Bus.Write8(0x4804,position>>20);
        Bus.Write8(Registers.WMADDL,wramOffset);
        Bus.Write8(Registers.WMADDM,wramOffset>>8);
        Bus.Write8(Registers.WMADDH,wramOffset>>16);
        Dma.Configure(3,8,0x80,0xc00000|(position&0xfffff),length);
        Bus.Write8(0x4800,8); Bus.Write8(0x4801,8);
        Dma.Transfer(8);
    }
}
public static class Spc7110
{
    /// <summary>Selects an SPC7110 block by directory, index, and starting offset, then waits for the decompressor. Call ReadByte to read the output.</summary>
    /// <param name="directory">24-bit address of the compression directory in the data ROM.</param>
    /// <param name="index">Directory entry number, from 0 to 255.</param>
    /// <param name="offset">16-bit starting offset within the selected block.</param>
    public static void StartBlock(int directory,int index,int offset)
    {
        Bus.Write8(0x4801,directory); Bus.Write8(0x4802,directory>>8); Bus.Write8(0x4803,directory>>16);
        Bus.Write8(0x4804,index); Bus.Write8(0x4805,offset); Bus.Write8(0x4806,offset>>8);
        while ((Bus.Read8(0x480c)&128)==0) { }
    }
    /// <summary>Reads the next byte from the SPC7110 stream selected by StartBlock.</summary>
    public static int ReadByte() => Bus.Read8(0x4800);
}
