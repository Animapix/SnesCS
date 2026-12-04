// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;

sealed partial class Ressources
{
    // A PNG string can be passed through locals or method parameters. Keep its original
    // descriptor and resolve backdrop variants after the compiler knows the reachable API.
    readonly List<(string Name, byte[] Tiles, int Width, Memory<byte> Fields)> backdropCandidates = [];

    public void PrepareBackdrops()
    {
        foreach (var (name, tiles, width, fields) in backdropCandidates)
        {
            var indices = new Dictionary<string, int>();
            var unique = new List<byte[]>();
            var blank = new byte[32];
            indices.Add(Convert.ToHexString(blank), 0);
            unique.Add(blank);
            var map = new byte[2048];
            int columns = width / 8;
            for (int i = 0; i < tiles.Length / 32; i++)
            {
                var tile = tiles.AsSpan(i * 32, 32);
                string key = Convert.ToHexString(tile);
                if (!indices.TryGetValue(key, out int id))
                {
                    id = unique.Count;
                    indices.Add(key, id);
                    unique.Add(tile.ToArray());
                }
                // Both backgrounds use subpalette 2 in their respective color depth.
                for (int x = i % columns; x < 32; x += columns)
                    BinaryPrimitives.WriteUInt16LittleEndian(map.AsSpan((i / columns * 32 + x) * 2), (ushort)(id | (2 << 10)));
            }
            if (unique.Count > 256) continue;
            var packed = unique.SelectMany(tile => tile).ToArray();
            int four = Add("$backdrop4/" + name, packed);
            int two = 0;
            if (unique.All(tile => tile.AsSpan(16).IndexOfAnyExcept((byte)0) < 0))
                two = Add("$backdrop2/" + name, unique.SelectMany(tile => tile.Take(16)).ToArray());
            BinaryPrimitives.WriteInt32LittleEndian(fields.Span, four);
            BinaryPrimitives.WriteInt32LittleEndian(fields.Span[4..], two);
            BinaryPrimitives.WriteInt32LittleEndian(fields.Span[8..], unique.Count);
            BinaryPrimitives.WriteInt32LittleEndian(fields.Span[12..], Add("$backdropMap/" + name, map));
        }
    }
}
