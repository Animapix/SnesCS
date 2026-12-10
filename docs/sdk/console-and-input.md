# Console and input

[SDK reference](../SDK.md) · Start, frame loop, controllers, mouse and multitap.

## SnesConsole

- `void Initialize()` — Call once at startup. Initializes video, sprite memory and automatic controller reading, then turns the display on.
- `void InitializeBlank()` prepares video, sprites and controllers while keeping the screen off.
- `void WaitForFrame()` — Waits for the next vertical blanking interval (VBlank) and the end of the controller reading, then transfers the sprite copy to OAM by DMA. Call this method once per loop iteration.
- `int ReadController(int port)` — Returns the mask of the buttons currently held. Port 0 for the first controller, 1 for the second. Any other number stops the ROM.
- `void SetSpritePosition(int slot, int x, int y)` — Places a sprite of the game sheet in a slot from 0 to 127. This legacy routine forces tile 4 and flips odd slots horizontally. For a PNG loaded with LoadSprite, use Graphics.DrawSprite.

### Budget of a PAL frame

At 50 frames per second, the loop has about 20 ms between two vertical blanks. Calling `WaitForFrame()` once per iteration keeps the game in sync with the video. If the loop arrives after the next vertical blank, the console may show the same image twice. To keep the same durations in PAL and NTSC, or to catch up a missed frame, see [GameClock](timing.md#gameclock).

Load graphics while the screen is still black at startup. To animate a sprite already loaded with `Graphics.LoadSheet`, change its frame number with `SpriteImage.Draw`. The sheet stays in VRAM. During play, keep the start of VBlank for the operations that access VRAM, such as `Tilemap.SetTile`, or prepare tile and palette copies at any time with the [transfer queue](video.md#transfer-queue). Movement logic and terrain reads from ROM can continue while the picture is drawn.

`ActiveArea` limits updates to the objects that intersect a window. Register the fixed objects once and call `Set` when a moving rectangle changes. To estimate the remaining margin, measure the duration of the busiest iteration, including music events and scenery changes that can fall on the same frame.

## Controller

Each instance matches a port and remembers two successive readings to tell a held button from a new press.

- `Controller(int port = 0)` selects the first controller by default. Port 1 is the second controller. With a [multitap](#multitap), ports 2 to 4 are players 3 to 5.
- `void Read()` takes a new sample. Call this method once per frame, after `SnesConsole.WaitForFrame()`.
- `bool IsButtonDown(int button)` is true as long as the button is held.
- `bool IsButtonPressed(int button)` is true on the first reading where the button is held after being released. Buttons start released. Several calls between two readings give the same result.
- `bool IsButtonRepeated(int button, int delay = 15, int interval = 4)` is true on the first press, then after `delay` more readings, and then every `interval` readings as long as the button stays held. With the default values, counting the first press as frame 0, the positive answers come at frames 0, 15, 19, 23… Releasing then pressing starts a new sequence at once.
- Pass a single `Button` constant and two strictly positive durations. An empty, combined or invalid mask, or a duration below 1, returns `false`. Each button of each controller has its own press time. Queries are independent and can use different delays. A skipped query does not shift the sequence.
- `Read()` samples the port once. The three query methods use this sample. If the ROM uses repetition, each controller allocates its tracking array (56 bytes) on its first sampled press and reuses it afterwards. Each `Controller` instance has one extra 4-byte reference field. In a ROM that only uses the plain readings, the compiler keeps the sampling routine alone.

## InputActions

A table maps actions defined by the game to a `Controller` instance. Give each action an integer identifier between 0 and `count - 1`. A C# constant can name this identifier. Call `controller.Read()` once per frame before the queries, even if several tables share the controller.

| Method | Behavior |
|---|---|
| `InputActions(Controller controller, int count)` | Creates a fixed-size table. All actions start unbound. A zero or negative size creates an empty table. |
| `bool Bind(int action, int button)` | Binds a button to the action. The value 0 removes the binding. Returns `false` for an out-of-range identifier or an invalid button mask, and then keeps the previous binding. |
| `bool IsDown(int action)` | Tells whether the bound button is held. |
| `bool IsPressed(int action)` | Tells whether the bound button has just been pressed. Several queries give the same result until the next `Read()`. |
| `bool IsRepeated(int action, int delay = 15, int interval = 4)` | Applies the delays of [Controller](#controller) to the bound button. |

The three queries return `false` for an unbound or out-of-range action. A binding takes effect at once and uses the history of the physical button. Binding an action to a button already held for several frames therefore gives `IsDown == true` and `IsPressed == false`. Repetition also keeps the time of the physical press.

Several actions can share the same button. To require two buttons at the same time, query both actions with `&&`. Two controllers can use different bindings.

The table allocates **12 fixed bytes and 2 bytes per action** on the WRAM heap when it is constructed, in addition to the controller. Rebindings and queries reuse this memory. Each query reads the action's entry directly and reuses the controller sample.

In a Standard PAL ROM, in Mesen, a conditional test on a constant action cost 272 master clock cycles more than the same test on the physical button (about 0.013 ms for `IsPressed` and `IsDown`). The compiler reads the binding in WRAM at each call, even if the code uses a constant for the identifier. For `IsRepeated`, the measured overhead on the first press is 694 cycles (about 0.033 ms). These measurements concern a bound action, a held button and a branch taken in the C# code.

## SnesMouse

`new SnesMouse(int port = 0)` selects physical port 0 or 1. Call `Read()` once per frame, right after `SnesConsole.WaitForFrame()`, before any serial read or `Input.Latch()` pulse. The SDK uses the header read automatically and continues reading the 16 movement bits on the same port.

- `IsConnected` tells whether the last sample carries the mouse signature. An invalid port or a sample without the signature gives zero movement and released buttons.
- `DeltaX` and `DeltaY` are relative movements from −127 to 127. Positive values go right and down.
- `LeftDown` and `RightDown` follow the held buttons. `LeftPressed` and `RightPressed` report a new press in the last sample.

In Mesen, select **SNES Mouse** on port 1 to test SDK port 0, or on port 2 to test SDK port 1. The PC mouse provides the movement and the clicks. The properties can be read several times between two calls to `Read()` and return the same sample.

## Multitap

A multitap in port 2 brings the game to five players. `Controller` ports 1 to 4 then read players 2 to 5; port 0 stays player 1.

```csharp
var players = new Controller[5];
for (int p = 0; p < 5; p++) players[p] = new Controller(p);
SnesConsole.WaitForFrame();
int count = Multitap.Detect() ? 5 : 2;
while (true)
{
    SnesConsole.WaitForFrame();
    Multitap.Read();                    // players 4 and 5
    for (int p = 0; p < count; p++) players[p].Read();
}
```

| Call | Role |
|---|---|
| `bool Detect()` | Looks for a multitap in port 2 and remembers the answer. Call it after `WaitForFrame`, at load time and on a "press Start" screen where a player may plug the device. |
| `bool IsConnected` | Answer of the last `Detect`. |
| `void Read()` | Reads players 4 and 5 through the serial port, once per frame after `WaitForFrame` and before the `Controller.Read` calls. Does nothing without a multitap. |

Players 2 and 3 come from the automatic reading of the console: with bit 7 of WRIO ($4201) high, the two data lines of port 2 carry sockets A and B (JOY2 and JOY4). `Read` lowers that bit, reads sockets C and D on the two data lines of $4017, then raises it again for the next automatic reading. `Detect` holds the latch and reads data line 2: it stays high on a multitap and low on a controller. Without a multitap, ports 2 to 4 read no button, and port 1 is a controller plugged directly into port 2.

The compiler keeps the usual two-port reading in games that never call `Multitap.Detect`: their code and their time do not change. In a game that uses the multitap, measured in Mesen PAL: `Detect` 0.69 ms, `Read` 0.27 ms per frame (the serial reading is a 65816 routine of 40 bytes), `Controller.Read` 0.12 ms for player 1 and 0.14 ms for player 4.

The [test](../../Tests/Gameplay/Multitap.cs.txt) runs Mesen with its multitap in port 2, then with a plain controller. Mesen's Lua scripts cannot press the buttons of its multitap sockets, so the test script answers the reads of port 2 itself, following the documented wiring, and checks that each player lands on the right `Controller`. `Detect` is checked on Mesen's own devices. A test on a real multitap remains to be done (see [hardware coverage](../HARDWARE-COVERAGE.md)).

## Button

The following constants can be combined with `|`. To test a held button, use `(pad & Button.A) != 0`. To detect the first press, also test `(previousPad & Button.A) == 0`, then keep `previousPad = pad` for the next frame.

| Button | Hexadecimal mask |
|---|---|
| `Button.R` | `0x0010` |
| `Button.L` | `0x0020` |
| `Button.X` | `0x0040` |
| `Button.A` | `0x0080` |
| `Button.Start` | `0x1000` |
| `Button.Select` | `0x2000` |
| `Button.Y` | `0x4000` |
| `Button.Right` | `0x0100` |
| `Button.Left` | `0x0200` |
| `Button.Down` | `0x0400` |
| `Button.Up` | `0x0800` |
| `Button.B` | `0x8000` |

## Input

- `int ReadAutoJoypad(int index)` — Reads one of the four 16-bit results of the automatic reading (index 0 to 3). Call this method after WaitForFrame. The number of usable players depends on the connected devices.
- `void Latch()` — Sends a pulse on the command register to latch the state of the devices before serial reads.
- `int ReadLines(int port)` — Reads the two data bits of port 0 or 1. Each read advances the device. Keep both bits if your protocol uses them.
- `int ReadSerial(int port, int bitCount)` — Performs bitCount reads on the first line of the port, shifting the result to the left. For a manual read, start with Latch. The result fits in a 32-bit int.
- `int DecodeMouseMotion(int dataByte)` — Decodes a mouse movement byte in sign-and-magnitude format. Bit 7 gives the direction and the seven other bits the distance. Returns a movement from −127 to 127.
