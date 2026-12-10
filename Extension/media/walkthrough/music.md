# Add music to your game

Click **Create a music** and give it a name, such as `Theme`. The music opens in **StudioSNES**.

1. Click in the grid to place notes. Each track has its own instrument.
2. Click **▶ Play** to listen. The studio plays the music as the console will.
3. Click **Export to the game**. The music and its instruments go into the `Music` folder of your game.

Then, in `Game.cs`, start the sound and the music before the game loop, and keep the music going in the loop:

```csharp
Audio.Initialize();
Music.Play("Music/Theme.mid", true);

while (true)
{
    SnesConsole.WaitForFrame();
    Music.Update();
    // ...
}
```

Click **▷** to hear it in your game. Your musics are listed in the **SnesCS** panel: click one to edit it.
