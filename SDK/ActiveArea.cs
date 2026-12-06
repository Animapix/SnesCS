// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Tracks the world rectangles intersecting a scrolling window.
/// Object IDs are independent of their source and of hardware sprite slots.</summary>
public sealed class ActiveArea
{
    readonly int[] left, right, top, bottom;
    // Each axis has two sorted edge lists and a cursor for each window boundary.
    readonly int[] starts, ends, active, slots, exited;
    readonly int[] startIndex, endIndex, changeLinks;
    readonly int[] tops, bottoms, topIndex, bottomIndex;
    int topCursor, bottomCursor;
    bool verticalReady;
    int pendingChange, wideCount;
    int total, count, exitCount, startCursor, endCursor, maxWidth;
    int lastX, lastY, lastWidth, lastHeight;
    bool valid;

    /// <param name="capacity">Number of available object IDs, starting at zero.</param>
    public ActiveArea(int capacity)
    {
        left = new int[capacity];
        right = new int[capacity];
        top = new int[capacity];
        bottom = new int[capacity];
        tops = new int[capacity];
        bottoms = new int[capacity];
        topIndex = new int[capacity];
        bottomIndex = new int[capacity];
        starts = new int[capacity];
        ends = new int[capacity];
        active = new int[capacity];
        slots = new int[capacity];
        exited = new int[capacity];
        startIndex = new int[capacity];
        endIndex = new int[capacity];
        changeLinks = new int[capacity];
    }

    /// <summary>Registers or moves a rectangle. Changes appear in the next query.</summary>
    /// <param name="id">Stable ID in the range reserved at construction.</param>
    /// <param name="x">Left edge in level pixels.</param>
    /// <param name="y">Top edge in level pixels.</param>
    /// <param name="width">Positive width in pixels.</param>
    /// <param name="height">Positive height in pixels.</param>
    public void Set(int id, int x, int y, int width, int height)
    {
        if (id < 0 || id >= left.Length || width < 1 || height < 1) return;
        int newRight = x + width;
        int newBottom = y + height;
        int oldLeft = left[id];
        int oldRight = right[id];
        if (oldRight == oldLeft)
        {
            // New IDs start at the tail and move only past out-of-order neighbors.
            tops[total] = id;
            bottoms[total] = id;
            topIndex[id] = total;
            bottomIndex[id] = total;
            starts[total] = id;
            ends[total] = id;
            startIndex[id] = total;
            endIndex[id] = total;
            total++;
            valid = false;
        }
        else if (oldLeft == x && oldRight == newRight && top[id] == y && bottom[id] == newBottom) return;

        // A positive extent may cross Int32.MaxValue. Its wrapped exclusive edge
        // is smaller than the origin; keep these rare rectangles on the wide path.
        if (oldRight < oldLeft || bottom[id] < top[id])
        {
            if (bottom[id] != top[id]) wideCount--;
            valid = false;
        }
        if (newRight < x || newBottom < y)
        {
            wideCount++;
            valid = false;
        }
        if (valid)
        {
            int limit = lastX + lastWidth;
            // Keep the cursors relative to the most recently queried window.
            if (oldLeft < limit && x >= limit) startCursor--;
            if (oldLeft >= limit && x < limit) startCursor++;
            if (oldRight <= lastX && newRight > lastX) endCursor--;
            if (oldRight > lastX && newRight <= lastX) endCursor++;
            bool visible = x < limit && newRight > lastX && y < lastY + lastHeight && newBottom > lastY;
            if (visible != (slots[id] != 0)) QueueChange(id);
        }
        if (oldRight == oldLeft || top[id] != y || bottom[id] != newBottom)
        {
            MoveEdge(tops, topIndex, top, id, y, total);
            MoveEdge(bottoms, bottomIndex, bottom, id, newBottom, total);
            verticalReady = false;
        }
        if (width > maxWidth) maxWidth = width;
        if (oldLeft != x || oldRight == oldLeft) MoveEdge(starts, startIndex, left, id, x, total);
        if (oldRight != newRight || oldRight == oldLeft) MoveEdge(ends, endIndex, right, id, newRight, total);
    }

    // Most moving objects keep their order. A crossing displaces only the
    // neighbors between the old and new positions in the sorted list.
    static void MoveEdge(int[] order, int[] index, int[] edge, int id, int value, int total)
    {
        int i = index[id];
        while (i > 0 && edge[order[i - 1]] > value)
        {
            int other = order[i - 1];
            order[i] = other;
            index[other] = i;
            i--;
        }
        while (i + 1 < total && edge[order[i + 1]] < value)
        {
            int other = order[i + 1];
            order[i] = other;
            index[other] = i;
            i++;
        }
        order[i] = id;
        index[id] = i;
        edge[id] = value;
    }

    /// <summary>Unregisters an object. The current snapshot stays readable until the next query.</summary>
    /// <param name="id">ID to remove.</param>
    public void Remove(int id)
    {
        if (id < 0 || id >= left.Length || bottom[id] == top[id]) return;
        // An empty vertical interval leaves the horizontal edges in place.
        if (right[id] < left[id] || bottom[id] < top[id]) wideCount--;
        MoveEdge(bottoms, bottomIndex, bottom, id, top[id], total);
        verticalReady = false;
        if (slots[id] != 0) QueueChange(id);
    }

    void QueueChange(int id)
    {
        if (changeLinks[id] != 0) return;
        changeLinks[id] = pendingChange + 1;
        pendingChange = id + 1;
    }

    void Activate(int id)
    {
        if (slots[id] != 0 || bottom[id] == top[id] || bottom[id] <= lastY || top[id] >= lastY + lastHeight) return;
        active[count] = id;
        count++;
        slots[id] = count;
    }

    void Deactivate(int id)
    {
        int slot = slots[id] - 1;
        if (slot < 0) return;
        count--;
        int moved = active[count];
        active[slot] = moved;
        slots[moved] = slot + 1;
        slots[id] = 0;
        exited[exitCount++] = id;
    }

    // First edge at or beyond x. Used on initialization, edits and camera jumps.
    int LowerBound(int[] order, int[] edge, int x)
    {
        int lo = 0;
        int hi = total;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (edge[order[mid]] < x) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    /// <summary>Updates the active IDs and reports exits since the previous query.
    /// Scrolling across overlapping windows tracks crossed edges on both axes.</summary>
    /// <param name="x">Left edge in world pixels.</param>
    /// <param name="y">Top edge in world pixels.</param>
    /// <param name="width">Window width in pixels.</param>
    /// <param name="height">Window height in pixels.</param>
    public void SetActiveArea(int x, int y, int width, int height)
    {
        exitCount = 0;
        int limit = x + width;
        if (wideCount != 0 || (width > 0 && limit < x) || (height > 0 && y + height < y))
        {
            QueryWide(x, y, width, height);
            return;
        }
        int oldY = lastY;
        bool rebuild = !valid || width != lastWidth || height != lastHeight ||
            x >= lastX + width || limit <= lastX || y >= lastY + height || y + height <= lastY;
        if (rebuild)
        {
            // A rectangle visible in the old window can overhang it by at most
            // maxWidth - 1 pixels. Check for signed overflow at either extreme.
            int overhang = maxWidth > 0 ? maxWidth - 1 : 0;
            int previousEnd = lastX + lastWidth;
            int farRight = previousEnd + overhang;
            int farLeft = lastX - overhang;
            if (width <= 0 || height <= 0 || (valid && pendingChange == 0 &&
                ((farRight >= previousEnd && x >= farRight) || (farLeft <= lastX && limit <= farLeft))))
                DropAll();
            else Prune(x, limit, y, y + height);
        }
        lastY = y;
        lastWidth = width;
        lastHeight = height;
        while (pendingChange != 0)
        {
            int id = pendingChange - 1;
            pendingChange = changeLinks[id] - 1;
            changeLinks[id] = 0;
            if (rebuild) continue; // The full query below detects every entry and exit.
            if (bottom[id] != top[id] && left[id] < limit && right[id] > x && top[id] < y + height && bottom[id] > y)
                Activate(id);
            else Deactivate(id);
        }
        if (rebuild)
        {
            startCursor = LowerBound(starts, left, limit);
            endCursor = x == int.MaxValue ? total : LowerBound(ends, right, x + 1);
            if (width > 0 && height > 0)
            {
                int earliest = x - (maxWidth - 1);
                int first = earliest > x ? 0 : LowerBound(starts, left, earliest);
                for (int i = first; i < startCursor; i++)
                {
                    int id = starts[i];
                    if (right[id] > x) Activate(id);
                }
            }
            verticalReady = false;
            valid = width > 0 && height > 0;
        }
        else
        {
            if (oldY != y) ScrollVertical(oldY, x, limit, y, height);
            Scroll(x, limit);
        }
        lastX = x;
    }

    // Resolve both axes against the final window so a diagonal never reports
    // a transient entry or exit at a corner.
    void ScrollVertical(int oldY, int x, int limit, int y, int height)
    {
        if (!verticalReady)
        {
            topCursor = LowerBound(tops, top, oldY + height);
            bottomCursor = oldY == int.MaxValue ? total : LowerBound(bottoms, bottom, oldY + 1);
            verticalReady = true;
        }
        int far = y + height;
        if (y > oldY)
        {
            while (bottomCursor < total && bottom[bottoms[bottomCursor]] <= y)
                Deactivate(bottoms[bottomCursor++]);
            while (topCursor < total && top[tops[topCursor]] < far)
            {
                int id = tops[topCursor++];
                if (left[id] < limit && right[id] > x) Activate(id);
            }
        }
        else
        {
            while (topCursor > 0 && top[tops[topCursor - 1]] >= far)
                Deactivate(tops[--topCursor]);
            while (bottomCursor > 0 && bottom[bottoms[bottomCursor - 1]] > y)
            {
                int id = bottoms[--bottomCursor];
                if (left[id] < limit && right[id] > x) Activate(id);
            }
        }
    }

    void DropAll()
    {
        while (count > 0)
        {
            int id = active[--count];
            slots[id] = 0;
            exited[exitCount++] = id;
        }
    }

    void Prune(int x, int limit, int y, int bottomLimit)
    {
        for (int i = count - 1; i >= 0; i--)
        {
            int id = active[i];
            if (bottom[id] == top[id] ||
                left[id] >= limit || right[id] <= x || top[id] >= bottomLimit || bottom[id] <= y)
                Deactivate(id);
        }
    }

    void Scroll(int x, int limit)
    {
        if (x > lastX)
        {
            while (endCursor < total && right[ends[endCursor]] <= x)
                Deactivate(ends[endCursor++]);
            while (startCursor < total && left[starts[startCursor]] < limit)
            {
                int id = starts[startCursor++];
                if (right[id] > x) Activate(id);
            }
        }
        else if (x < lastX)
        {
            while (startCursor > 0 && left[starts[startCursor - 1]] >= limit)
                Deactivate(starts[--startCursor]);
            while (endCursor > 0 && right[ends[endCursor - 1]] > x)
            {
                int id = ends[--endCursor];
                if (left[id] < limit) Activate(id);
            }
        }
    }

    // When an exclusive end wraps, all representable origins are below that end.
    // Scan occupied IDs so an ordering of signed end coordinates is not required.
    void QueryWide(int x, int y, int width, int height)
    {
        valid = false;
        while (pendingChange != 0)
        {
            int id = pendingChange - 1;
            pendingChange = changeLinks[id] - 1;
            changeLinks[id] = 0;
        }
        int limitX = x + width;
        int limitY = y + height;
        for (int i = 0; i < total; i++)
        {
            int id = starts[i];
            bool visible = width > 0 && height > 0 && bottom[id] != top[id] &&
                (left[id] < limitX || limitX < x) && (right[id] > x || right[id] < left[id]) &&
                (top[id] < limitY || limitY < y) && (bottom[id] > y || bottom[id] < top[id]);
            if (visible && slots[id] == 0)
            {
                active[count++] = id;
                slots[id] = count;
            }
            else if (!visible && slots[id] != 0) Deactivate(id);
        }
    }

    /// <summary>Number of intersecting IDs in the current snapshot.</summary>
    public int ActiveCount => count;
    /// <summary>Number of IDs that left in the latest query.</summary>
    public int ExitedCount => exitCount;
    /// <summary>Reads an intersecting ID. Order may change between queries.</summary>
    /// <param name="index">Index from zero to ActiveCount minus one.</param>
    public int GetActiveId(int index) => active[index];
    /// <summary>Reads an ID that left the window or was removed.</summary>
    /// <param name="index">Index from zero to ExitedCount minus one.</param>
    public int GetExitedId(int index) => exited[index];
}
