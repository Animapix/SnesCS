# SnesGame

In this folder, run `dotnet build`, then open `bin/Debug/net10.0/SnesGame.sfc` in the Super NES emulator of your choice. The D-pad moves the first mushroom. Hold **B** to move the second one.

| File | What you can change |
| --- | --- |
| [Game.cs](Game.cs) | The game start-up and the loop that reads the controller every frame. |
| [Player.cs](Player.cs) | The speed of the mushrooms and the limits of their movement. |
| [Resources/mushroom.png](Resources/mushroom.png) | The mushroom drawing. To replace it, keep its name, its 32 × 32 pixel size, a transparent background and up to 15 opaque colors. |

**First exercise.** In `Player.cs`, change `Speed` from `2` to `4`. Save, run `dotnet build` again and reopen the ROM in your emulator to try the movement.
