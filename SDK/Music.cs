// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Music
{
    static int start, position, frame, activeVoices;
    static bool looping;
    static int clockRate, lastTick, remainder, nextEvent;
    static int GetDescriptor(string fileName) => throw new System.PlatformNotSupportedException();

    /// <summary>Selects a MIDI resource and replaces the current sequence if the resource is recognized. Returns true on success. Set loop to repeat playback and call Update once per frame to advance it.</summary>
    /// <param name="fileName">Project-relative path to the MIDI resource, or its legacy name in Audio.</param>
    /// <param name="loop">Set to true to restart the sequence when it ends.</param>
    public static bool Play(string fileName,bool loop)
    {
        int p=GetDescriptor(fileName);
        if(Bus.Read8(p+24)!=2) return false;
        Stop();
        start=Graphics.ReadInt32(p); position=start; frame=0; looping=loop;
        clockRate=Bus.Read8(p+8);
        lastTick=Bus.Read8(0x2142);
        remainder=0;
        nextEvent=Graphics.ReadInt32(position);
        return true;
    }
    /// <summary>Stops the current music sequence and releases its active voices.</summary>
    public static void Stop()
    {
        if(activeVoices!=0) Audio.StopVoices(activeVoices);
        activeVoices=0;position=0;
    }
    // The compiler unpacks the four ROM bytes directly into the voice command.
    static void PlayNote(int voice, int data) =>
        Audio.Play(voice, Bus.Read8(data + 3), Bus.Read8(data) | (Bus.Read8(data + 1) << 8), Bus.Read8(data + 2));

    /// <summary>Dispatches due notes on voices 0 to 6. Call after WaitForFrame. The standard SPC700 driver keeps time between calls. A custom driver advances the sequence by one frame per call.</summary>
    public static void Update()
    {
        if(position==0) return;
        if(clockRate!=0)
        {
            int now=Bus.Read8(0x2142);
            int ticks=(now-lastTick)&255;
            lastTick=now;
            remainder+=ticks*clockRate;
            while(remainder>=100){remainder-=100;frame++;}
        }
        while(nextEvent<=frame)
        {
            int cmd=Bus.Read8(position+4);
            if(cmd==255)
            {
                if(!looping || nextEvent==0){Stop();return;}
                frame-=nextEvent;
                position=start;
            }
            else if(cmd>=128)
            {
                int bit=1<<(cmd&7);
                Audio.StopVoices(bit);activeVoices&=~bit;
            }
            else
            {
                PlayNote(cmd, position + 5);
                activeVoices |= 1 << cmd;
            }
            if(cmd!=255) position+=9;
            nextEvent=Graphics.ReadInt32(position);
        }
        if(clockRate==0) frame++;
    }
}
