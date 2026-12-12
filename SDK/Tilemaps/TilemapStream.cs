// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

// Two viewport widths share a circular BG1 map. Tall layers also wrap its 32 rows.
// The guaranteed resident window uses exclusive right and bottom bounds.
internal sealed class TilemapStream
{
    readonly int romDirectory, romRowDirectory, columns, secondBlockBit, mapBase;
    int directory, rowDirectory;
    internal readonly int Rows;
    internal int first, end, top, bottom;

    internal bool Contains(int col, int row) =>
        col >= first && col < end && (Rows <= 32 || (row >= top && row < bottom));

    internal TilemapStream(int directory, int rowsDirectory, int columns, int rows, int tileSize, int mapBase = 0x4000)
    {
        this.directory = romDirectory = directory;
        rowDirectory = romRowDirectory = rowsDirectory;
        this.columns = columns;
        this.mapBase = mapBase;
        Rows = rows;
        secondBlockBit = tileSize == 8 ? 32 : 0;
    }

    // The compiler uploads the difference between the old and new intervals in VBlank.
    internal void Move(int camera) => throw new System.PlatformNotSupportedException();

    // Transfer only the new viewport minus its intersection with the old one.
    // The column strips include the corners; the row strips cover the shared columns.
    internal void MoveWindow(int x, int y) => throw new System.PlatformNotSupportedException();

    void Upload(int left, int right, int north, int south)
    {
        // VRAM increments by 32 entries down a column. Restart at row zero on wrap.
        int wrap = (north | 31) + 1;
        if (south <= wrap) UploadPart(left, right, north, south);
        else
        {
            UploadPart(left, right, north, wrap);
            UploadPart(left, right, wrap, south);
        }
    }

    // One or two rows, such as the side of a window that just crosses the wrap, cost fewer DMAs row by row.
    void UploadPart(int left, int right, int north, int south)
    {
        if (rowDirectory == 0 || south - north > 2) UploadStrip(left, right, north, south);
        else for (int row = north; row < south; row++) UploadRow(left, right, row);
    }

    void UploadRow(int left, int right, int row) => throw new System.PlatformNotSupportedException();

    void UploadStrip(int left, int right, int north, int south) => throw new System.PlatformNotSupportedException();

    // Draw restores authored cells while reusing any RAM already reserved by edits.
    internal void Reset()
    {
        first = 0;
        end = 0;
        top = 0;
        bottom = 0;
        Restore(directory, romDirectory, columns, Rows);
        Restore(rowDirectory, romRowDirectory, Rows, columns);
    }

    static void Restore(int current, int original, int lines, int length)
    {
        if (current == original) return;
        for (int col = 0; col < lines; col++)
        {
            int record = col * 4;
            int dest = Graphics.ReadInt32(current + record) & 0x00ffffff;
            if ((dest >> 16) != 0x7e) continue;
            int source = Graphics.ReadInt32(original + record) & 0x00ffffff;
            for (int i = 0; i < length * 2; i++) Bus.Write8(dest + i, Bus.Read8(source + i));
        }
    }

    internal bool SetEntry(int col, int row, int entry)
    {
        if (row >= Rows) return false;
        int record = directory + col * 4;
        int address = Graphics.ReadInt32(record) & 0x00ffffff;
        int cell = address + row * 2;
        if ((Bus.Read8(cell) | (Bus.Read8(cell + 1) << 8)) == entry) return false;
        if (directory == romDirectory) directory = CopyDirectory(romDirectory, new int[columns]);
        WriteEntry(directory, col, Rows, row, entry);
        if (romRowDirectory != 0)
        {
            if (rowDirectory == romRowDirectory) rowDirectory = CopyDirectory(romRowDirectory, new int[Rows]);
            WriteEntry(rowDirectory, row, columns, col, entry);
        }
        return col >= first && col < end && (Rows <= 32 || (row >= top && row < bottom));
    }

    static void WriteEntry(int table, int line, int length, int offset, int entry)
    {
        int record = table + line * 4;
        int source = Graphics.ReadInt32(record) & 0x00ffffff;
        int address = source;
        if ((source >> 16) != 0x7e)
        {
            address = CopyColumn(source, new ushort[length]);
            Bus.Write8(record, address);
            Bus.Write8(record + 1, address >> 8);
            Bus.Write8(record + 2, address >> 16);
        }
        int cell = address + offset * 2;
        Bus.Write8(cell, entry);
        Bus.Write8(cell + 1, entry >> 8);
    }

    // The returned bus address points to the payload in the non-moving SNES heap.
    static int CopyColumn(int source, ushort[] destination) => throw new System.PlatformNotSupportedException();
    static int CopyDirectory(int source, int[] destination) => throw new System.PlatformNotSupportedException();
}
