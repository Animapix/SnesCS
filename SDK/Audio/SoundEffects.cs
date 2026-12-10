// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Arbitrates requested WAV effects on the reserved DSP voices.</summary>
public static class SoundEffects
{
    /// <summary>Sets the level of active and future sounds on the reserved effect voices. Requires the standard driver.</summary>
    /// <param name="level">0 mutes, 64 halves each channel, and 128 restores the original levels.</param>
    public static void SetVolume(int level) => Audio.SetGroupVolume(1, level);

#if SNES_TWO_EFFECT_VOICES
    /// <summary>Number of DSP voices reserved for arbitration by this build.</summary>
    public const int VoiceCount = 2;

    sealed class Voice
    {
        public bool Queued;
        public int Priority, Remaining, Instrument, Pitch, Volume;

        public void Advance(int voice)
        {
            if (Queued)
            {
                Audio.Play(voice, Instrument, Pitch, Volume);
                Queued = false;
            }
            else if (Remaining > 0) Remaining--;
        }
    }

    static readonly Voice first = new Voice();
    static readonly Voice second = new Voice();
    static bool preferSecond;

    static Voice? Select(int priority)
    {
        // Use an available voice first. Among busy voices, replace the weakest.
        // On ties preserve the earlier request; rotate free voices between calls.
        bool freeFirst = !first.Queued && first.Remaining <= 0;
        bool freeSecond = !second.Queued && second.Remaining <= 0;
        if (freeFirst && freeSecond) return preferSecond ? second : first;
        if (freeFirst) return first;
        if (freeSecond) return second;
        Voice weakest = first.Priority < second.Priority ? first :
            second.Priority < first.Priority ? second : preferSecond ? first : second;
        return priority > weakest.Priority ? weakest : null;
    }
#else
    /// <summary>Number of DSP voices reserved for arbitration by this build.</summary>
    public const int VoiceCount = 1;
    static bool pending;
    static int instrument, pitch, volume, priority, protection;
    static int activePriority, remaining;
#endif

    /// <summary>Queues a candidate for the next Update. Higher priority wins. For equal priority the first request wins.</summary>
    /// <param name="path">Project-relative WAV path.</param>
    /// <param name="priority">Higher values take precedence.</param>
    /// <param name="protectFrames">Number of subsequent updates during which only a higher priority may interrupt this effect.</param>
    /// <param name="pitch">DSP pitch, 0 to 16383. 4096 plays at the original rate.</param>
    /// <param name="volume">Stereo volume from 0 to 127.</param>
    public static void Request(string path, int priority = 0, int protectFrames = 0, int pitch = 4096, int volume = 80)
    {
#if SNES_TWO_EFFECT_VOICES
        Voice? target = Select(priority);
        if (target == null) return;
        int descriptor = Graphics.GetDescriptor(path);
        if (Bus.Read8(descriptor + 24) != 6) return;
        target.Instrument = Bus.Read8(descriptor);
        target.Priority = priority;
        target.Remaining = protectFrames;
        target.Volume = volume;
        target.Pitch = pitch;
        target.Queued = true;
        preferSecond = target == first;
#else
        if ((pending && priority <= SoundEffects.priority) || (remaining > 0 && priority <= activePriority)) return;
        int descriptor = Graphics.GetDescriptor(path);
        if (Bus.Read8(descriptor + 24) != 6) return;
        pending = true;
        instrument = Bus.Read8(descriptor);
        SoundEffects.priority = priority;
        protection = protectFrames;
        SoundEffects.pitch = pitch;
        SoundEffects.volume = volume;
#endif
    }

    /// <summary>Plays at most one winner per reserved voice and discards all other requests. Call once after submitting the frame's requests.</summary>
    public static void Update()
    {
#if SNES_TWO_EFFECT_VOICES
        first.Advance(7);
        second.Advance(6);
#else
        if (pending)
        {
            Audio.Play(7, instrument, pitch, volume);
            activePriority = priority;
            remaining = protection;
            pending = false;
        }
        else if (remaining > 0) remaining--;
#endif
    }

    /// <summary>Stops all reserved effect voices, discards pending requests and releases priority protection.</summary>
    public static void Stop()
    {
#if SNES_TWO_EFFECT_VOICES
        first.Queued = false;
        second.Queued = false;
        first.Remaining = 0;
        second.Remaining = 0;
        preferSecond = false;
        Audio.StopVoices(192);
#else
        pending = false;
        remaining = 0;
        Audio.StopVoices(128);
#endif
    }
}
