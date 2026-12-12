// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Tracks objects of one size intersecting a scrolling window, like ActiveArea, for less work:
/// one sorted list per axis instead of two, moves that cost little when an object moves little, and a jump to
/// another window that only reads the objects of the narrower band. Object IDs are independent of their source
/// and of hardware sprite slots. In grid mode, positions are rounded down to a grid of cells, and a query
/// returns at once while the edges of the window stay in the same cells.</summary>
public sealed class UniformActiveArea
{
    // Objects share their size, so the order of the left edges is also the order of the right edges, and the
    // same holds for the top and bottom edges. The window is a range of top-left corners: [minX, maxX] × [minY, maxY].
    // Cursors split each sorted list: xLow objects have a left edge below minX, xHigh at most maxX.
    // The compiler replaces Set, Remove and SetActiveArea with 65816 code that reads these fields by name
    // (Compiler/Translation/SdkFastPaths/Translator.UniformActiveArea.cs).
    // Each ID has a record of 8 ints in objects. Links hold ID + 1, so zero ends the list of moved IDs.
    const int Left = 0, Top = 1, XIndex = 2, YIndex = 3, Slot = 4, Dirty = 5, Listed = 6, Registered = 7, Stride = 8;
    readonly int capacity, objectWidth, objectHeight;
    readonly int[] objects, xs, ys, active, exited;
    int total, count, exitCount, dirty;
    int minX, maxX, minY, maxY;
    int xLow, xHigh, yLow, yHigh;
    // Arguments of the latest valid query.
    int lastX, lastY, lastWidth, lastHeight;
    bool valid;
    // Grid mode: the masks round positions down to a cell. After a query, the window can take any corner in
    // [zoneMinX, zoneMaxX] × [zoneMinY, zoneMaxY] without any edge leaving its cell: no edge crosses an object, so
    // the same objects stay active.
    readonly bool grid;
    readonly int cellMaskX, cellMaskY;
    int zoneMinX, zoneMaxX, zoneMinY, zoneMaxY;

    /// <param name="capacity">Number of available object IDs, starting at zero, up to 1024.
    /// Each ID takes 48 bytes of RAM.</param>
    /// <param name="width">Width of every object in pixels, from 1.</param>
    /// <param name="height">Height of every object in pixels, from 1.</param>
    public UniformActiveArea(int capacity, int width, int height)
    {
        this.capacity = capacity;
        objectWidth = width < 1 ? 1 : width;
        objectHeight = height < 1 ? 1 : height;
        objects = new int[capacity * Stride];
        xs = new int[capacity];
        ys = new int[capacity];
        active = new int[capacity];
        exited = new int[capacity];
    }

    /// <summary>Grid mode. Set rounds each position down to a multiple of the cell size, and the object covers
    /// width × height pixels from there. For objects fixed on a grid, give their size and the grid step. For an
    /// object that moves inside its cell, such as an enemy that walks in a column, give an envelope that covers it
    /// anywhere in the cell: cell size + object size - 1. Its Set calls then change nothing until it changes cell.
    /// While the edges of the window stay in the same cells and nothing changed, SetActiveArea returns at once.</summary>
    /// <param name="capacity">Number of available object IDs, starting at zero, up to 1024.
    /// Each ID takes 48 bytes of RAM.</param>
    /// <param name="width">Width of every object or envelope in pixels, from 1.</param>
    /// <param name="height">Height of every object or envelope in pixels, from 1.</param>
    /// <param name="cellWidth">Width of a cell in pixels: a power of two from 1 to 16384. Other values are
    /// rounded down to one.</param>
    /// <param name="cellHeight">Height of a cell in pixels, like cellWidth.</param>
    public UniformActiveArea(int capacity, int width, int height, int cellWidth, int cellHeight) : this(capacity, width, height)
    {
        grid = true;
        cellMaskX = -Cell(cellWidth);
        cellMaskY = -Cell(cellHeight);
    }

    // The largest power of two from 1 to 16384 that is at most size.
    static int Cell(int size)
    {
        int cell = 1;
        while (cell < 16384 && cell * 2 <= size) cell *= 2;
        return cell;
    }

    /// <summary>Registers or moves an object. Changes appear in the next query.</summary>
    /// <param name="id">Stable ID in the range reserved at construction.</param>
    /// <param name="x">Left edge in world pixels. In grid mode, any position in the cell.</param>
    /// <param name="y">Top edge in world pixels. In grid mode, any position in the cell.</param>
    public void Set(int id, int x, int y)
    {
        if (id < 0 || id >= capacity) return;
        if (grid)
        {
            x &= cellMaskX;
            y &= cellMaskY;
        }
        int r = id * Stride;
        if (objects[r + Registered] != 0 && objects[r + Left] == x && objects[r + Top] == y) return;
        bool listed = objects[r + Listed] != 0;
        if (valid)
        {
            // Keep the cursors on the boundaries of the latest window. A new ID counts nowhere yet.
            if (x < minX) xLow++;
            if (x <= maxX) xHigh++;
            if (y < minY) yLow++;
            if (y <= maxY) yHigh++;
            if (listed)
            {
                if (objects[r + Left] < minX) xLow--;
                if (objects[r + Left] <= maxX) xHigh--;
                if (objects[r + Top] < minY) yLow--;
                if (objects[r + Top] <= maxY) yHigh--;
            }
        }
        if (!listed)
        {
            // New IDs start at the end of both lists.
            xs[total] = id;
            ys[total] = id;
            objects[r + XIndex] = total;
            objects[r + YIndex] = total;
            objects[r + Listed] = 1;
            total++;
        }
        objects[r + Left] = x;
        objects[r + Top] = y;
        objects[r + Registered] = 1;
        MarkDirty(id);
        Sift(xs, XIndex, Left, id);
        Sift(ys, YIndex, Top, id);
    }

    /// <summary>Unregisters an object. The current snapshot stays readable until the next query,
    /// which reports the ID as exited if it was active.</summary>
    /// <param name="id">ID to remove.</param>
    public void Remove(int id)
    {
        if (id < 0 || id >= capacity || objects[id * Stride + Registered] == 0) return;
        // The ID keeps its place in the lists, so the cursors stay valid.
        objects[id * Stride + Registered] = 0;
        MarkDirty(id);
    }

    // Queues the ID for the next query, once.
    void MarkDirty(int id)
    {
        int r = id * Stride;
        if (objects[r + Dirty] != 0) return;
        objects[r + Dirty] = dirty + 1;
        dirty = id + 1;
    }

    // An object that moves a little passes only the neighbors between its old and new positions.
    void Sift(int[] order, int index, int key, int id)
    {
        int r = id * Stride;
        int i = objects[r + index];
        int value = objects[r + key];
        while (i > 0 && objects[order[i - 1] * Stride + key] > value)
        {
            int other = order[i - 1];
            order[i] = other;
            objects[other * Stride + index] = i;
            i--;
        }
        while (i + 1 < total && objects[order[i + 1] * Stride + key] < value)
        {
            int other = order[i + 1];
            order[i] = other;
            objects[other * Stride + index] = i;
            i++;
        }
        order[i] = id;
        objects[r + index] = i;
    }

    /// <summary>Lists the objects that cover at least one pixel of the window, and the IDs that left it
    /// since the previous query. An object that only touches an edge of the window is outside.</summary>
    /// <param name="x">Left edge in world pixels.</param>
    /// <param name="y">Top edge in world pixels.</param>
    /// <param name="width">Window width in pixels. Zero or less gives an empty window.</param>
    /// <param name="height">Window height in pixels. Zero or less gives an empty window.</param>
    public void SetActiveArea(int x, int y, int width, int height)
    {
        exitCount = 0;
        if (valid && width == lastWidth && height == lastHeight)
        {
            // The same window with no moved object: nothing changes.
            if (dirty == 0 && x == lastX && y == lastY) return;
            // Grid mode: the edges of the window stay in their cells, so they cross no object. The fields keep
            // the latest computed window, which has the same active objects. A moved object has its corner on the
            // grid too: tested against that window, it gets the same answer as against this one.
            if (grid && x >= zoneMinX && x <= zoneMaxX && y >= zoneMinY && y <= zoneMaxY)
            {
                while (dirty != 0)
                {
                    int id = dirty - 1;
                    dirty = objects[id * Stride + Dirty] - 1;
                    objects[id * Stride + Dirty] = 0;
                    Update(id);
                }
                return;
            }
        }
        if (width <= 0 || height <= 0)
        {
            // An empty range: every active object leaves.
            minX = 1;
            maxX = 0;
            ClearDirty();
            Prune();
            valid = false;
            return;
        }
        // Grid mode: on an axis where the window stays in its zone, it keeps the latest computed position.
        int left = x, top = y;
        if (grid && valid && width == lastWidth && height == lastHeight)
        {
            if (x >= zoneMinX && x <= zoneMaxX) left = lastX;
            if (y >= zoneMinY && y <= zoneMaxY) top = lastY;
        }
        int newMinX = left - objectWidth + 1, newMaxX = left + width - 1;
        int newMinY = top - objectHeight + 1, newMaxY = top + height - 1;
        bool scroll = valid && newMaxX - newMinX == maxX - minX && newMaxY - newMinY == maxY - minY &&
            newMinX <= maxX && newMaxX >= minX && newMinY <= maxY && newMaxY >= minY;
        minX = newMinX;
        maxX = newMaxX;
        minY = newMinY;
        maxY = newMaxY;
        if (scroll)
        {
            // Moved objects, then the objects whose edges the window crossed, tested against the final window.
            while (dirty != 0)
            {
                int id = dirty - 1;
                dirty = objects[id * Stride + Dirty] - 1;
                objects[id * Stride + Dirty] = 0;
                Update(id);
            }
            while (xLow < total && objects[xs[xLow] * Stride + Left] < minX) Update(xs[xLow++]);
            while (xLow > 0 && objects[xs[xLow - 1] * Stride + Left] >= minX) Update(xs[--xLow]);
            while (xHigh < total && objects[xs[xHigh] * Stride + Left] <= maxX) Update(xs[xHigh++]);
            while (xHigh > 0 && objects[xs[xHigh - 1] * Stride + Left] > maxX) Update(xs[--xHigh]);
            while (yLow < total && objects[ys[yLow] * Stride + Top] < minY) Update(ys[yLow++]);
            while (yLow > 0 && objects[ys[yLow - 1] * Stride + Top] >= minY) Update(ys[--yLow]);
            while (yHigh < total && objects[ys[yHigh] * Stride + Top] <= maxY) Update(ys[yHigh++]);
            while (yHigh > 0 && objects[ys[yHigh - 1] * Stride + Top] > maxY) Update(ys[--yHigh]);
        }
        else
        {
            // The active objects that left, then the objects of the narrower band.
            ClearDirty();
            Prune();
            xLow = Below(xs, Left, minX);
            xHigh = AtMost(xs, Left, maxX);
            yLow = Below(ys, Top, minY);
            yHigh = AtMost(ys, Top, maxY);
            if (xHigh - xLow <= yHigh - yLow)
                for (int i = xLow; i < xHigh; i++) Update(xs[i]);
            else
                for (int i = yLow; i < yHigh; i++) Update(ys[i]);
        }
        lastX = left;
        lastY = top;
        lastWidth = width;
        lastHeight = height;
        valid = true;
        if (grid) FindZone();
    }

    // Every corner is a multiple of the cell, so no corner is crossed while minX - 1 and maxX stay in the same
    // cells: x in [((minX - 1) & mask) + objectWidth, ... + cell - 1] and [(maxX & mask) - lastWidth + 1, ... + cell - 1].
    // The zone is the intersection of both, and the same on y.
    void FindZone()
    {
        int a = ((minX - 1) & cellMaskX) + objectWidth, b = (maxX & cellMaskX) - lastWidth + 1;
        zoneMinX = a > b ? a : b;
        zoneMaxX = (a > b ? b : a) + ~cellMaskX;
        a = ((minY - 1) & cellMaskY) + objectHeight;
        b = (maxY & cellMaskY) - lastHeight + 1;
        zoneMinY = a > b ? a : b;
        zoneMaxY = (a > b ? b : a) + ~cellMaskY;
    }

    void ClearDirty()
    {
        while (dirty != 0)
        {
            int id = dirty - 1;
            dirty = objects[id * Stride + Dirty] - 1;
            objects[id * Stride + Dirty] = 0;
        }
    }

    // Tests the active IDs from the last one: a removal moves an ID already tested.
    void Prune()
    {
        for (int i = count - 1; i >= 0; i--) Update(active[i]);
    }

    // Number of listed objects whose key is below value.
    int Below(int[] order, int key, int value)
    {
        int low = 0, high = total;
        while (low < high)
        {
            int middle = (low + high) >> 1;
            if (objects[order[middle] * Stride + key] < value) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    // Number of listed objects whose key is at most value.
    int AtMost(int[] order, int key, int value)
    {
        int low = 0, high = total;
        while (low < high)
        {
            int middle = (low + high) >> 1;
            if (objects[order[middle] * Stride + key] <= value) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    // Activates or deactivates the ID for the current window.
    void Update(int id)
    {
        int r = id * Stride;
        bool visible = objects[r + Registered] != 0 && objects[r + Left] >= minX && objects[r + Left] <= maxX &&
            objects[r + Top] >= minY && objects[r + Top] <= maxY;
        int slot = objects[r + Slot];
        if (visible && slot == 0)
        {
            active[count] = id;
            count++;
            objects[r + Slot] = count;
        }
        else if (!visible && slot != 0)
        {
            count--;
            int moved = active[count];
            active[slot - 1] = moved;
            objects[moved * Stride + Slot] = slot;
            objects[r + Slot] = 0;
            exited[exitCount++] = id;
        }
    }

    /// <summary>Number of active IDs in the current snapshot.</summary>
    public int ActiveCount => count;
    /// <summary>Number of IDs that left the window in the latest query, removed IDs included.</summary>
    public int ExitedCount => exitCount;
    /// <summary>Reads an active ID. Order may change between queries.</summary>
    /// <param name="index">Index from zero to ActiveCount minus one.</param>
    public int GetActiveId(int index) => active[index];
    /// <summary>Reads an ID that left the window or was removed.</summary>
    /// <param name="index">Index from zero to ExitedCount minus one.</param>
    public int GetExitedId(int index) => exited[index];
}
