# Timing

[SDK reference](../SDK.md) · PAL/NTSC time base and frame cadence.

## GameClock

A PAL console shows 50 frames per second, an NTSC console 60. A game that moves its hero by one pixel per frame therefore runs 17 % slower in PAL, and a 3-second timer counted in frames lasts 3.6 seconds. This was the case of most games of the time. `GameClock` lets a game keep that behavior or give the same durations on both consoles.

```csharp
GameClock.SetMode(ClockMode.RealTime);   // 60 logic steps per second, PAL or NTSC
while (true)
{
    int steps = GameClock.Wait();          // replaces SnesConsole.WaitForFrame()
    for (int i = 0; i < steps; i++) Logic();   // movement, timers, animations: tuned for 60 Hz
    Draw();
}
```

| Call | Result |
|---|---|
| `int Wait()` | Waits for the next frame like `SnesConsole.WaitForFrame` and returns the logic steps to run. `ClockMode.Regional` (default): 1 per frame. `ClockMode.RealTime`: 1 per frame in NTSC; in PAL, 1 per frame and 2 one frame in five, that is 60 per second. |
| `void SetMode(int clockMode)` | `ClockMode.Regional` or `ClockMode.RealTime`. |
| `bool IsPal`, `int FramesPerSecond` | Region of the console, read from the PPU at the first use, whatever the region of the ROM. |
| `int FramesFor(int milliseconds)` | Video frames that last this time on this console, rounded: 150 for 3,000 ms in PAL, 180 in NTSC. |
| `int PerFrame(int perFrameAt60Hz)` | A speed set for 60 Hz converted to this console: unchanged in NTSC, × 6 / 5 rounded in PAL. For a game that keeps one update per frame and wants smooth motion: the steps of `RealTime` give the exact logic but move twice one frame in five in PAL. |
| `int Frames`, `int LateFrames` | Frames since the first `Wait`, missed frames included, and the number of missed frames. |

**Missed frame.** When the game's work lasts longer than one frame, `Wait` sees that a vertical blank began while the game was still working and returns one more step: the game keeps its pace. Only one frame is caught up: after a longer pause, such as a loading, the game resumes where it stopped instead of jumping forward. For this, `Wait` sets the vertical timer to line 225 and reads its TIMEUP flag ($4211), which stays set until read. The RDNMI flag would not do: the console also clears it at the end of the vertical blank, and a frame that ends during the display would go unnoticed. The CPU keeps interrupts masked, so the timer only raises the flag. `Wait` writes $4200 (NMITIMEN) with automatic controller reading on; a game that uses the IRQ timer or reads $4211 itself must not use `GameClock.Wait`.

**Measured in Mesen** on the [test](../../Tests/Gameplay/GameClock.cs.txt), in RealTime mode over 3 seconds: 180 logic steps in both regions, 150 video frames in PAL and 180 in NTSC as counted by the emulator, 1 or 2 steps per frame in PAL and never 0. A speed of `PerFrame(256)` moves 180.00 pixels in NTSC and 179.88 in PAL: no visible drift. After a frame whose work ends during the display of the next frame, `Wait` returns 2 steps and `LateFrames` counts 1.

**Cost** in PAL: `Wait` takes 0.25 ms more than `WaitForFrame`, in vertical blank; `PerFrame` 0.44 ms and `FramesFor` 1.07 ms, to compute once at load time rather than each frame. In a copy of Mushroom Quest whose main loop calls `GameClock.Wait`, the average frame goes from 4.82 to 4.97 ms, for 546 bytes of code and 24 bytes of variables. A game that does not use `GameClock` is unchanged.

## FrameCadence

A cadence spreads work over several game updates. It starts at phase zero and only advances when `Advance()` is called.

- `new FrameCadence(interval)` sets the length of the cycle in updates. With `1`, the work is due at every update. A zero or negative value disables the cadence.
- `bool IsDue(int phase = 0)` tells whether the requested phase is active. A positive or zero identifier is brought back to its position in the cycle. With an interval of two, even identifiers are due at the first update, odd ones at the next. A negative phase returns `false`. Several reads during the same update give the same result.
- `Advance()` moves to the next phase and goes back to zero at the end of the cycle. Call this method only once at the end of the update, after processing all the objects that share the cadence.
