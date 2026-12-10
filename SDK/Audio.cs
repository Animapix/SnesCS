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
        ConfigureMixer();
    }

    /// <summary>Stops playback and synchronously installs a scene sample bank. Call after Initialize, during a transition.</summary>
    /// <param name="path">Project-relative .audio.json manifest listing WAV paths relative to the manifest.</param>
    public static bool LoadBank(string path)
    {
        int descriptor = Graphics.GetDescriptor(path);
        if (Bus.Read8(descriptor + 24) != 17) return false;
        Music.Stop();
        SoundEffects.Stop();
        WriteRegister(0x6c, 0xe0);
        SwitchBank(Graphics.ReadInt32(descriptor));
        ConfigureMixer();
        return true;
    }

    static void SwitchBank(int index) => throw new System.PlatformNotSupportedException();

    static void ConfigureMixer()
    {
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

    /// <summary>Starts a WAV with a hardware envelope. Returns false for an invalid envelope or a non-WAV resource.</summary>
    /// <param name="path">Project-relative WAV path.</param>
    /// <param name="voice">DSP voice from 0 to 7.</param>
    /// <param name="attack">Attack rate, 0 (slowest) to 15 (fastest).</param>
    /// <param name="decay">Decay rate, 0 (slowest) to 7 (fastest).</param>
    /// <param name="sustainLevel">Sustain threshold, 0 to 7. The default 7 sustains near the peak.</param>
    /// <param name="sustainRate">Sustain fade rate, 0 to 31. Zero holds the level.</param>
    /// <param name="pitch">DSP pitch, 0 to 16383. 4096 plays at the original rate.</param>
    /// <param name="volume">Stereo volume from 0 to 127.</param>
    public static bool PlayWithEnvelope(string path, int voice, int attack, int decay = 0,
        int sustainLevel = 7, int sustainRate = 0, int pitch = 4096, int volume = 80)
    {
        if (attack < 0 || attack > 15 || decay < 0 || decay > 7 ||
            sustainLevel < 0 || sustainLevel > 7 || sustainRate < 0 || sustainRate > 31) return false;
        int descriptor = Graphics.GetDescriptor(path);
        if (Bus.Read8(descriptor + 24) != 6) return false;
        PlayEnvelopeNote(voice, Bus.Read8(descriptor), pitch, volume,
            128 | (decay << 4) | attack, (sustainLevel << 5) | sustainRate);
        return true;
    }

    static void PlayEnvelopeNote(int voice, int instrument, int pitch, int volume, int adsr1, int adsr2)
    {
        int v = (voice & 7) << 4;
        WriteRegister(v, volume); WriteRegister(v + 1, volume);
        WriteRegister(v + 2, pitch); WriteRegister(v + 3, pitch >> 8);
        WriteRegister(v + 4, instrument);
        WriteRegister(v + 6, adsr2); WriteRegister(v + 5, adsr1);
        WriteRegister(0x5c, 0); WriteRegister(0x4c, 1 << (voice & 7));
    }

    internal static void SetGroupVolume(int group, int level)
    {
        int gain = level < 0 ? 0 : level > 128 ? 128 : level;
        SendGroupLevel(group, 8 - SoundEffects.VoiceCount, gain);
    }

    static void SendGroupLevel(int group, int firstEffectVoice, int level) =>
        throw new System.PlatformNotSupportedException();

    // Tag managed pan writes so the optional mixer can retain unscaled levels.
    static void WritePanRegister(int register, int value) => WriteRegister(register, value);

    // Linear balance: keep the louder side at full level. Endpoints avoid multiplication.
    static int ChannelVolume(int volume, int attenuation)
    {
        if (attenuation <= 0) return volume;
        if (attenuation >= 128) return 0;
        return (volume * (128 - attenuation) + 64) >> 7;
    }

    /// <summary>Starts a WAV on an explicit voice with its stereo balance set before key-on.</summary>
    /// <param name="path">Project-relative WAV path.</param>
    /// <param name="voice">DSP voice from 0 to 7. Use a reserved effect voice during music playback.</param>
    /// <param name="pan">Balance from -128 (left) to 128 (right), with 0 at the center.</param>
    /// <param name="pitch">DSP pitch, 0 to 16383. 4096 plays at the original rate.</param>
    /// <param name="volume">Level of the louder channel, from 0 to 127.</param>
    public static bool PlayPanned(string path, int voice, int pan, int pitch = 4096, int volume = 80)
    {
        int descriptor = Graphics.GetDescriptor(path);
        if (Bus.Read8(descriptor + 24) != 6) return false;
        int instrument = Bus.Read8(descriptor);
        if (pan == 0) Play(voice, instrument, pitch, volume);
        else if (pan < 0) PlayStereo(voice, instrument, pitch, volume, pan <= -128 ? 0 : ChannelVolume(volume, -pan));
        else PlayStereo(voice, instrument, pitch, ChannelVolume(volume, pan), volume);
        return true;
    }

    // The standard driver receives these five arguments in two port handshakes.
    static void PlayStereo(int voice, int instrument, int pitch, int left, int right)
    {
        int v = (voice & 7) << 4;
        WriteRegister(v, left); WriteRegister(v + 1, right);
        WriteRegister(v + 2, pitch); WriteRegister(v + 3, pitch >> 8);
        WriteRegister(v + 4, instrument); WriteRegister(v + 5, 0); WriteRegister(v + 7, 127);
        WriteRegister(0x5c, 0); WriteRegister(0x4c, 1 << (voice & 7));
    }

    /// <summary>Adjusts an active voice's stereo balance without restarting its sample.</summary>
    /// <param name="voice">DSP voice from 0 to 7.</param>
    /// <param name="pan">Balance from -128 (left) to 128 (right), with 0 at the center.</param>
    /// <param name="volume">Level of the louder channel, from 0 to 127.</param>
    public static void SetPan(int voice, int pan, int volume = 80)
    {
        int v = (voice & 7) << 4;
        WritePanRegister(v, ChannelVolume(volume, pan));
        WritePanRegister(v + 1, pan <= -128 ? 0 : ChannelVolume(volume, -pan));
    }

    /// <summary>Turns on the hardware echo, the reverberation of caves and halls, on all voices. The build reserves
    /// 2 KB of audio RAM per 16 ms of delay, at the top: the samples must fit below. Call it while the game loads,
    /// after Initialize and after each LoadBank: it waits up to half a second for the echo memory to be cleared.</summary>
    /// <param name="milliseconds">Delay between the sound and its echo, a constant from 1 to 240, rounded up to a multiple of 16.</param>
    public static void EnableEcho(int milliseconds)
    {
        int steps = (milliseconds + 15) >> 4;
        // Echo writes off and silent while the length changes. The DSP takes the new length when the
        // current pass ends: at most 240 ms.
        DisableEcho();
        WriteRegister(0x6d, EchoPage());
        WriteRegister(0x7d, steps);
        // FIR filter: the echo keeps its sound, without filtering.
        WriteRegister(0x0f, 127);
        for (int tap = 0x1f; tap <= 0x7f; tap += 0x10) WriteRegister(tap, 0);
        WaitAudio(26);
        // Echo writes on, with no input: the DSP fills the buffer with silence in one pass.
        WriteRegister(0x6c, 0x00);
        WaitAudio(((steps * 16) + 9) / 10 + 2);
        SetEcho(40);
    }

    /// <summary>Changes the echo during the game, once EnableEcho has reserved it.</summary>
    /// <param name="volume">Volume of the echo, from 0 (none) to 127.</param>
    /// <param name="feedback">Part of the echo sent back into it, from 0 (a single repeat) to 127 (repeats that fade slowly).</param>
    /// <param name="voiceMask">One bit per voice that goes into the echo. 255, the default, takes all eight voices.</param>
    public static void SetEcho(int volume, int feedback = 64, int voiceMask = 255)
    {
        WriteRegister(0x0d, EchoLevel(feedback));
        WriteRegister(0x4d, voiceMask & 255);
        WriteRegister(0x2c, EchoLevel(volume));
        WriteRegister(0x3c, EchoLevel(volume));
    }

    static int EchoLevel(int value) => value < 0 ? 0 : value > 127 ? 127 : value;

    /// <summary>Turns the echo off. The reserved audio RAM stays reserved.</summary>
    public static void DisableEcho()
    {
        WriteRegister(0x2c, 0); WriteRegister(0x3c, 0);
        WriteRegister(0x4d, 0); WriteRegister(0x0d, 0);
        WriteRegister(0x6c, 0x20);
    }

    // The first page of the echo buffer in audio RAM, set by the build.
    static int EchoPage() => throw new System.PlatformNotSupportedException();

    // The driver counts at 100 Hz on output port 2.
    static void WaitAudio(int ticks)
    {
        int last = Bus.Read8(0x2142), left = ticks;
        while (left > 0)
        {
            int now = Bus.Read8(0x2142);
            left -= (now - last) & 255;
            last = now;
        }
    }

    /// <summary>Sends key-off to a single voice.</summary>
    /// <param name="voice">DSP voice from 0 to 7.</param>
    public static void StopVoice(int voice) => StopVoices(1 << (voice & 7));

    /// <summary>Stops the voices selected by the bit mask. For example, 128 stops voice 7.</summary>
    /// <param name="voiceMask">One bit per voice to stop. For example, 1 selects voice 0 and 128 selects voice 7.</param>
    public static void StopVoices(int voiceMask) => WriteRegister(0x5c,voiceMask);
}
