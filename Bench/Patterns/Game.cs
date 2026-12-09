using SuperNes;

// Common shapes of game code. Each pattern runs once between two markers:
// Bench/patterns.lua prints the CPU cycles of each one. Keep the patterns and
// their order stable, or the comparison with Bench/baseline.json loses its meaning.
static class Bench
{
    static byte[] bytes;
    static ushort[] positions, speeds;
    static int[] values;
    static Enemy[] enemies;
    static Shape[] shapes;
    static int result;

    static void Mark(int n) => Bus.Write8(0x7f0000, n);

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Setup();
        Mark(1); Mark(2); // The difference gives the cost of one marker.
        IntLoop(); Mark(3);
        ByteArray(); Mark(4);
        UshortArray(); Mark(5);
        ObjectFields(); Mark(6);
        StaticCalls(); Mark(7);
        VirtualCalls(); Mark(8);
        MultiplyDivide(); Mark(9);
        Comparisons(); Mark(10);
        Sprites(); Mark(11);
        Mark(99);
        while (true) SnesConsole.WaitForFrame();
    }

    static void Setup()
    {
        bytes = new byte[256];
        positions = new ushort[64];
        speeds = new ushort[64];
        values = new int[128];
        enemies = new Enemy[32];
        shapes = new Shape[32];
        for (int i = 0; i < 64; i++) speeds[i] = (ushort)(i * 3 + 1);
        for (int i = 0; i < 128; i++) values[i] = (i * 37) & 127;
        for (int i = 0; i < 32; i++)
        {
            var enemy = new Enemy();
            enemy.X = i * 7;
            enemy.Y = i * 5;
            enemy.VX = 3;
            enemy.VY = -2;
            enemies[i] = enemy;
            if ((i & 1) == 0) shapes[i] = new Square();
            else shapes[i] = new Circle();
        }
    }

    // 500 additions on int locals.
    static void IntLoop()
    {
        int sum = 0;
        for (int i = 0; i < 500; i++) sum += i;
        result = sum;
    }

    // 256 byte reads and writes, truncated to 8 bits.
    static void ByteArray()
    {
        for (int i = 0; i < 256; i++) bytes[i] = (byte)(bytes[i] + 3);
    }

    // 64 positions moved by their speed, truncated to 16 bits.
    static void UshortArray()
    {
        for (int i = 0; i < 64; i++) positions[i] = (ushort)(positions[i] + speeds[i]);
    }

    // 32 objects moved, bouncing on the screen edges.
    static void ObjectFields()
    {
        for (int i = 0; i < 32; i++)
        {
            Enemy enemy = enemies[i];
            enemy.X += enemy.VX;
            if (enemy.X < 0 || enemy.X > 240) enemy.VX = -enemy.VX;
            enemy.Y += enemy.VY;
            if (enemy.Y < 0 || enemy.Y > 208) enemy.VY = -enemy.VY;
        }
    }

    // 200 calls of a static method with three parameters.
    static void StaticCalls()
    {
        int total = 0;
        for (int i = 0; i < 200; i++) total += Clamp(i, 10, 150);
        result = total;
    }

    static int Clamp(int value, int low, int high)
    {
        if (value < low) return low;
        if (value > high) return high;
        return value;
    }

    // 32 virtual calls on two derived classes.
    static void VirtualCalls()
    {
        for (int i = 0; i < 32; i++) shapes[i].Update();
    }

    // 100 multiplications, divisions and remainders by constants other than 8 or 16.
    static void MultiplyDivide()
    {
        int total = 0;
        for (int i = 0; i < 100; i++) total += i * 13 / 7 + i % 5;
        result = total;
    }

    // 128 values compared with a range.
    static void Comparisons()
    {
        int count = 0;
        for (int i = 0; i < 128; i++)
            if (values[i] >= 20 && values[i] < 80) count++;
        result = count;
    }

    // 32 sprites written through the SDK.
    static void Sprites()
    {
        for (int i = 0; i < 32; i++) Ppu.SetSprite(i, i * 8, 100, 0, 0, 2, false, false, false);
    }
}

class Enemy
{
    public int X, Y, VX, VY;
}

class Shape
{
    public int Steps;
    public virtual void Update() => Steps++;
}

class Square : Shape
{
    public override void Update() => Steps += 2;
}

class Circle : Shape
{
    public override void Update() => Steps += 3;
}
