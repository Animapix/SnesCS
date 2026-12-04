// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

public static class Audio
{
    [Routine65816("install_audio_driver")]
    static void Install() => throw new System.PlatformNotSupportedException();

    /// <summary>Installs the audio driver on the SPC700 and initializes the mixer. Call once before playing the first sound.</summary>
    public static void Initialize()
    {
        Install();
        WriteRegister(0x6c,0x20); WriteRegister(0x2c,0); WriteRegister(0x3c,0);
        WriteRegister(0x4d,0); WriteRegister(0x2d,0); WriteRegister(0x3d,0);
        WriteRegister(0x5d,3); WriteRegister(0x0c,96); WriteRegister(0x1c,96); WriteRegister(0x5c,0);
    }
    /// <summary>Writes one byte to an S-DSP sound register and waits for the SPC700 to acknowledge it.</summary>
    /// <param name="register">S-DSP register number.</param>
    /// <param name="value">Byte to write to the register.</param>
    public static void WriteRegister(int register,int value)
    {
        int token=(Bus.Read8(0x2140)+1)&255;
        Bus.Write8(0x2141,register); Bus.Write8(0x2142,value);
        Bus.Write8(0x2140,token);
        while(Bus.Read8(0x2140)!=token) { }
    }
    /// <summary>Plays an instrument on voice 0 to 7. Instrument 0 is built in. A pitch of 4096 plays the sample at its original rate. Volume ranges from 0 to 127 and applies to both channels.</summary>
    /// <param name="voice">Sound channel, from 0 to 7.</param>
    /// <param name="instrument">Sample number. Use 0 for the built-in waveform.</param>
    /// <param name="pitch">Playback pitch, from 0 to 16383. Use 4096 for the original sample rate.</param>
    /// <param name="volume">Volume on both stereo channels, from 0 (silent) to 127 (maximum).</param>
    public static void Play(int voice,int instrument,int pitch,int volume)
    {
        int v=(voice&7)<<4;
        WriteRegister(v,volume); WriteRegister(v+1,volume);
        WriteRegister(v+2,pitch); WriteRegister(v+3,pitch>>8);
        WriteRegister(v+4,instrument); WriteRegister(v+5,0); WriteRegister(v+7,127);
        WriteRegister(0x5c,0); WriteRegister(0x4c,1<<(voice&7));
    }
    /// <summary>Plays an imported WAV on the selected voice. Returns true if the resource is a WAV.</summary>
    /// <param name="voice">Sound channel, from 0 to 7.</param>
    /// <param name="fileName">Project-relative path to the WAV file.</param>
    /// <param name="pitch">Playback pitch from 0 to 16383. Use 4096 for the original rate.</param>
    /// <param name="volume">Volume on both stereo channels, from 0 to 127.</param>
    public static bool Play(int voice, string fileName, int pitch, int volume)
    {
        int descriptor = Graphics.GetDescriptor(fileName);
        if (Bus.Read8(descriptor + 24) != 6) return false;
        Play(voice, Bus.Read8(descriptor), pitch, volume);
        return true;
    }

    /// <summary>Plays a WAV sound effect. Returns true if the resource is a WAV.</summary>
    /// <param name="path">Project-relative path to the WAV file.</param>
    /// <param name="voice">Sound channel from 0 to 7. Defaults to 7, which the music sequencer leaves available.</param>
    /// <param name="pitch">Playback pitch from 0 to 16383. Defaults to 4096 for the original rate.</param>
    /// <param name="volume">Volume on both stereo channels from 0 to 127. Defaults to 80.</param>
    public static bool Play(string path, int voice = 7, int pitch = 4096, int volume = 80) =>
        Play(voice, path, pitch, volume);

    /// <summary>Stops the voices selected by the bit mask. For example, 128 stops voice 7.</summary>
    /// <param name="voiceMask">One bit per voice to stop. For example, 1 selects voice 0 and 128 selects voice 7.</param>
    public static void StopVoices(int voiceMask) => WriteRegister(0x5c,voiceMask);
}
