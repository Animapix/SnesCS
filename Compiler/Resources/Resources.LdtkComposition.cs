// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;

sealed partial class Resources
{
    readonly record struct PaintedPixel(int Color, int Layer);

    int ImportLayerGroup(string file, JsonElement root, JsonElement level, JsonElement layers, string selection, string key)
    {
        string[] parts = selection.Split(':', 2);
        if (parts[0] == "TagGrid") return PackTagGrid(root, layers, parts[1], key);
        if (parts[0] == "IntGrid")
        {
            var layer = Named(layers, "__identifier", parts[1]);
            if (layer.GetProperty("__type").GetString() != "IntGrid")
                throw new InvalidDataException("Expected an IntGrid layer.");
            int cols = Number(layer, "__cWid"), rows = Number(layer, "__cHei");
            int[] values = layer.GetProperty("intGridCsv").EnumerateArray().Select(v => v.GetInt32()).ToArray();
            if (cols <= 0 || rows <= 0 || cols > 1024 || rows > 1024 || values.Length != cols * rows ||
                values.Any(v => v < 0 || v > ushort.MaxValue))
                throw new InvalidDataException("Invalid IntGrid dimensions or values (expected 0..65535).");
            // Older minimal exports still support cell reads without pixel metadata.
            int cellSize = layer.TryGetProperty("__gridSize", out var gridSize) ? gridSize.GetInt32() : 0;
            bool wide = values.Any(v => v > 255);
            return Add(key, PackInt32s([PackRows(key, values, rows, cols, wide), cols, rows, wide ? 2 : 1, cellSize, 0, 11]));
        }

        int bg = parts[0] switch { "BG1" => 1, "BG2" => 2, "BG3" => 3,
            _ => throw new InvalidDataException("Expected BG1:, BG2:, BG3:, IntGrid: or TagGrid:.") };
        var requested = parts[1].Split(',').Select(s => s.Trim()).ToArray();
        var remaining = requested.ToHashSet(StringComparer.Ordinal);
        if (remaining.Count != requested.Length || remaining.Contains(""))
            throw new InvalidDataException("Specify distinct layer identifiers.");
        int w = Number(level, "pxWid"), h = Number(level, "pxHei");
        if (w < 1 || h < 1 || w > 8192 || h > 8192)
            throw new InvalidDataException("Expected level dimensions between 1 and 8192 pixels.");
        int cols8 = Math.Max(32, (w + 7) / 8), rows8 = Math.Max(28, (h + 7) / 8);
        var cells = new PaintedPixel[cols8 * rows8][];
        var sources = new List<string>();
        var images = new Dictionary<string, Images.Pixels>();
        // LDtk lists the front layer first; paint from the back toward the viewer.
        foreach (var layer in layers.EnumerateArray().Reverse())
        {
            string name = layer.GetProperty("__identifier").GetString()!;
            if (!remaining.Remove(name)) continue;
            string field = layer.GetProperty("__type").GetString() switch {
                "Tiles" => "gridTiles", "IntGrid" or "AutoLayer" => "autoLayerTiles",
                _ => throw new InvalidDataException($"{name}: expected a visual tile layer.") };
            var tiles = layer.GetProperty(field);
            if (tiles.GetArrayLength() == 0) continue;
            if (layer.TryGetProperty("__opacity", out var opacity) && opacity.GetDouble() != 1)
                throw new InvalidDataException($"{name}: partial layer opacity is unsupported.");
            int uid = Number(layer, "__tilesetDefUid");
            var atlas = root.GetProperty("defs").GetProperty("tilesets").EnumerateArray().Single(t => Number(t,"uid") == uid);
            string path = ProjectFile(Path.GetDirectoryName(file)!, atlas.GetProperty("relPath").GetString()!);
            int source = sources.Count;
            sources.Add($"{name} ({atlas.GetProperty("relPath").GetString()})");
            if (!images.TryGetValue(path, out var image)) images[path] = image = Images.ReadPixels(path, 4096 * 4096);
            if (image.Width != Number(atlas,"pxWid") || image.Height != Number(atlas,"pxHei"))
                throw new InvalidDataException($"{name}: refresh the tileset dimensions in LDtk.");
            int size = Number(atlas,"tileGridSize"), dx = Number(layer,"__pxTotalOffsetX"), dy = Number(layer,"__pxTotalOffsetY");
            if (size <= 0 || size != Number(layer,"__gridSize")) throw new InvalidDataException($"{name}: mismatched tile sizes.");
            foreach (var tile in tiles.EnumerateArray())
            {
                var src = tile.GetProperty("src"); var pos = tile.GetProperty("px");
                int sx = src[0].GetInt32(), sy = src[1].GetInt32(), flip = Number(tile,"f");
                int x = checked(pos[0].GetInt32() + dx), y = checked(pos[1].GetInt32() + dy);
                if (sx < 0 || sy < 0 || sx > image.Width-size || sy > image.Height-size || flip is < 0 or > 3)
                    throw new InvalidDataException($"{name}: invalid tileset coordinates or flip at ({x},{y}).");
                if (tile.TryGetProperty("a", out var alpha) && alpha.GetDouble() != 1)
                    throw new InvalidDataException($"{name}: partial tile opacity at ({x},{y}).");
                for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    int px = x+i, py = y+j;
                    if ((uint)px >= w || (uint)py >= h) continue;
                    int color = image.Colors[(sy + ((flip & 2) == 0 ? j : size-1-j)) * image.Width + sx + ((flip & 1) == 0 ? i : size-1-i)];
                    if (color == -1) continue;
                    int index = (py >> 3) * cols8 + (px >> 3);
                    var cell = cells[index] ??= new PaintedPixel[64];
                    cell[(py & 7)*8 + (px & 7)] = new PaintedPixel(color + 1, source);
                }
            }
        }
        if (remaining.Count != 0) throw new InvalidDataException($"Unknown layer(s): {string.Join(", ", remaining)}.");
        return PackComposition(key, bg, w, h, cols8, rows8, cells, sources);
    }

    // Merge tile tags during compilation so collision queries read a single ROM cell.
    int PackTagGrid(JsonElement root, JsonElement layers, string selection, string key)
    {
        string[] parts = selection.Split(':');
        if (parts.Length != 2) throw new InvalidDataException("Expected TagGrid:Layer[,Layer]:Tag[,Tag].");
        var tags = parts[1].Split(',').Select(s => s.Trim()).ToHashSet(StringComparer.Ordinal);
        if (tags.Contains("")) throw new InvalidDataException("Expected a tile tag.");
        var defined = new HashSet<string>();
        int rows = 0, cols = 0, size = 0;
        int[] cells = null;
        foreach (string name in parts[0].Split(','))
        {
            var layer = Named(layers, "__identifier", name.Trim());
            int r = Number(layer, "__cHei"), c = Number(layer, "__cWid"), s = Number(layer, "__gridSize");
            if (r < 1 || r > 1024 || c < 1 || c > 1024 || s <= 0 ||
                Number(layer, "__pxTotalOffsetX") != 0 || Number(layer, "__pxTotalOffsetY") != 0 ||
                (cells != null && (rows != r || cols != c || size != s)))
                throw new InvalidDataException("TagGrid layers need matching dimensions, cell size and zero offsets.");
            rows = r; cols = c; size = s;
            cells ??= new int[rows * cols];
            string tiles = layer.GetProperty("__type").GetString() switch {
                "Tiles" => "gridTiles", "IntGrid" or "AutoLayer" => "autoLayerTiles",
                _ => throw new InvalidDataException("TagGrid requires a tile layer.") };
            var atlas = root.GetProperty("defs").GetProperty("tilesets").EnumerateArray()
                .Single(t => Number(t, "uid") == Number(layer, "__tilesetDefUid"));
            var tagged = new HashSet<int>();
            if (atlas.TryGetProperty("enumTags", out var definitions))
                foreach (var tag in definitions.EnumerateArray())
                {
                    string id = tag.GetProperty("enumValueId").GetString()!;
                    defined.Add(id);
                    if (tags.Contains(id)) tagged.UnionWith(tag.GetProperty("tileIds").EnumerateArray().Select(t => t.GetInt32()));
                }
            var seen = new HashSet<int>();
            foreach (var tile in layer.GetProperty(tiles).EnumerateArray().Reverse())
            {
                var px = tile.GetProperty("px");
                int x = px[0].GetInt32(), y = px[1].GetInt32();
                if (x < 0 || y < 0 || x % s != 0 || y % s != 0 || x/s >= cols || y/s >= rows)
                    throw new InvalidDataException($"Unaligned or out-of-range tile in {name} at ({x}, {y}).");
                int i = y / s * cols + x / s;
                if (seen.Add(i) && tagged.Contains(Number(tile, "t"))) cells[i] = 1;
            }
        }
        if (!tags.IsSubsetOf(defined)) throw new InvalidDataException("Unknown tile tag: " + string.Join(", ", tags.Except(defined)));
        return Add(key, PackInt32s([PackRows(key, cells!, rows, cols, false), cols, rows, 1, size, 0, 11]));
    }

    int PackComposition(string key, int bg, int width, int height, int cols, int rows, PaintedPixel[][] cells, List<string> sources)
    {
        int capacity = bg == 1 ? 511 : 127;
        int first = bg == 3 ? 256 : 0;
        var patterns = new Dictionary<int[], int>(ArrayEqualityComparer.Instance);
        var graphics = new List<int[]> { new int[64] };
        var entries = new int[cells.Length];
        var groupColors = new HashSet<int>();
        for (int i = 0; i < cells.Length; i++)
        {
            var cell = cells[i]?.Select(pixel => pixel.Color).ToArray();
            int slot = 0;
            if (cell != null && !patterns.TryGetValue(cell, out slot))
            {
                int limit = bg == 3 ? 3 : 15;
                var colors = cell.Where(v => v != 0).ToHashSet();
                string Location() => CompositionLocation(bg, i, cols);
                string Contributors() => string.Join(", ", cells[i].Where(p => p.Color != 0)
                    .Select(p => p.Layer).Distinct().Order().Select(layer => sources[layer]));
                if (colors.Any(v => v < 0))
                    throw new InvalidDataException($"{Location()}: partial transparency; use binary PNG transparency. Visible layers: {Contributors()}.");
                if (colors.Count > limit)
                    throw new InvalidDataException($"{Location()}: {colors.Count} visible opaque colors after composition; maximum {limit} per 8x8 cell. Visible layers: {Contributors()}.");
                if (bg != 1)
                {
                    groupColors.UnionWith(colors);
                    if (groupColors.Count > limit)
                        throw new InvalidDataException($"{Location()}: this cell brings the group to {groupColors.Count} opaque colors; maximum {limit} across this BG{bg} group. Visible layers in this cell: {Contributors()}.");
                }
                slot = graphics.Count;
                if (slot > capacity) throw new InvalidDataException($"BG{bg}: more than {capacity} distinct opaque or partially opaque 8x8 characters.");
                patterns.Add(cell, slot);
                graphics.Add(cell);
            }
            entries[i] = ((bg == 1 ? 1 : 2) << 10) | (first + slot);
        }
        byte[] chars;
        byte[] palettes;
        if (bg == 1)
        {
            (chars, palettes) = EncodeTerrainPalettes(graphics, entries, cols);
        }
        else
        {
            int[] pixels = graphics.SelectMany(c => c.Select(v => v-1)).ToArray();
            var packed = Images.Encode(new Images.Pixels(8, graphics.Count*8, pixels));
            chars = bg == 3 ? packed.Tiles.Chunk(32).SelectMany(c => c.Take(16)).ToArray() : packed.Tiles;
            palettes = packed.Palette;
        }

        int colDir = PackEntryLines(key+"/columns", entries, cols, rows, false);
        int rowDir = PackEntryLines(key+"/rows", entries, cols, rows, true);
        return Add(key, PackInt32s([Add(key+"/gfx", chars), chars.Length, Add(key+"/pal", palettes),
            width,height,bg,10,colDir,rowDir,cols,rows, palettes.Length / 32]));
    }

    static string CompositionLocation(int bg, int cell, int columns)
    {
        int x = cell % columns, y = cell / columns;
        return $"BG{bg} cell ({x},{y}), level pixel ({x * 8},{y * 8})";
    }

    // Mode 1 background slots 0 and 2 also supply the SDK's BG3 and BG2 respectively.
    static readonly int[] TerrainPaletteSlots = [1, 3, 4, 5, 6, 7];

    static (byte[] Characters, byte[] Palettes) EncodeTerrainPalettes(List<int[]> graphics, int[] entries, int columns)
    {
        var colors = graphics.Select(tile => tile.Where(v => v != 0).Distinct().ToArray()).ToArray();
        var banks = new List<List<int>> { new() };
        var bankForTile = new int[graphics.Count];
        // Place the least flexible tiles first, preferring a bank that already has their colors.
        foreach (int tile in Enumerable.Range(1, graphics.Count - 1).OrderByDescending(i => colors[i].Length))
        {
            int best = -1, fewestMissing = int.MaxValue;
            for (int i = 0; i < banks.Count; i++)
            {
                int missing = colors[tile].Count(color => !banks[i].Contains(color));
                if (banks[i].Count + missing <= 15 && missing < fewestMissing)
                {
                    best = i;
                    fewestMissing = missing;
                }
            }
            if (best < 0)
            {
                if (banks.Count == TerrainPaletteSlots.Length)
                {
                    int cell = Array.FindIndex(entries, entry => (entry & 1023) == tile);
                    throw new InvalidDataException($"{CompositionLocation(1, cell, columns)}: could not assign the cell to the six available BG1 palettes.");
                }
                best = banks.Count;
                banks.Add(new List<int>());
            }
            bankForTile[tile] = best;
            foreach (int color in colors[tile])
                if (!banks[best].Contains(color)) banks[best].Add(color);
        }

        var characters = new byte[graphics.Count * 32];
        var palettes = new byte[banks.Count * 32];
        for (int bank = 0; bank < banks.Count; bank++)
            for (int i = 0; i < banks[bank].Count; i++)
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(
                    palettes.AsSpan(bank * 32 + (i + 1) * 2), checked((ushort)(banks[bank][i] - 1)));
        for (int tile = 1; tile < graphics.Count; tile++)
        {
            var bank = banks[bankForTile[tile]];
            for (int pixel = 0; pixel < 64; pixel++)
            {
                int color = graphics[tile][pixel];
                if (color == 0) continue;
                int index = bank.IndexOf(color) + 1;
                for (int plane = 0; plane < 4; plane++)
                    if ((index & (1 << plane)) != 0)
                        characters[tile * 32 + (plane / 2) * 16 + (pixel / 8) * 2 + plane % 2] |= (byte)(128 >> (pixel % 8));
            }
        }
        for (int i = 0; i < entries.Length; i++)
        {
            int tile = entries[i] & 1023;
            entries[i] = tile | (TerrainPaletteSlots[bankForTile[tile]] << 10);
        }
        return (characters, palettes);
    }

    sealed class ArrayEqualityComparer : IEqualityComparer<int[]>
    {
        public static readonly ArrayEqualityComparer Instance = new();
        public bool Equals(int[] a, int[] b) => a.AsSpan().SequenceEqual(b);
        public int GetHashCode(int[] value)
        {
            var hash = new HashCode();
            foreach (int pixel in value) hash.Add(pixel);
            return hash.ToHashCode();
        }
    }

    int PackEntryLines(string key, int[] cells, int cols, int rows, bool horizontal)
    {
        int count = horizontal ? rows : cols, length = horizontal ? cols : rows;
        var pointers = new int[count];
        int perBank = 32768 / (length * 2);
        for (int start = 0; start < count; start += perBank)
        {
            int lines = Math.Min(perBank, count-start);
            var data = new byte[lines * length * 2];
            for (int line = 0; line < lines; line++)
            for (int offset = 0; offset < length; offset++)
            {
                int index = horizontal ? (start+line)*cols+offset : offset*cols+start+line;
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan((line*length+offset)*2), (ushort)cells[index]);
            }
            int address = Add(key+"/"+start, data);
            for (int line = 0; line < lines; line++) pointers[start+line] = address + line*length*2;
        }
        return Add(key, PackInt32s(pointers));
    }
}
