// SPDX-License-Identifier: MPL-2.0
using SuperNes;

sealed class Player
{
    private readonly int slot;
    private int x;
    private int y;
    private const int Speed = 2;

    public Player(int slot, int x, int y)
    {
        this.slot = slot;
        this.x = x;
        this.y = y;
    }

    public void Update(int pad)
    {
        if ((pad & Button.Left) != 0) x -= Speed;
        if ((pad & Button.Right) != 0) x += Speed;
        if ((pad & Button.Up) != 0) y -= Speed;
        if ((pad & Button.Down) != 0) y += Speed;
        if (x < 0) x = 0;
        if (x > 224) x = 224;
        if (y < 0) y = 0;
        if (y > 192) y = 192;
        Graphics.DrawSprite(slot, x, y);
    }
}
