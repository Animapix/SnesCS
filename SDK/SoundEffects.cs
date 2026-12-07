// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Arbitrates requested WAV effects on voice 7 of the standard audio driver.</summary>
public static class SoundEffects
{
    static bool pending;
    static int instrument, pitch, volume, priority, protection;
    static int activePriority, remaining;

    /// <summary>Queues a candidate for the next Update. Higher priority wins. For equal priority the first request wins.</summary>
    /// <param name="path">Project-relative WAV path.</param>
    /// <param name="priority">Higher values take precedence.</param>
    /// <param name="protectFrames">Number of subsequent updates during which only a higher priority may interrupt this effect.</param>
    /// <param name="pitch">DSP pitch, 0 to 16383. 4096 plays at the original rate.</param>
    /// <param name="volume">Stereo volume from 0 to 127.</param>
    public static void Request(string path, int priority = 0, int protectFrames = 0, int pitch = 4096, int volume = 80)
    {
        if ((pending && priority <= SoundEffects.priority) || (remaining > 0 && priority <= activePriority)) return;
        int descriptor = Graphics.GetDescriptor(path);
        if (Bus.Read8(descriptor + 24) != 6) return;
        pending = true;
        instrument = Bus.Read8(descriptor);
        SoundEffects.priority = priority;
        protection = protectFrames;
        SoundEffects.pitch = pitch;
        SoundEffects.volume = volume;
    }

    /// <summary>Plays at most one winner and discards all other requests. Call once after submitting the frame's requests.</summary>
    public static void Update()
    {
        if (pending)
        {
            Audio.Play(7, instrument, pitch, volume);
            activePriority = priority;
            remaining = protection;
            pending = false;
        }
        else if (remaining > 0) remaining--;
    }

    /// <summary>Stops voice 7, discards pending requests and releases priority protection.</summary>
    public static void Stop()
    {
        pending = false;
        remaining = 0;
        Audio.StopVoices(128);
    }
}
