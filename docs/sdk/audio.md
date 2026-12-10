# Audio

[SDK reference](../SDK.md) · Sound effects, echo, audio banks and MIDI music.

## Audio

- `void Initialize()` — Installs the SPC700 driver and initializes the mixing registers. Call this method once before the first audio access.
- `void WriteRegister(int register, int value)` — Sends the driver the number of an S-DSP register and a one-byte value. Waits for the SPC700 acknowledgment.
- `void Play(int voice, int instrument, int pitch, int volume)` — Starts a sound on voice 0 to 7. instrument is 0 for the built-in wave or the number of an imported WAV. pitch is the DSP playback step (4096 for the original frequency, range 0 to 16383). A volume from 0 to 127 is applied to both channels. With music, keep voice 7 for sound effects.
- `bool Play(string path, int voice = 7, int pitch = 4096, int volume = 80)` — Plays a WAV by relative path. By default, voice 7 is free during the music, the pitch is the file's own and the volume is 80 out of 127. Returns `false` for a descriptor of another type.
- `bool Play(int voice, string fileName, int pitch, int volume)` — Plays the WAV given by its path relative to the project. The playback parameters are the same as those of the numeric overload. Returns `false` for a descriptor of another type.
- `void StopVoices(int voiceMask)` — Sends a stop to the voices given by the mask. Bit n selects voice n.

### Audio RAM budget at compile time

When the ROM installs the audio driver, the `Audio RAM:` line of `dotnet build` gives the bytes allocated out of 65,536 and the bytes still available for samples. The count includes the region reserved for the driver (alignment and optional mixer included), the 1,024 bytes of the DSP directory, the BRR-compressed samples (built-in instrument included), and the 576 bytes reserved at the bottom of memory and in the IPL window. With [the echo](#echo), the count also includes its buffer at the top of memory. MIDI sequences are read from ROM. Reservations made by custom audio code are not analyzed.

If a sample no longer fits in the bank, the diagnostic names the file. At placement time, it gives the required BRR size, the room still available and the overflow in bytes.

### Echo

The S-DSP has a hardware echo: each voice can be heard again a little later, softer, as in a cave or a hall.

```csharp
Audio.Initialize();
Audio.EnableEcho(64);          // 64 ms between the sound and its echo
Audio.SetEcho(60, 80);         // volume 60, feedback 80, all voices
Audio.SetEcho(60, 80, 0x80);   // only voice 7, the sound effect voice
Audio.DisableEcho();
```

| Call | Behavior |
|---|---|
| `EnableEcho(milliseconds)` | Turns the echo on for all voices, with volume 40 and feedback 64. The delay is a constant from 1 to 240 ms, rounded up to a multiple of 16 ms. The call waits about 0.35 s at 64 ms, 0.55 s at 240 ms, while the echo memory is cleared: call it while the game loads, after `Initialize`, and again after each `LoadBank`. |
| `SetEcho(volume, feedback = 64, voiceMask = 255)` | Changes the echo during the game. `volume` and `feedback` go from 0 to 127; a high feedback makes repeats that fade slowly. Bit n of `voiceMask` sends voice n into the echo. |
| `DisableEcho()` | Turns the echo off. The memory stays reserved. |

The echo needs 2 KB of audio RAM per 16 ms of delay: 8 KB at 64 ms, 30 KB at 240 ms. The build reads the delay of every `EnableEcho` call, reserves the longest one at the top of the audio RAM and places the samples below. A delay that is not a constant stops the build with `SNES002`. The `Audio RAM:` line shows the reservation, for example `SDK echo buffer 8192 for 64 ms, alignment 192`; if the samples no longer fit, the diagnostic gives the overflow and the size of the echo. Measured in Mesen PAL, `SetEcho` takes 0.53 ms and `DisableEcho` 0.50 ms. A game that does not call `EnableEcho` keeps the whole audio RAM for its samples.

### Audio banks per scene

After `Audio.Initialize()`, `Audio.LoadBank("Sounds/Forest.audio.json")` stops the MIDI sequence, clears the sound effect requests and mutes the DSP before replacing the bank. The path must point to a manifest of the project. The method returns `false` for a descriptor of another type. A missing resource or a bank that is too large produces an error at compile time.

The manifest is a JSON array of WAV paths relative to the manifest's folder, for example `["Flute.wav", "Effects/Jump.wav"]`. Also include the WAVs tied to the MIDI by its `.bank.json` file. MIDI sequences stay in ROM. Referenced samples that appear in no manifest are shared by all banks and are available from initialization. The same WAV can belong to several banks. The number of each sample stays stable in the ROM (255 distinct WAVs at most). An entry missing from the active bank produces silence.

The call is synchronous. The standard driver stays in audio RAM. The SDK transfers the needed directory entries and the BRR samples in three-byte packets. Plan the transfer during a transition. Group volumes go back to their initial value. After the method returns, apply the desired settings again and call `Music.Play` to start the scene's music. With the PAL test ROM, Mesen measures about 30 ms for the bank containing a WAV of 1,152 BRR bytes and 112 ms for the one containing a WAV of 4,608 BRR bytes, between the call and its return. The compile-time report shows the initial bank and each scene bank separately.

### Music and sound effect volume

After `Audio.Initialize()`, `Music.SetVolume(level)` sets the music voices. `SoundEffects.SetVolume(level)` sets the voice or voices reserved for sound effects. Both groups start at 128. Values are clamped between 0 (mute) and 128 (initial volume). At 64, each channel gets half of its initial amplitude, rounded down. The setting keeps the panning and acts on current and following notes. Playback continues even at zero.

Call these methods when the volume changes. The standard SPC700 driver applies the gain without a per-frame update. The compiler includes the mixer when the ROM uses this API. Direct DSP writes with `Audio.WriteRegister` bypass the mixer.

In the PAL test ROM, Mesen measures about 0.72 ms to lower three music voices, 0.38 ms to mute a sound effect voice and 0.59 ms to restore the three music voices. In a separate trigger test, the same sound effect at full volume costs 0.542 ms with the standard driver. With the mixer, it costs 0.583 ms with the music at 100% and 0.579 ms with the music at 50%, that is about 0.04 ms of overhead per trigger. These measurements include waiting for the SPC700 reply.

### Hardware envelope per note

`Audio.PlayWithEnvelope(path, voice, attack, decay = 0, sustainLevel = 7, sustainRate = 0, pitch = 4096, volume = 80)` starts a WAV. The DSP applies the envelope from the start of the note. The values are hardware indices. An envelope value out of range or a recognized resource of another type returns `false` before anything is triggered.

| Parameter | Range | Effect |
|---|---:|---|
| `attack` | 0–15 | Rise speed. 15 gives the fastest attack. |
| `decay` | 0–7 | Decrease speed after the peak, down to the sustain level. |
| `sustainLevel` | 0–7 | Sustain level, from lowest to highest. |
| `sustainRate` | 0–31 | At zero, the level is held. Above zero it decreases, faster for large indices. |

`Audio.StopVoice(voice)` triggers the hardware release at a fixed speed. The audible duration also depends on the length and the loop of the WAV. The DSP changes the volume on its own. The game can set an attack at each trigger without calling an update method every frame.

Mesen PAL measurement with the standard driver, same voice, same looped WAV, same pitch and same volume: 0.48 ms at trigger for each of the two attacks (`attack = 15`: 10,198 master cycles, `attack = 4`: 10,250), compared with 0.53 ms with `Audio.Play` at fixed gain (11,370 cycles). With the default decay and sustain values, the standard driver sends the attack and the sample in the same command. Triggering needs two exchanges with the SPC700. The other ADSR settings use a third exchange.

### Panning per voice

`Audio.PlayPanned(path, voice, pan, pitch = 4096, volume = 80)` starts the WAV on an explicit voice (0 to 7). Both volumes are applied before the sound starts. `pan` goes from −128 (left) to +128 (right). At the center (0), each channel gets the requested volume. Between the center and an edge, the opposite channel is lowered linearly, rounded to the nearest integer. Values beyond the edges are clamped. The method returns `false` for a recognized resource of another type.

`Audio.SetPan(voice, pan, volume = 80)` adjusts the volumes of a playing voice without restarting the note. `Audio.StopVoice(voice)` sends a key-off to that voice only. Use a voice reserved for sound effects to keep the mix during a song. The next MIDI attack or arbitrated request on the same voice rewrites its volumes. These manual calls do not change the priorities or the requests of `SoundEffects`.

In the PAL test with music playing and two reserved voices, the two calls to `PlayPanned` take 0.78 ms together at the center and 0.87 ms at the left and right edges with the standard driver (16,674 and 18,414 master cycles in Mesen). The measurement includes starting the sounds. A fixed pan needs no extra call while they play.

### Sound effect arbitration

After `Audio.Initialize()`, call `SoundEffects.Request(path, priority = 0, protectFrames = 0, pitch = 4096, volume = 80)` for each requested sound effect, then `SoundEffects.Update()` once at the end of the game logic, including frames without a request. By default, voice 7 plays at most one attack per call to Update. The highest priority wins, and the first request breaks ties. Rejected requests are dropped.

`protectFrames` reserves the voice for that number of following calls to Update. Only a strictly higher priority can interrupt this protection. Zero allows a new sound from the next frame. The protection measures a duration chosen by the game, independently of the length of the WAV. When it expires, the sound continues until it ends or is replaced. `SoundEffects.Stop()` stops all the voices reserved for sound effects and cancels the pending request and the protection. `Music.Stop()` frees the music voices. Direct calls to `Audio.Play` and `Audio.StopVoices` keep immediate hardware control and bypass this arbitration.

To reserve two voices, set `<SnesSoundEffectVoices>2</SnesSoundEffectVoices>` in the project's `PropertyGroup`, or build with `-p:SnesSoundEffectVoices=2`. The game keeps the same calls. DSP voices 7 and 6 can each start one sound per frame. The MIDI sequencer then only uses voices 0 to 5. A chord of seven simultaneous notes triggers a compile error with the path of the MIDI and the frame concerned. The default value is 1. `SoundEffects.VoiceCount` gives the number chosen at compile time.

In two-voice mode, a request takes a free voice first. When both are protected or already assigned in the frame, only a request with a higher priority than the lowest one can replace it. To keep a sound playing for several frames, set `protectFrames`.

Reference measurements in Mesen on the PAL test ROM with the standard audio driver. The durations include the calls to `Request`, the call to `Update` and, when a sound is kept, its trigger on the DSP.

| Work done in one frame | Measured time |
|---|---:|
| One call to `Update` when idle | 0.014 ms |
| One request and one trigger | 0.40 ms |
| Three requests with priorities 1, 3 and 2, one trigger | 0.60 ms |

With music playing, on the PAL sequence "jump + coin, then hit", the measured cost of the sound effect calls alone is 0.028 ms when idle after initialization, 0.82 ms to start both sounds and 0.47 ms to replace the lowest priority one. On the same path in one-voice mode, the measurements are 0.014 ms, 0.53 ms (only the coin starts) and 0.41 ms respectively.

## Music

To compose a music without another tool, use StudioSNES, the music studio of the [SnesCS extension for VS Code](../../Extension/README.md#music-and-sound-effects). It exports the MIDI, its `.bank.json` and the WAVs of its instruments next to the project file, ready for `Music.Play`. The studio plays the music as the console does and shows the audio RAM its instruments take. It also saves an instrument as a sound effect in `Sounds/`, for `Audio.Play`. A MIDI made with another editor opens in the studio too.

- `bool Play(string fileName, bool loop)` — Selects the MIDI by its path relative to the project, stops the previous sequence and prepares playback. loop enables looping. Returns true for a recognized sequence and false if the descriptor is of another type.
- `void Stop()` — Stops the active voices of the sequence and puts playback in the stopped state.
- `void Update()` — Sends to the music voices (0 to 6 by default, 0 to 5 with two sound effect voices) the events that are due according to the SPC700 clock. Call after each `WaitForFrame()`. A late call catches up with the elapsed time, but the attacks are sent at the time of this call. The standard driver's hardware counter wraps after 2.56 seconds. For a long pause, stop then restart the music. With a custom `AudioDriver.spc` driver, the sequencer advances by one frame per call.

### MIDI instrument bank

Next to `theme.mid`, the optional file `theme.bank.json` maps MIDI channels to samples. The array contains 1 to 16 objects in channel order, starting at channel 1. Each channel that plays a note must have an entry. `Wave` is the path of the WAV relative to the MIDI's folder, in the project. `Root` is the MIDI note number (0 to 127) that plays the WAV at its original frequency. Without a bank, the sequencer uses the built-in wave. The MIDI channel sets the timbre. The sequencer assigns a hardware voice to each note separately, within a limit of seven simultaneous notes (six with two sound effect voices) for the whole song. MIDI program changes must keep the value 0.

```json
[{"Wave":"instruments/flute.wav","Root":72}]
```

The compiler accepts a WAV loop point in the RIFF `smpl` format (one forward, whole and infinite loop). It adapts the bounds to the DSP frequency and to BRR blocks of 16 samples. The MIDI note-off frees the voice. Synthesis and release settings specific to a music editor stay separate from the PCM data of the WAV.

If the loop keeps no complete BRR block after alignment, the diagnostic gives the WAV file, the two source indices (end included), the source frequency and the length at 32 kHz before alignment. Adjust the bounds to keep at least one block of 16 samples.
