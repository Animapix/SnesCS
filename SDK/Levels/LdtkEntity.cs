// SPDX-License-Identifier: MPL-2.0
#nullable enable
using System.Diagnostics.CodeAnalysis;

namespace SuperNes;

/// <summary>A placed LDtk entity with its pivot coordinates and custom fields.</summary>
public sealed class LdtkEntity
{
    readonly int fields;
    /// <summary>Horizontal pivot coordinate in level pixels.</summary>
    public readonly int X;
    /// <summary>Vertical pivot coordinate in level pixels.</summary>
    public readonly int Y;

    internal LdtkEntity(int x, int y, int fields)
    {
        X = x;
        Y = y;
        this.fields = fields;
    }

    /// <summary>Reads the signed integer.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public int GetInt(string name, int fallback = 0, int index = -1)
    {
        int p = ValueAddress(name, 1, index);
        if (p == 0) return fallback;
        return Graphics.ReadInt32(p);
    }

    /// <summary>Reads the Boolean.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public bool GetBool(string name, bool fallback = false, int index = -1)
    {
        int p = ValueAddress(name, 2, index);
        if (p == 0) return fallback;
        return Graphics.ReadInt32(p) != 0;
    }

    /// <summary>Reads the raw IEEE 754 binary32 bits.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public int GetFloatBits(string name, int fallback = 0, int index = -1)
    {
        int p = ValueAddress(name, 3, index);
        if (p == 0) return fallback;
        return Graphics.ReadInt32(p);
    }

    /// <summary>Reads the signed Q16.16 value (1.0 equals 65536); out-of-range values use the fallback.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public int GetFixed16(string name, int fallback = 0, int index = -1)
    {
        int p = ValueAddress(name, 3, index);
        if (p == 0 || Graphics.ReadInt32(p + 4) == 0) return fallback;
        return Graphics.ReadInt32(p + 8);
    }

    /// <summary>Reads the UTF-8 text, including multiline text.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    [return: NotNullIfNotNull(nameof(fallback))]
    public string? GetString(string name, string? fallback = null, int index = -1)
    {
        int p = ValueAddress(name, 4, index);
        if (p == 0) return fallback;
        return Text.FromDescriptor(p);
    }

    /// <summary>Reads the packed RGB color (0xRRGGBB).</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public int GetColor(string name, int fallback = 0, int index = -1)
    {
        int p = ValueAddress(name, 5, index);
        if (p == 0) return fallback;
        return Graphics.ReadInt32(p);
    }

    /// <summary>Reads the file path exactly as saved in LDtk.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    [return: NotNullIfNotNull(nameof(fallback))]
    public string? GetFilePath(string name, string? fallback = null, int index = -1)
    {
        int p = ValueAddress(name, 6, index);
        if (p == 0) return fallback;
        return Text.FromDescriptor(p);
    }

    /// <summary>Reads the grid point.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public LdtkPoint? GetPoint(string name, int index = -1)
    {
        int p = ValueAddress(name, 7, index);
        if (p == 0) return null;
        return new LdtkPoint(p);
    }

    /// <summary>Reads the tileset rectangle.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public LdtkTile? GetTile(string name, int index = -1)
    {
        int p = ValueAddress(name, 8, index);
        if (p == 0) return null;
        return new LdtkTile(p);
    }

    /// <summary>Reads the entity reference.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    public LdtkEntityRef? GetEntityRef(string name, int index = -1)
    {
        int p = ValueAddress(name, 9, index);
        if (p == 0) return null;
        return new LdtkEntityRef(p);
    }

    /// <summary>Reads the enum value identifier.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    /// <param name="fallback">Value used for missing, null or mismatched fields.</param>
    /// <param name="index">Zero-based array index. Omit for a scalar field.</param>
    [return: NotNullIfNotNull(nameof(fallback))]
    public string? GetEnum(string name, string? fallback = null, int index = -1)
    {
        int p = ValueAddress(name, 10, index);
        if (p == 0) return fallback;
        return Text.FromDescriptor(p);
    }

    /// <summary>Returns the number of array slots, including null elements, or zero for a missing or scalar field.</summary>
    /// <param name="name">Case-sensitive LDtk field identifier.</param>
    public int GetArrayLength(string name)
    {
        int field = FindField(name);
        if (field == 0 || Graphics.ReadInt32(field + 4) < 128) return 0;
        return Graphics.ReadInt32(field + 8);
    }

    int ValueAddress(string name, int kind, int index)
    {
        int field = FindField(name);
        if (field == 0) return 0;
        int type = Graphics.ReadInt32(field + 4);
        int data = Graphics.ReadInt32(field + 12);
        if (data == 0) return 0;
        if (index == -1 && type == kind) return data;
        if (type != kind + 128 || index < 0 || index >= Graphics.ReadInt32(field + 8)) return 0;
        return Graphics.ReadInt32(data + index * 4);
    }

    int FindField(string name)
    {
        if (fields == 0) return 0;
        int identifier = Text.GetDescriptor(name);
        for (int p = fields; ; p += 16)
        {
            int candidate = Graphics.ReadInt32(p);
            if (candidate == 0) return 0;
            if (candidate == identifier) return p;
        }
    }
}

/// <summary>An LDtk point in grid cells.</summary>
public sealed class LdtkPoint
{
    /// <summary>Grid column.</summary>
    public readonly int X;
    /// <summary>Grid row.</summary>
    public readonly int Y;

    internal LdtkPoint(int p)
    {
        X = Graphics.ReadInt32(p);
        Y = Graphics.ReadInt32(p + 4);
    }
}

/// <summary>A rectangle in the LDtk tileset, measured in pixels.</summary>
public sealed class LdtkTile
{
    /// <summary>Tileset definition UID.</summary>
    public readonly int TilesetUid;
    /// <summary>Left pixel.</summary>
    public readonly int X;
    /// <summary>Top pixel.</summary>
    public readonly int Y;
    /// <summary>Width in pixels.</summary>
    public readonly int Width;
    /// <summary>Height in pixels.</summary>
    public readonly int Height;

    internal LdtkTile(int p)
    {
        TilesetUid = Graphics.ReadInt32(p);
        X = Graphics.ReadInt32(p + 4);
        Y = Graphics.ReadInt32(p + 8);
        Width = Graphics.ReadInt32(p + 12);
        Height = Graphics.ReadInt32(p + 16);
    }
}

/// <summary>The four instance identifiers of an LDtk entity reference.</summary>
public sealed class LdtkEntityRef
{
    /// <summary>LDtk entity instance identifier.</summary>
    public readonly string EntityIid;
    /// <summary>LDtk layer instance identifier.</summary>
    public readonly string LayerIid;
    /// <summary>LDtk level instance identifier.</summary>
    public readonly string LevelIid;
    /// <summary>LDtk world instance identifier.</summary>
    public readonly string WorldIid;

    internal LdtkEntityRef(int p)
    {
        EntityIid = Text.FromDescriptor(Graphics.ReadInt32(p));
        LayerIid = Text.FromDescriptor(Graphics.ReadInt32(p + 4));
        LevelIid = Text.FromDescriptor(Graphics.ReadInt32(p + 8));
        WorldIid = Text.FromDescriptor(Graphics.ReadInt32(p + 12));
    }
}
