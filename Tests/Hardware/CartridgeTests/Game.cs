// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Game
{
    [RomResource("stream.bin")] static int StreamData() => 0;
    static void WriteWord(int port,int value)
    {
        Bus.Write8(port,value);
        Bus.Write8(port,value>>8);
    }
    static int ReadInt32(int p) => Bus.Read8(p) | (Bus.Read8(p+1)<<8) | (Bus.Read8(p+2)<<16) | (Bus.Read8(p+3)<<24);
    static bool MatchesStream(int a,int b,int c,int d) =>
        ReadInt32(0x7f2100)==a && ReadInt32(0x7f2104)==b && ReadInt32(0x7f2108)==c && ReadInt32(0x7f210c)==d;
    static int Measure()
    {
#if OBC1
        Bus.Write8(0x7ff5,1);
        Bus.Write8(0x7ff6,7);
        Bus.Write8(0x7ff0,42);
        return Bus.Read8(0x781c); // Base $7800 + 4 * object 7.
#elif CX4
        Bus.Write8(0x7f80,42);
        Bus.Write8(0x7f81,12);
        return Bus.Read8(0x7fc0); // Mirror of the first Cx4 register.
#elif SDD1
        Sdd1.Decompress(StreamData(),0x12100,16);
        if(!MatchesStream(-1016899324,243049766,2044923432,-600104839)) return 1;
        Bus.Write8(0x4804,2);
        Bus.Write8(0x4805,1);
        return Bus.Read8(0x4804)+40;
#elif SPC7110 || SPC7110_RTC
        Spc7110.StartBlock(0,0,0);
        for(int i=0;i<16;i++) Bus.Write8(0x7f2100+i,Spc7110.ReadByte());
        if(!MatchesStream(1881153038,1897930302,823861055,1079729973)) return 1;
        Bus.Write8(0x482e,0);
        Bus.Write8(0x4820,6); Bus.Write8(0x4821,0);
        Bus.Write8(0x4824,7); Bus.Write8(0x4825,0);
        while ((Bus.Read8(0x482f)&128)!=0) { }
        return Bus.Read8(0x4828); // Multiplication in the chip.
#elif DSP1
        Bus.Write8(0x208000,0);
        WriteWord(0x208000,84); WriteWord(0x208000,0x4000);
        return Bus.Read8(0x208000);
#elif DSP2
        Bus.Write8(0x208000,9);
        WriteWord(0x208000,6); WriteWord(0x208000,7);
        return Bus.Read8(0x208000);
#elif DSP3
        Bus.Write8(0x208000,6); WriteWord(0x208000,0x0a0a);
        Bus.Write8(0x208000,3); WriteWord(0x208000,0x0402);
        return Bus.Read8(0x208000);
#elif DSP4
        WriteWord(0x308000,0); WriteWord(0x308000,6); WriteWord(0x308000,7);
        return Bus.Read8(0x308000);
#elif ST010
        Bus.Write8(0x600000,0);
        Bus.Write8(0x680000,3); Bus.Write8(0x680001,0);
        Bus.Write8(0x680002,7); Bus.Write8(0x680003,0);
        Bus.Write8(0x680020,6); Bus.Write8(0x680021,128);
        while ((Bus.Read8(0x680021)&128)!=0) { }
        return Bus.Read8(0x680010);
#elif ST011
        Bus.Write8(0x68012c,0x55); Bus.Write8(0x68012e,0xaa);
        Bus.Write8(0x680000,4);
        return 42+Bus.Read8(0x68012c)+Bus.Read8(0x68012e);
#elif ST018
        Bus.Write8(0x3804,0); Bus.Write8(0x3804,1); Bus.Write8(0x3804,0);
        return Bus.Read8(0x3804)==0x81 ? 42 : 0;
#elif SRTC
        Bus.Write8(0x2801,0x0d);
        int start=Bus.Read8(0x2800)&15;
        int units=Bus.Read8(0x2800)&15;
        return start==15 && units<10 ? 42 : 0;
#elif HiROM_SRAM
        Bus.Write8(0x306123,42);
        return Bus.Read8(0xb06123);
#elif LoROM_SRAM
        Bus.Write8(0x700123,42);
        return Bus.Read8(0xf00123);
#else
#error Profile without a measurement in this example.
#endif
    }
    static void Main()
    {
        SnesConsole.InitializeBlank();
        if (!Graphics.LoadSprite("mushroom.png")) return;
        Video.SetBrightness(15);
        int result=Measure();
        Bus.Write8(0x7f2004,result); Bus.Write8(0x7f2005,0xa7);
        while(true)
        {
            SnesConsole.WaitForFrame();
            Graphics.DrawSprite(0,result+64,96);
        }
    }
}
