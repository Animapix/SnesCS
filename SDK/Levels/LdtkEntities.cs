// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>Reads entity placements from all Entities layers of a single embedded LDtk level.</summary>
public sealed class LdtkEntities
{
    readonly int records;
    /// <summary>Total number of placements in this level.</summary>
    public readonly int Count;

    /// <param name="level">Project-relative LDtk path plus the level identifier, e.g. Levels/World.ldtk#Level_0.</param>
    public LdtkEntities(string level)
    {
        int p = Graphics.GetDescriptor(level);
        if (Bus.Read8(p + 24) == 5)
        {
            records = Graphics.ReadInt32(p);
            Count = Graphics.ReadInt32(p + 4);
        }
    }

    /// <summary>Resolves an entity reference against placements in this level. Returns null when the target is absent.</summary>
    /// <param name="reference">Reference returned by an entity field.</param>
    public LdtkEntity? Resolve(LdtkEntityRef? reference)
    {
        if (reference == null) return null;
        int target = Text.GetDescriptor(reference.EntityIid);
        for (int i = 0; i < Count; i++)
            if (Graphics.ReadInt32(records + i * 20 + 16) == target) return GetAt(i);
        return null;
    }

    /// <summary>Returns the first matching entity, or null if none exists. Store the result for reuse.</summary>
    /// <param name="identifier">Case-sensitive entity definition identifier.</param>
    public LdtkEntity? Get(string identifier) => GetAt(Find(identifier));

    /// <summary>Returns every placement in level order. Cache the array at level load.</summary>
    public LdtkEntity[] GetAll()
    {
        var placements = new LdtkEntity[Count];
        for (int i = 0; i < Count; i++)
            placements[i] = GetAt(i)!; // i is within the immutable placement table.
        return placements;
    }

    /// <summary>Returns matching placements in level order, or an empty array. Cache the array at level load.</summary>
    /// <param name="identifier">Case-sensitive entity definition identifier.</param>
    public LdtkEntity[] GetAll(string identifier)
    {
        int count = 0;
        for (int i = Find(identifier); i >= 0; i = Find(identifier, i + 1))
            count++;

        var placements = new LdtkEntity[count];
        int next = 0;
        for (int i = 0; i < count; i++)
        {
            int index = Find(identifier, next);
            placements[i] = GetAt(index)!; // The first pass counted these same matches in ROM.
            next = index + 1;
        }
        return placements;
    }

    /// <summary>Returns the entity at the given index, or null for an invalid index.</summary>
    /// <param name="index">Zero-based index, for example a result of Find.</param>
    public LdtkEntity? GetAt(int index)
    {
        if (index < 0 || index >= Count) return null;
        return new LdtkEntity(GetX(index), GetY(index), Graphics.ReadInt32(records + index * 20 + 12));
    }

    /// <summary>Returns the first matching entity's pivot in level pixels, or the supplied fallback. Store the result for reuse.</summary>
    /// <param name="identifier">Case-sensitive entity definition identifier.</param>
    /// <param name="fallbackX">Horizontal position when the entity is missing.</param>
    /// <param name="fallbackY">Vertical position when the entity is missing.</param>
    public LdtkPosition GetPosition(string identifier, int fallbackX = 0, int fallbackY = 0)
    {
        int index = Find(identifier);
        if (index >= 0) return new LdtkPosition(GetX(index), GetY(index));
        return new LdtkPosition(fallbackX, fallbackY);
    }

    /// <summary>Returns the next matching index, or -1 if there is no match.</summary>
    /// <param name="identifier">Case-sensitive entity definition identifier.</param>
    /// <param name="startIndex">First index to search. Pass the previous result plus one to continue.</param>
    public int Find(string identifier, int startIndex = 0)
    {
        int name = Text.GetDescriptor(identifier);
        if (startIndex < 0) return -1;
        for (int i = startIndex; i < Count; i++)
            if (Graphics.ReadInt32(records + i * 20) == name) return i;
        return -1;
    }

    /// <summary>Returns the pivot X in level pixels, including layer offset, or zero for an invalid index.</summary>
    /// <param name="index">Zero-based entity index returned by Find.</param>
    public int GetX(int index) => index >= 0 && index < Count ? Graphics.ReadInt32(records + index * 20 + 4) : 0;

    /// <summary>Returns the pivot Y in level pixels, including layer offset, or zero for an invalid index.</summary>
    /// <param name="index">Zero-based entity index returned by Find.</param>
    public int GetY(int index) => index >= 0 && index < Count ? Graphics.ReadInt32(records + index * 20 + 8) : 0;
}

/// <summary>A saved LDtk position in level pixels.</summary>
public sealed class LdtkPosition
{
    /// <summary>Horizontal coordinate from the left of the level.</summary>
    public readonly int X;
    /// <summary>Vertical coordinate from the top of the level.</summary>
    public readonly int Y;

    internal LdtkPosition(int x, int y)
    {
        X = x;
        Y = y;
    }
}
