// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

// Two viewport widths share a circular BG1 map. Only the columns in [first, end)
// are guaranteed current. Their physical slots depend only on the world column.
internal sealed class TilemapStream
{
    readonly int romDirectory, columns, secondBlockBit;
    int directory;
    internal readonly int Rows;
    int first, end;

    internal TilemapStream(int directory, int columns, int rows, int tileSize)
    {
        this.directory = romDirectory = directory;
        this.columns = columns;
        Rows = rows;
        secondBlockBit = tileSize == 8 ? 32 : 0;
    }

    // The compiler uploads the difference between the old and new intervals in VBlank.
    internal void Move(int camera) => throw new System.PlatformNotSupportedException();

    // Draw restores authored cells while reusing any RAM already reserved by edits.
    internal void Reset()
    {
        first = 0;
        end = 0;
        if (directory == romDirectory) return;
        for (int col = 0; col < columns; col++)
        {
            int record = col * 4;
            int dest = Graphics.ReadInt32(directory + record) & 0x00ffffff;
            if ((dest >> 16) != 0x7e) continue;
            int source = Graphics.ReadInt32(romDirectory + record) & 0x00ffffff;
            for (int i = 0; i < Rows * 2; i++) Bus.Write8(dest + i, Bus.Read8(source + i));
        }
    }

    internal bool SetEntry(int col, int row, int entry)
    {
        if (row >= Rows) return false;
        int record = directory + col * 4;
        int address = Graphics.ReadInt32(record) & 0x00ffffff;
        int cell = address + row * 2;
        if ((Bus.Read8(cell) | (Bus.Read8(cell + 1) << 8)) == entry) return false;
        if ((address >> 16) != 0x7e)
        {
            if (directory == romDirectory)
            {
                directory = CopyDirectory(romDirectory, new int[columns]);
                record = directory + col * 4;
            }
            address = CopyColumn(address, new ushort[Rows]);
            Bus.Write8(record, address);
            Bus.Write8(record + 1, address >> 8);
            Bus.Write8(record + 2, address >> 16);
            cell = address + row * 2;
        }
        Bus.Write8(cell, entry);
        Bus.Write8(cell + 1, entry >> 8);
        return col >= first && col < end;
    }

    // The returned bus address points to the payload in the non-moving SNES heap.
    static int CopyColumn(int source, ushort[] destination) => throw new System.PlatformNotSupportedException();
    static int CopyDirectory(int source, int[] destination) => throw new System.PlatformNotSupportedException();
}
