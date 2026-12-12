using SuperNes;

// UniformActiveArea bench: 41 objects of 16 × 16 pixels in clusters, a window of 256 × 224 pixels.
// Each timed query is framed by marks written at $7F:2010 (odd before, even after); uniform.lua turns
// them into master cycles. The pair 1/2 is empty and gives the cost of the marks.
//   3/4    jump from X=616 to X=755 at Y=82          5/6    jump back from X=755 to X=616
//   7/8    horizontal steps of 1 to 4 pixels          9/10   diagonal scroll of 2 and 1 pixels
//   11/12  jump between windows that do not overlap
//   13/14  random checks: moves, removals, jumps, steps and windows of other sizes
//   17/18  jumps over a line of 256 objects that cross k objects per vertical edge, k at $7F:2012
// After each SetActiveArea, the marks + 1 (4, 6, ...) end the query and the next pair times the reading
// of the visible and exited IDs: 15/16 for every scenario, tagged by the scenario mark written at $7F:2011.
// Every query is then checked against a brute-force test of all objects, outside the timed spans.
// $7F:2000 = number of checked queries, $7F:2002 = number of failures, $7F:2004 = first failing query,
// $7F:2006 = its failure code. Mark 99 ends the run.
static class Game
{
    const int Count = 41, Lined = 256, Spacing = 3, Size = 16, Width = 256, Height = 224;
    static readonly int[] xs = new int[Lined], ys = new int[Lined];
    static readonly int[] on = new int[Lined];          // registered
    static readonly int[] was = new int[Lined];         // in the previous reported selection
    static readonly int[] seen = new int[Lined];        // stamp of the query that listed the ID
    static readonly int[] left = new int[Lined];        // stamp of the query that listed the ID as exited
    static UniformActiveArea area = new UniformActiveArea(Count, Size, Size);
    static int count = Count, queries, failures, stamp, sum;

    static void Mark(int id) => Bus.Write8(0x7f2010, id);

    static void Place(int id, int x, int y)
    {
        xs[id] = x;
        ys[id] = y;
        on[id] = 1;
        area.Set(id, x, y);
    }

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Bus.Write8(0x7f2012, 0);
        int id = 0;
        // X edges for both windows of the jump, on row 150. The window at X=616 holds left edges 601..871,
        // the window at X=755 holds 740..1010: 600 and 872 touch the first one, 739 and 1011 the second one.
        int[] edges = [600, 601, 739, 740, 871, 872, 1010, 1011];
        foreach (int x in edges) Place(id++, x, 150);
        // Y edges at X=800, inside both: tops 67..305 are visible at Y=82, 66 and 306 touch.
        int[] tops = [66, 67, 305, 306];
        foreach (int y in tops) Place(id++, 800, y);
        // Cluster crossed by the left edge of the window during the jump: mostly above or below the window.
        int[] ax = [620, 632, 645, 650, 668, 681, 690, 702, 715, 733];
        int[] ay = [10, 30, 330, 120, 350, 20, 390, 200, 40, 360];
        for (int i = 0; i < 10; i++) Place(id++, ax[i], ay[i]);
        // Cluster crossed by the right edge: three of them inside the window at the arrival.
        int[] bx = [880, 893, 905, 918, 930, 944, 957, 969, 982, 997];
        int[] by = [12, 340, 100, 28, 372, 180, 50, 320, 260, 5];
        for (int i = 0; i < 10; i++) Place(id++, bx[i], by[i]);
        // Further right, then a distant group for the jumps between windows that do not overlap.
        int[] cx = [1050, 1090, 1130, 1170, 1200];
        for (int i = 0; i < 5; i++) Place(id++, cx[i], 90 + 40 * i);
        int[] dx = [2010, 2100, 2190, 2240];
        for (int i = 0; i < 4; i++) Place(id++, dx[i], 610 + 50 * i);

        Mark(1); Mark(2);
        Query(0, 616, 82, Width, Height);
        for (int i = 0; i < 24; i++)
        {
            Query(3, 755, 82, Width, Height);
            Query(5, 616, 82, Width, Height);
        }
        // Steps of 1, 2, 3, 4 pixels to the right then back, over the same span as the jump.
        for (int pass = 0; pass < 3; pass++)
        {
            int x = 616, step = 0;
            while (x < 755) { x += 1 + (step++ & 3); if (x > 755) x = 755; Query(7, x, 82, Width, Height); }
            while (x > 616) { x -= 1 + (step++ & 3); if (x < 616) x = 616; Query(7, x, 82, Width, Height); }
        }
        // Diagonal: 2 pixels right and 1 down, then back.
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 1; i <= 70; i++) Query(9, 616 + 2 * i, 82 + i, Width, Height);
            for (int i = 69; i >= 0; i--) Query(9, 616 + 2 * i, 82 + i, Width, Height);
        }
        for (int i = 0; i < 24; i++)
        {
            Query(11, 2000, 600, Width, Height);
            Query(11, 616, 82, Width, Height);
        }
        Checks();
        Density();
        Bus.Write16(0x7f2000, queries);
        Bus.Write16(0x7f2002, failures);
        Bus.Write16(0x7f2008, sum);
        Mark(99);
        while (true) SnesConsole.WaitForFrame();
    }

    // Random windows and moves, every query checked: objects moved, removed or registered again between two
    // queries, objects placed exactly on an edge of the window, windows of other sizes and empty windows.
    static void Checks()
    {
        var rnd = new GameRandom(11);
        int x = 616, y = 82, width = Width, height = Height;
        for (int q = 0; q < 400; q++)
        {
            int moves = rnd.Next(4);
            for (int m = 0; m < moves; m++)
            {
                int id = rnd.Next(Count);
                int kind = rnd.Next(6);
                if (kind == 0) { on[id] = 0; area.Remove(id); }
                else if (kind == 1) Place(id, xs[id] + rnd.Next(-3, 4), ys[id] + rnd.Next(-3, 4));
                else if (kind == 2) Place(id, x - Size + rnd.Next(2), y + rnd.Next(height));        // left edge
                else if (kind == 3) Place(id, x + width - 1 + rnd.Next(2), y + rnd.Next(height));   // right edge
                else if (kind == 4) Place(id, x + rnd.Next(width), y + height - 1 + rnd.Next(2));   // bottom edge
                else Place(id, 500 + rnd.Next(700), rnd.Next(420));
            }
            int move = rnd.Next(10);
            if (move < 4) { x += rnd.Next(-4, 5); y += rnd.Next(-2, 3); }
            else if (move < 6) x += (rnd.Next(2) == 0 ? -1 : 1) * (100 + rnd.Next(80));
            else if (move < 7) y += (rnd.Next(2) == 0 ? -1 : 1) * (60 + rnd.Next(100));
            else if (move < 8) { x = 400 + rnd.Next(900); y = rnd.Next(300); }
            else if (move < 9) { width = Width - rnd.Next(2) * 64; height = Height - rnd.Next(2) * 32; }
            else { width = rnd.Next(8) == 0 ? 0 : Width; height = Height; }
            Query(13, x, y, width, height);
        }
    }

    // 256 objects every 3 pixels on a line, every other one inside the rows of the window: a jump of 3 × k pixels
    // makes each vertical edge of the window cross k objects. Mark 17, with k at $7F:2012.
    static void Density()
    {
        area = new UniformActiveArea(Lined, Size, Size);
        count = Lined;
        for (int id = 0; id < Lined; id++) was[id] = 0;
        for (int id = 0; id < Lined; id++) Place(id, Spacing * id, (id & 1) != 0 ? 100 : 400);
        int[] steps = [1, 2, 3, 4, 6, 8, 12, 16, 24, 32, 48, 64, 80];
        Query(0, 100, 82, Width, Height);
        foreach (int k in steps)
        {
            Bus.Write8(0x7f2012, k);
            for (int i = 0; i < 8; i++)
            {
                Query(17, 100 + Spacing * k, 82, Width, Height);
                Query(17, 100, 82, Width, Height);
            }
        }
        Bus.Write8(0x7f2012, 0);
    }

    static void Query(int scenario, int x, int y, int width, int height)
    {
        Bus.Write8(0x7f2011, scenario);
        Mark(scenario);
        area.SetActiveArea(x, y, width, height);
        Mark(scenario + 1);
        Mark(15);
        Read();
        Mark(16);
        Check(x, y, width, height);
    }

    // What a game reads after a query: every visible ID, then every exited one.
    static void Read()
    {
        for (int i = 0; i < area.ActiveCount; i++) sum += area.GetActiveId(i);
        for (int i = 0; i < area.ExitedCount; i++) sum -= area.GetExitedId(i);
    }

    static void Fail(int code)
    {
        if (failures == 0)
        {
            Bus.Write16(0x7f2004, queries);
            Bus.Write16(0x7f2006, code);
        }
        failures++;
    }

    // Compares the selection with a test of every object, and the exits with the previous selection.
    static void Check(int x, int y, int width, int height)
    {
        queries++;
        stamp++;
        int expected = 0;
        for (int i = 0; i < area.ActiveCount; i++)
        {
            int id = area.GetActiveId(i);
            if (id < 0 || id >= count) { Fail(1); return; }
            if (seen[id] == stamp) Fail(2);
            seen[id] = stamp;
        }
        for (int i = 0; i < area.ExitedCount; i++)
        {
            int id = area.GetExitedId(i);
            if (id < 0 || id >= count) { Fail(3); return; }
            if (left[id] == stamp) Fail(4);
            left[id] = stamp;
        }
        for (int id = 0; id < count; id++)
        {
            bool visible = on[id] != 0 && width > 0 && height > 0 && xs[id] + Size > x && xs[id] < x + width &&
                ys[id] + Size > y && ys[id] < y + height;
            if (visible) expected++;
            if (visible != (seen[id] == stamp)) Fail(5);
            if ((was[id] != 0 && !visible) != (left[id] == stamp)) Fail(6);
            was[id] = visible ? 1 : 0;
        }
        if (expected != area.ActiveCount) Fail(7);
    }
}
