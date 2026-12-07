// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Read-only authored IntGrid values, independent of the visible tiles.</summary>
public sealed class LdtkIntGrid
{
    readonly int directory, stride;
    /// <summary>Number of columns.</summary>
    public readonly int Columns;
    /// <summary>Number of rows.</summary>
    public readonly int Rows;

    /// <summary>Side of one authored square cell in pixels.</summary>
    public readonly int CellSize;

    /// <summary>Opens the IntGrid stored in the cartridge.</summary>
    /// <param name="resource">Literal resource key, for example "Levels/World.ldtk#Level_0/IntGrid:Collision".</param>
    public LdtkIntGrid(string resource)
    {
        int p = Graphics.GetDescriptor(resource);
        if (Bus.Read8(p + 24) == 11)
        {
            directory = Graphics.ReadInt32(p);
            Columns = Graphics.ReadInt32(p + 4);
            Rows = Graphics.ReadInt32(p + 8);
            stride = Graphics.ReadInt32(p + 12);
            CellSize = Graphics.ReadInt32(p + 16);
        }
    }

    /// <summary>Returns the original cell value, or zero for an empty or out-of-range cell.</summary>
    /// <param name="row">Zero-based grid row.</param>
    /// <param name="column">Zero-based grid column.</param>
    public int GetValue(int row, int column)
    {
        if (row < 0 || column < 0 || row >= Rows || column >= Columns) return 0;
        int p = Graphics.ReadInt32(directory + row * 4) + column * stride;
        return stride == 1 ? Bus.Read8(p) : Bus.Read8(p) | (Bus.Read8(p + 1) << 8);
    }
}
