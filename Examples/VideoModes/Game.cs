// SPDX-License-Identifier: MPL-2.0
using SuperNes;

static class Game
{
    [RomResource("pattern.bin")] static int Pattern() => 0;
    [RomResource("mode7.bin")] static int Mode7Background() => 0;
    [RomResource("stripes.bin")] static int Stripes() => 0;
    [Routine65816("activer_interruptions")] static void Interrupts() { }

    static void Display(int mode)
    {
        Video.ForceBlank();
        Ppu.SetMode(mode,0); Ppu.SetScreens(1,0);
        Ppu.SetTilemap(0,0x4000,0);
        Bus.Write8(0x210b,0);
        Video.LoadVram(Pattern()+64,0x4000,2048);
        Video.LoadVram(Pattern(),0,64);
        Ppu.SetScroll(0,0,0);
        if(mode==7)
        {
            Video.LoadVram(Mode7Background(),0,32768);
            Ppu.SetMode7Matrix(256,0,0,256,0,0);
        }
        Palette.SetColor(0,1,1,2);
        Palette.SetColor(1,31,20,8);
        Video.SetBrightness(15);
    }
    static void Main()
    {
        SnesConsole.Initialize();
        int mode=0;
        Display(mode);
        Bus.Write8(0x7f2000,0); Bus.Write8(0x7f2001,0);
        Interrupts();
        Dma.ConfigureHdma(2,0,0,Stripes(),0);
        Dma.EnableHdma(4);
        int previous=0;
        while(true)
        {
            SnesConsole.WaitForFrame();
            int pad=SnesConsole.ReadController(0);
            if ((pad & Button.R)!=0 && (previous & Button.R)==0)
            {
                mode=(mode+1)&7;
                Dma.EnableHdma(0);
                Display(mode);
                Dma.EnableHdma(4);
            }
            Bus.Write8(0x7f2002,mode);
            previous=pad;
        }
    }
}
