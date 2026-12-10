// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;

sealed partial class Resources
{
    public int PackedAddress(string path)
    {
        string file = ProjectFile(projectDirectory, path);
        string key = "$packed/" + Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
        if (addresses.TryGetValue(key, out int existing)) return existing;
        byte[] source = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".png" => Images.Convert(file).Tiles,
            ".bin" => File.ReadAllBytes(file),
            _ => throw new InvalidDataException($"{path}: expected a PNG tilesheet or binary VRAM data.")
        };
        if (source.Length == 0 || source.Length > 65536 || (source.Length & 1) != 0)
            throw new InvalidDataException($"{path}: expected an even VRAM size between 2 and 65536 bytes, got {source.Length}.");
        int blocks = (source.Length + 255) / 256;
        using var directory = new MemoryStream();
        using var writer = new BinaryWriter(directory);
        writer.Write(blocks);
        int stored = 4 + blocks * 6;
        for (int i = 0; i < blocks; i++)
        {
            var block = source.AsSpan(i * 256, Math.Min(256, source.Length - i * 256));
            byte[] encoded = EncodeWords(block);
            // A block that saves less than a fifth stays raw: one DMA loads it much faster than its packets.
            bool raw = encoded.Length * 5 > block.Length * 4;
            byte[] payload = raw ? block.ToArray() : encoded;
            writer.Write(Add($"{key}/block/{i}", payload));
            writer.Write((ushort)(payload.Length | (raw ? 0x8000 : 0)));
            stored += payload.Length;
        }
        Console.WriteLine($"{path}: {source.Length} raw bytes, {stored} packed bytes including block directory.");
        return Add(key, directory.ToArray());
    }

    // Packet headers tell the console routine (Native/packed-vram.asm) which code to run,
    // so it never compares counts. Header 0 ends the block. For n words, from 1 to 64:
    //   1-63     CPU literal, n words follow (n <= 63)
    //   64-127   CPU repeat, header 63 + n, one word follows
    //   128-191  DMA literal, header 127 + n, n words follow
    //   192-255  DMA repeat of a word whose two bytes are equal, header 191 + n, one word follows
    // The thresholds compare the CPU cost of each word with the cost of preparing a DMA.
    const int ShortestRepeat = 8, DmaLiteral = 6, DmaRepeat = 24;

    static byte[] EncodeWords(ReadOnlySpan<byte> block)
    {
        using var output = new MemoryStream();
        int cursor = 0;
        while (cursor < block.Length)
        {
            int start = cursor;
            int run = EqualWords(block, cursor);
            if (run >= ShortestRepeat)
            {
                bool equalBytes = block[cursor] == block[cursor + 1];
                for (int left = run; left > 0; )
                {
                    int n = Math.Min(left, 64);
                    bool dma = equalBytes && n >= DmaRepeat;
                    output.WriteByte((byte)((dma ? 191 : 63) + n));
                    output.Write(block.Slice(cursor, 2));
                    left -= n;
                }
                cursor += run * 2;
            }
            else
            {
                cursor += 2;
                while (cursor < block.Length && EqualWords(block, cursor) < ShortestRepeat) cursor += 2;
                for (int at = start; at < cursor; )
                {
                    int words = (cursor - at) / 2;
                    bool dma = words >= DmaLiteral;
                    int n = Math.Min(words, dma ? 64 : 63);
                    output.WriteByte((byte)((dma ? 127 : 0) + n));
                    output.Write(block.Slice(at, n * 2));
                    at += n * 2;
                }
            }
        }
        output.WriteByte(0);
        return output.ToArray();
    }

    static int EqualWords(ReadOnlySpan<byte> block, int start)
    {
        ushort word = BinaryPrimitives.ReadUInt16LittleEndian(block[start..]);
        int end = start + 2;
        while (end < block.Length && BinaryPrimitives.ReadUInt16LittleEndian(block[end..]) == word) end += 2;
        return (end - start) / 2;
    }
}
