using SuperNes;

// UniformActiveArea grid mode, test and bench. Built with GRID defined, the areas use grid mode; without it, the
// same scenes use exact areas and the game rounds the positions itself, as a game had to before grid mode.
// Fixed objects: 41 objects of 16 x 16 pixels on a grid of 16 pixels, a window of 256 x 224 pixels.
// Walkers: 12 objects of 16 x 16 pixels that walk and bob, registered by columns of 32 pixels and rows of 16: the
// envelope of one is 47 x 31 pixels from the corner of its cell. Their window is the screen widened by a margin of
// 16 pixels on each side.
// Each timed query is framed by marks written at $7F:2010 (odd before, even after); uniform.lua turns them into
// master cycles. The pair 1/2 is empty and gives the cost of the marks. 15/16 time the reading of the visible
// and exited IDs after each query, tagged by the scenario mark at $7F:2011.
//   21/22  fixed objects, horizontal steps of 1 to 4 pixels     23/24  vertical steps of 1 to 4 pixels
//   25/26  diagonal scroll of 2 and 1 pixels                    27/28  window edges on and next to the grid lines
//   29/30  jumps with overlap                                   31/32  jumps between disjoint windows
//   33/34  camera still: an object removed, added again, moved to another cell, and no change
//   41/42  walkers, horizontal steps while they walk            43/44  diagonal scroll while they walk
//   45/46  jumps with overlap while they walk                   47/48  jumps between disjoint windows
//   49/50  camera still while they walk, some of them to another column, one removed then added again
// Columns: the same walkers in a second area, registered by columns of 32 pixels and their exact height: the
// envelope is 47 x 16 pixels, and a bob moves the object. Same window as the walkers.
//   51/52  horizontal steps of 1 to 4 pixels while they walk    53/54  diagonal scroll while they walk
//   55/56  camera still while they walk
// Every query is then checked, outside the timed spans, against a test of every envelope (visible and exited
// IDs, no duplicates) and, built with GRID, against an exact area given the rounded positions.
// $7F:2000 = number of checked queries, $7F:2002 = number of failures, $7F:2004 = first failing query,
// $7F:2006 = its failure code. Mark 99 ends the run.
static class Game
{
    const int Fixed = 41, WalkerCount = 12, Size = 16, Width = 256, Height = 224;
    const int Column = 32, Row = 16, Margin = 16;
    const int EnvelopeWidth = Column + Size - 1, EnvelopeHeight = Row + Size - 1;
#if GRID
    static readonly UniformActiveArea coins = new UniformActiveArea(Fixed, Size, Size, Size, Size);
    static readonly UniformActiveArea walkers = new UniformActiveArea(WalkerCount, EnvelopeWidth, EnvelopeHeight, Column, Row);
    // The exact computation over the same rectangles.
    static readonly UniformActiveArea exactCoins = new UniformActiveArea(Fixed, Size, Size);
    static readonly UniformActiveArea exactWalkers = new UniformActiveArea(WalkerCount, EnvelopeWidth, EnvelopeHeight);
    static readonly UniformActiveArea columns = new UniformActiveArea(WalkerCount, EnvelopeWidth, Size, Column, 1);
    static readonly UniformActiveArea exactColumns = new UniformActiveArea(WalkerCount, EnvelopeWidth, Size);
#else
    static readonly UniformActiveArea columns = new UniformActiveArea(WalkerCount, EnvelopeWidth, Size);
    static readonly UniformActiveArea coins = new UniformActiveArea(Fixed, Size, Size);
    static readonly UniformActiveArea walkers = new UniformActiveArea(WalkerCount, EnvelopeWidth, EnvelopeHeight);
#endif
    // Corners of the rectangles each area tests: coins on the grid, walkers rounded to their cell.
    static readonly int[] coinX = new int[Fixed], coinY = new int[Fixed], coinOn = new int[Fixed], coinWas = new int[Fixed];
    static readonly int[] cellX = new int[WalkerCount], cellY = new int[WalkerCount], walkerOn = new int[WalkerCount], walkerWas = new int[WalkerCount];
    static readonly int[] walkerY = new int[WalkerCount], columnWas = new int[WalkerCount];
    static readonly int[] seen = new int[Fixed], left = new int[Fixed];
    static int queries, failures, stamp, sum, time;

    static void Mark(int id) => Bus.Write8(0x7f2010, id);

    static void PlaceCoin(int id, int x, int y)
    {
        coinX[id] = x;
        coinY[id] = y;
        coinOn[id] = 1;
        coins.Set(id, x, y);
#if GRID
        exactCoins.Set(id, x, y);
#endif
    }

    static void RemoveCoin(int id)
    {
        coinOn[id] = 0;
        coins.Remove(id);
#if GRID
        exactCoins.Remove(id);
#endif
    }

    // Walker i paces 96 pixels from its start and bobs by up to 7 pixels inside its row of 16.
    static void Walk()
    {
        time++;
        for (int i = 0; i < WalkerCount; i++)
        {
            if (walkerOn[i] == 0) continue;
            int t = (time + 13 * i) % 192;
            int x = 520 + 70 * i + (t < 96 ? t : 191 - t);
            int y = 64 + 48 * (i % 6) + ((time + i) >> 2 & 7);
            cellX[i] = x & -Column;
            cellY[i] = y & -Row;
            walkerY[i] = y;
#if GRID
            walkers.Set(i, x, y);
            exactWalkers.Set(i, cellX[i], cellY[i]);
            columns.Set(i, x, y);
            exactColumns.Set(i, cellX[i], y);
#else
            walkers.Set(i, cellX[i], cellY[i]);
            columns.Set(i, cellX[i], y);
#endif
        }
    }

    static void Main()
    {
        SnesConsole.InitializeBlank();
        Bus.Write8(0x7f2012, 0);
        Bus.Write16(0x7f2004, 0);
        Bus.Write16(0x7f2006, 0);
        for (int i = 0; i < Fixed; i++) PlaceCoin(i, 560 + 16 * (i * 7 % 34), 16 * (i * 11 % 29));
        for (int i = 0; i < WalkerCount; i++) walkerOn[i] = 1;
        Walk();

        Mark(1); Mark(2);
        Coins(0, 600, 100);
        // Steps of 1, 2, 3, 4 pixels, then back.
        int step = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            int x = 600;
            while (x < 900) { x += 1 + (step++ & 3); Coins(21, x, 100); }
            while (x > 600) { x -= 1 + (step++ & 3); Coins(21, x, 100); }
            int y = 40;
            while (y < 400) { y += 1 + (step++ & 3); Coins(23, 700, y); }
            while (y > 40) { y -= 1 + (step++ & 3); Coins(23, 700, y); }
        }
        for (int i = 1; i <= 100; i++) Coins(25, 600 + 2 * i, 40 + i);
        for (int i = 99; i >= 0; i--) Coins(25, 600 + 2 * i, 40 + i);
        // Window edges one pixel before, on and after the grid lines, on both axes.
        for (int j = 0; j < 60; j++) Coins(27, 640 + 16 * (j / 3) + j % 3 - 1, 96 + 16 * (j / 3) + (j + 1) % 3 - 1);
        for (int i = 0; i < 20; i++) { Coins(29, 616, 82); Coins(29, 755, 120); }
        for (int i = 0; i < 20; i++) { Coins(31, 600, 100); Coins(31, 1400, 500); }
        // Camera still: an active coin removed then added again, moved out and back, then nothing.
        Coins(0, 700, 150);
        for (int id = 0; id < Fixed; id++)
        {
            if (!Visible(coinX[id], coinY[id], Size, Size, 700, 150, Width, Height)) continue;
            int x = coinX[id], y = coinY[id];
            RemoveCoin(id); Coins(33, 700, 150);
            PlaceCoin(id, x, y); Coins(33, 700, 150);
            PlaceCoin(id, x + 512, y); Coins(33, 700, 150);
            PlaceCoin(id, x, y); Coins(33, 700, 150);
            Coins(33, 700, 150);
        }

        Walkers(0, 500, 40);
        for (int pass = 0; pass < 2; pass++)
        {
            int x = 500;
            while (x < 900) { Walk(); x += 1 + (step++ & 3); Walkers(41, x, 40); }
            while (x > 500) { Walk(); x -= 1 + (step++ & 3); Walkers(41, x, 40); }
        }
        for (int i = 1; i <= 100; i++) { Walk(); Walkers(43, 500 + 2 * i, i); }
        for (int i = 99; i >= 0; i--) { Walk(); Walkers(43, 500 + 2 * i, i); }
        for (int i = 0; i < 20; i++) { Walk(); Walkers(45, 560, 40); Walk(); Walkers(45, 700, 90); }
        for (int i = 0; i < 20; i++) { Walk(); Walkers(47, 500, 40); Walk(); Walkers(47, 1500, 600); }
        for (int i = 0; i < 300; i++)
        {
            if (i == 100) { walkerOn[3] = 0; walkers.Remove(3); columns.Remove(3); }
            if (i == 160) walkerOn[3] = 1;
#if GRID
            if (i == 100) { exactWalkers.Remove(3); exactColumns.Remove(3); }
#endif
            Walk();
            Walkers(49, 700, 60);
        }

        Columns(0, 500, 40);
        for (int pass = 0; pass < 2; pass++)
        {
            int x = 500;
            while (x < 900) { Walk(); x += 1 + (step++ & 3); Columns(51, x, 40); }
            while (x > 500) { Walk(); x -= 1 + (step++ & 3); Columns(51, x, 40); }
        }
        for (int i = 1; i <= 100; i++) { Walk(); Columns(53, 500 + 2 * i, i); }
        for (int i = 99; i >= 0; i--) { Walk(); Columns(53, 500 + 2 * i, i); }
        for (int i = 0; i < 300; i++) { Walk(); Columns(55, 700, 60); }

        Bus.Write16(0x7f2000, queries);
        Bus.Write16(0x7f2002, failures);
        Bus.Write16(0x7f2008, sum);
        Mark(99);
        while (true) SnesConsole.WaitForFrame();
    }

    static void Coins(int scenario, int x, int y)
    {
        Bus.Write8(0x7f2011, scenario);
        Mark(scenario);
        coins.SetActiveArea(x, y, Width, Height);
        Mark(scenario + 1);
        Mark(15);
        Read(coins);
        Mark(16);
#if GRID
        exactCoins.SetActiveArea(x, y, Width, Height);
        Same(coins, exactCoins);
#endif
        Check(coins, Fixed, coinX, coinY, coinOn, coinWas, Size, Size, x, y, Width, Height);
    }

    static void Walkers(int scenario, int x, int y)
    {
        Bus.Write8(0x7f2011, scenario);
        Mark(scenario);
        walkers.SetActiveArea(x - Margin, y - Margin, Width + 2 * Margin, Height + 2 * Margin);
        Mark(scenario + 1);
        Mark(15);
        Read(walkers);
        Mark(16);
#if GRID
        exactWalkers.SetActiveArea(x - Margin, y - Margin, Width + 2 * Margin, Height + 2 * Margin);
        Same(walkers, exactWalkers);
#endif
        Check(walkers, WalkerCount, cellX, cellY, walkerOn, walkerWas, EnvelopeWidth, EnvelopeHeight,
            x - Margin, y - Margin, Width + 2 * Margin, Height + 2 * Margin);
    }

    static void Columns(int scenario, int x, int y)
    {
        Bus.Write8(0x7f2011, scenario);
        Mark(scenario);
        columns.SetActiveArea(x - Margin, y - Margin, Width + 2 * Margin, Height + 2 * Margin);
        Mark(scenario + 1);
        Mark(15);
        Read(columns);
        Mark(16);
#if GRID
        exactColumns.SetActiveArea(x - Margin, y - Margin, Width + 2 * Margin, Height + 2 * Margin);
        Same(columns, exactColumns);
#endif
        Check(columns, WalkerCount, cellX, walkerY, walkerOn, columnWas, EnvelopeWidth, Size,
            x - Margin, y - Margin, Width + 2 * Margin, Height + 2 * Margin);
    }

    // What a game reads after a query: every visible ID, then every exited one.
    static void Read(UniformActiveArea area)
    {
        for (int i = 0; i < area.ActiveCount; i++) sum += area.GetActiveId(i);
        for (int i = 0; i < area.ExitedCount; i++) sum -= area.GetExitedId(i);
    }

    // An object that only touches an edge of the window is outside.
    static bool Visible(int ox, int oy, int ow, int oh, int x, int y, int width, int height) =>
        ox + ow > x && ox < x + width && oy + oh > y && oy < y + height;

    static void Fail(int code)
    {
        if (failures == 0)
        {
            Bus.Write16(0x7f2004, queries);
            Bus.Write16(0x7f2006, code);
        }
        failures++;
    }

#if GRID
    // The same active and exited IDs as the exact area, in any order.
    static void Same(UniformActiveArea area, UniformActiveArea exact)
    {
        if (area.ActiveCount != exact.ActiveCount) Fail(10);
        if (area.ExitedCount != exact.ExitedCount) Fail(11);
        stamp++;
        for (int i = 0; i < exact.ActiveCount; i++) seen[exact.GetActiveId(i)] = stamp;
        for (int i = 0; i < exact.ExitedCount; i++) left[exact.GetExitedId(i)] = stamp;
        for (int i = 0; i < area.ActiveCount; i++) if (seen[area.GetActiveId(i)] != stamp) Fail(12);
        for (int i = 0; i < area.ExitedCount; i++) if (left[area.GetExitedId(i)] != stamp) Fail(13);
    }
#endif

    // Compares the selection with a test of every rectangle, and the exits with the previous selection.
    static void Check(UniformActiveArea area, int count, int[] xs, int[] ys, int[] on, int[] was, int ow, int oh,
        int x, int y, int width, int height)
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
            bool visible = on[id] != 0 && Visible(xs[id], ys[id], ow, oh, x, y, width, height);
            if (visible) expected++;
            if (visible != (seen[id] == stamp)) Fail(5);
            if ((was[id] != 0 && !visible) != (left[id] == stamp)) Fail(6);
            was[id] = visible ? 1 : 0;
        }
        if (expected != area.ActiveCount) Fail(7);
    }
}
