// SPDX-License-Identifier: MPL-2.0
sealed partial class Resources
{
    // Packed.Unpack data, expanded by Native/unpack.asm into a byte array in WRAM.
    // Directory: total size (4 bytes), chunk count (2), then per chunk its payload address (4) and raw size (2).
    // Each chunk covers up to 8,192 bytes of the file, so that its payload fits a ROM bank; copies may reach
    // back into earlier chunks, already in the array. Tokens:
    //   0-127    literal, n + 1 bytes follow
    //   128-255  copy of (n & 127) + 3 bytes from the array, at the distance given by the next 16-bit word
    const int UnpackChunk = 8192, ShortestCopy = 3, LongestCopy = 130, LongestLiteral = 128, ChainDepth = 256;

    public int UnpackAddress(string path)
    {
        string file = ProjectFile(projectDirectory, path);
        string key = "$unpack/" + Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
        if (addresses.TryGetValue(key, out int existing)) return existing;
        byte[] source = Path.GetExtension(file).ToLowerInvariant() == ".png" ? Images.Convert(file).Tiles : File.ReadAllBytes(file);
        if (source.Length == 0 || source.Length > 65535)
            throw new InvalidDataException($"{path}: Packed.Unpack needs a file of 1 to 65,535 bytes, got {source.Length}.");
        int chunks = (source.Length + UnpackChunk - 1) / UnpackChunk;
        using var directory = new MemoryStream();
        using var writer = new BinaryWriter(directory);
        writer.Write(source.Length);
        writer.Write((ushort)chunks);
        int stored = 6 + chunks * 6;
        var finder = new CopyFinder(source);
        for (int i = 0; i < chunks; i++)
        {
            int start = i * UnpackChunk, end = Math.Min(source.Length, start + UnpackChunk);
            byte[] payload = EncodeChunk(source, start, end, finder);
            writer.Write(Add($"{key}/chunk/{i}", payload));
            writer.Write((ushort)(end - start));
            stored += payload.Length;
        }
        Console.WriteLine($"{path}: {source.Length} raw bytes, {stored} packed bytes including directory.");
        return Add(key, directory.ToArray());
    }

    static byte[] EncodeChunk(byte[] data, int start, int end, CopyFinder finder)
    {
        using var output = new MemoryStream();
        int literal = start;
        int cursor = start;
        void FlushLiterals(int upTo)
        {
            while (literal < upTo)
            {
                int n = Math.Min(LongestLiteral, upTo - literal);
                output.WriteByte((byte)(n - 1));
                output.Write(data, literal, n);
                literal += n;
            }
        }
        while (cursor < end)
        {
            var (length, distance) = finder.Longest(cursor, Math.Min(LongestCopy, end - cursor));
            if (length >= ShortestCopy)
            {
                FlushLiterals(cursor);
                output.WriteByte((byte)(128 + length - ShortestCopy));
                output.WriteByte((byte)distance);
                output.WriteByte((byte)(distance >> 8));
                for (int k = 0; k < length; k++) finder.Insert(cursor + k);
                cursor += length;
                literal = cursor;
            }
            else
            {
                finder.Insert(cursor);
                cursor++;
            }
        }
        FlushLiterals(end);
        return output.ToArray();
    }

    // Hash chains over three-byte sequences of the whole file.
    sealed class CopyFinder(byte[] data)
    {
        readonly int[] head = Enumerable.Repeat(-1, 1 << 16).ToArray();
        readonly int[] previous = new int[data.Length];
        int inserted;

        int Hash(int at) => (data[at] << 8 ^ data[at + 1] << 4 ^ data[at + 2]) & 0xffff;

        public void Insert(int at)
        {
            // Positions are inserted in order; earlier ones may have been skipped by a copy.
            for (; inserted <= at; inserted++)
            {
                if (inserted + 2 >= data.Length) { previous[inserted] = -1; continue; }
                int h = Hash(inserted);
                previous[inserted] = head[h];
                head[h] = inserted;
            }
        }

        public (int Length, int Distance) Longest(int at, int limit)
        {
            if (limit < ShortestCopy || at + 2 >= data.Length) return (0, 0);
            int best = 0, bestDistance = 0, depth = 0;
            for (int p = head[Hash(at)]; p >= 0 && depth < ChainDepth; p = previous[p], depth++)
            {
                int distance = at - p;
                if (distance > 65535) break;
                if (distance <= 0) continue;
                int n = 0;
                while (n < limit && data[p + n] == data[at + n]) n++;
                if (n > best) { best = n; bestDistance = distance; if (n == limit) break; }
            }
            return (best, bestDistance);
        }
    }
}
