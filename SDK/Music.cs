// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Music
{
    static int start, position, frame, activeVoices;
    static bool looping;
    static int GetDescriptor(string fileName) => throw new System.PlatformNotSupportedException();

    /// <summary>Selects a MIDI resource and replaces the current sequence if the resource is recognized. Returns true on success. Set loop to repeat playback and call Update once per frame to advance it.</summary>
    /// <param name="fileName">Name of the MIDI resource included in the game.</param>
    /// <param name="loop">Set to true to restart the sequence when it ends.</param>
    public static bool Play(string fileName,bool loop)
    {
        int p=GetDescriptor(fileName);
        if(Bus.Read8(p+24)!=2) return false;
        Stop();
        start=Graphics.ReadInt32(p); position=start; frame=0; looping=loop;
        return true;
    }
    /// <summary>Stops the current music sequence and releases its active voices.</summary>
    public static void Stop()
    {
        if(activeVoices!=0) Audio.StopVoices(activeVoices);
        activeVoices=0;position=0;
    }
    /// <summary>Plays or releases the notes scheduled for this frame on voices 0 to 6. Call once per frame after WaitForFrame.</summary>
    public static void Update()
    {
        if(position==0) return;
        while(Graphics.ReadInt32(position)<=frame)
        {
            int cmd=Bus.Read8(position+4);
            if(cmd==255)
            {
                Stop();
                if(looping){position=start;frame=0;}
                return;
            }
            if(cmd>=128)
            {
                int bit=1<<(cmd&7);
                Audio.StopVoices(bit);activeVoices&=~bit;
            }
            else
            {
                int pitch=Bus.Read8(position+5)|(Bus.Read8(position+6)<<8);
                Audio.Play(cmd,0,pitch,Bus.Read8(position+7));activeVoices|=1<<cmd;
            }
            position+=8;
        }
        frame++;
    }
}
