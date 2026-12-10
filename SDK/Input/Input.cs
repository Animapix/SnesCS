// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Input
{
    /// <summary>Reads the button mask from one of the four automatic controller registers (index 0 to 3). Call after SnesConsole.WaitForFrame.</summary>
    /// <param name="index">Automatic controller register to read, from 0 to 3.</param>
    public static int ReadAutoJoypad(int index)
    {
        int r=Registers.JOY1L+((index&3)<<1);
        return Bus.Read8(r)|(Bus.Read8(r+1)<<8);
    }
    /// <summary>Captures the current state of connected input devices before reading their data with ReadLines or ReadSerial.</summary>
    public static void Latch()
    {
        Bus.Write8(Registers.JOYSER0,1); Bus.Write8(Registers.JOYSER0,0);
    }
    /// <summary>Reads both data lines of controller port 0 or 1 into bits 0 and 1 of the result. Each read advances both lines by one bit.</summary>
    /// <param name="port">Physical controller port, 0 or 1.</param>
    public static int ReadLines(int port) => Bus.Read8(Registers.JOYSER0+(port&1))&3;
    /// <summary>Reads bitCount consecutive bits from the first data line of port 0 or 1, most significant bit first. Call Latch before the first read.</summary>
    /// <param name="port">Physical controller port, 0 or 1.</param>
    /// <param name="bitCount">Number of bits to read from the first data line. Up to 32 bits fit in the return value.</param>
    public static int ReadSerial(int port,int bitCount)
    {
        int value=0;
        for(int i=0;i<bitCount;i++) value=(value<<1)|(ReadLines(port)&1);
        return value;
    }
    /// <summary>Decodes one SNES mouse movement byte into a signed displacement from -127 to 127.</summary>
    /// <param name="dataByte">Raw mouse movement byte. Bit 7 is the sign and bits 0 to 6 hold the magnitude.</param>
    public static int DecodeMouseMotion(int dataByte) =>
        (dataByte&128)!=0 ? -(dataByte&127) : dataByte&127;
}
