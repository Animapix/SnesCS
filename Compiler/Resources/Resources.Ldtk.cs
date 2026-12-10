// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;

sealed partial class Resources
{
    readonly Dictionary<string, int> ldtkLayers = new(StringComparer.Ordinal);

    string ProjectFile(string directory, string relative)
    {
        if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative))
            throw new InvalidDataException("Expected a project-relative resource path.");
        string file = Path.GetFullPath(relative, directory);
        string key = Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
        if (key == ".." || key.StartsWith("../") || Path.IsPathRooted(key))
            throw new InvalidDataException($"Resource outside the game project: {relative}");
        return file;
    }

    int ImportLdtk(string reference)
    {
        if (ldtkLayers.TryGetValue(reference, out int address)) return address;
        try
        {
            int separator = reference.IndexOf(".ldtk#", StringComparison.OrdinalIgnoreCase) + 5;
            string[] names = reference[(separator + 1)..].Split('/');
            if (names.Length > 2 || names.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Expected project.ldtk#Level or project.ldtk#Level/Layer.");
            string file = ProjectFile(projectDirectory, reference[..separator]);
            using var json = JsonDocument.Parse(File.ReadAllBytes(file));
            var root = json.RootElement;
            var level = Named(root.GetProperty("levels"), "identifier", names[0]);
            var layers = level.GetProperty("layerInstances");
            if (layers.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Save levels inside the LDtk project for this importer.");
            if (names.Length == 1)
            {
                address = PackEntities(layers, "$ldtk/" + ldtkLayers.Count);
                ldtkLayers.Add(reference, address);
                return address;
            }
            if (names[1].Contains(':'))
            {
                string groupKey = "$ldtk/" + ldtkLayers.Count;
                address = ImportLayerGroup(file, root, level, layers, names[1], groupKey);
                ldtkLayers.Add(reference, address);
                return address;
            }
            var layer = Named(layers, "__identifier", names[1]);
            string tilesField = layer.GetProperty("__type").GetString() switch
            {
                "Tiles" => "gridTiles",
                "IntGrid" or "AutoLayer" => "autoLayerTiles",
                _ => throw new InvalidDataException("Expected a Tiles, IntGrid or AutoLayer tile layer.")
            };
            int size = Number(layer, "__gridSize"), rows = Number(layer, "__cHei"), cols = Number(layer, "__cWid");
            if (size is not (8 or 16) || rows < 1 || cols < 1 || rows > 8192 / size || cols > 8192 / size)
                throw new InvalidDataException("Use 8 or 16 pixel tiles in a map up to 8192 pixels on each axis (subject to cartridge capacity).");
            if (Number(layer, "__pxTotalOffsetX") != 0 || Number(layer, "__pxTotalOffsetY") != 0)
                throw new InvalidDataException("Tile layer offsets must be zero.");

            if (!layer.TryGetProperty("__tilesetDefUid", out var tilesetUid) || tilesetUid.ValueKind != JsonValueKind.Number)
                throw new InvalidDataException("Assign a tileset to the layer in LDtk before importing its tiles.");
            var atlas = root.GetProperty("defs").GetProperty("tilesets").EnumerateArray()
                .Single(t => Number(t, "uid") == tilesetUid.GetInt32());
            int width = Number(atlas, "pxWid"), height = Number(atlas, "pxHei");
            if (Number(atlas, "padding") != 0 || Number(atlas, "spacing") != 0 ||
                Number(atlas, "tileGridSize") != size || width <= 0 || height <= 0 ||
                width % size != 0 || height % size != 0)
                throw new InvalidDataException("Expected an aligned atlas without spacing or padding.");
            string png = ProjectFile(Path.GetDirectoryName(file)!, atlas.GetProperty("relPath").GetString()!);
            if (!png.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected a PNG tileset.");
            var image = Images.ReadPixels(png, 4096 * 4096);
            if (image.Width != width || image.Height != height)
                throw new InvalidDataException("Tileset dimensions changed. Refresh the PNG in LDtk.");
            int tileCount = (width / size) * (height / size);
            var cells = new int[rows * cols];
            var flips = new byte[(cells.Length + 3) / 4];
            // LDtk stores tiles in drawing order. Keep the top tile and check that
            // no tile below it contributes pixels that a single BG1 entry would lose.
            foreach (var tile in layer.GetProperty(tilesField).EnumerateArray().Reverse())
            {
                var px = tile.GetProperty("px");
                int x = px[0].GetInt32(), y = px[1].GetInt32(), id = Number(tile, "t");
                if (x < 0 || y < 0 || x >= cols * size || y >= rows * size || x % size != 0 || y % size != 0 ||
                    id < 0 || id >= tileCount)
                    throw new InvalidDataException($"Invalid position or tile ID at ({x}, {y}).");
                int index = (y / size) * cols + x / size;
                int flip = Number(tile, "f");
                if (flip is < 0 or > 3)
                    throw new InvalidDataException($"Invalid tile flip flags at ({x}, {y}).");
                if (tile.TryGetProperty("a", out var alpha) && alpha.GetDouble() != 1)
                    throw new InvalidDataException($"Translucent tile at ({x}, {y}).");
                if (cells[index] != 0)
                {
                    if (!CoversTile(image, size, id, flip, cells[index] - 1, TileFlip(flips, index)))
                        throw new InvalidDataException($"Two tiles contribute visible pixels at ({x}, {y}). This BG1 importer supports one visible tile per cell.");
                    continue;
                }
                cells[index] = id + 1;
                flips[index >> 2] |= (byte)(flip << ((index & 3) * 2));
            }
            address = PackTileLayer("$ldtk/" + ldtkLayers.Count, image, size, rows, cols, tileCount, cells, flips, LdtkTags(atlas));
            ldtkLayers.Add(reference, address);
            return address;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or KeyNotFoundException or InvalidDataException or FormatException or ArgumentException)
        {
            throw new InvalidDataException($"{reference}: {ex.Message}", ex);
        }
    }

    static IEnumerable<(string Name, int[] Ids)> LdtkTags(JsonElement atlas) =>
        atlas.TryGetProperty("enumTags", out var tags)
            ? tags.EnumerateArray().Select(tag => (tag.GetProperty("enumValueId").GetString()!,
                tag.GetProperty("tileIds").EnumerateArray().Select(item => item.GetInt32()).ToArray())).ToList()
            : [];

    // Packs one BG1 tile layer: cells hold atlas IDs plus 1 (0 = empty), flips two bits per cell (bit 0 horizontal,
    // bit 1 vertical). LDtk and Tiled maps both end here, so LdtkLayer reads the same ROM layout for each.
    int PackTileLayer(string key, Images.Pixels image, int size, int rows, int cols, int tileCount, int[] cells, byte[] flips,
        IEnumerable<(string Name, int[] Ids)> tagSets)
    {
        int[] usedIds = cells.Where(id => id != 0).Distinct().Order().ToArray();
        int capacity = size == 16 ? 96 : 416;
        if (usedIds.Length > capacity)
            throw new InvalidDataException($"BG1 can load {capacity} distinct {size}x{size} tiles. This layer uses {usedIds.Length}.");
        var slots = usedIds.Select((id, i) => (id, slot: i + 1)).ToDictionary(pair => pair.id, pair => pair.slot);
        for (int i = 0; i < cells.Length; i++)
            if (cells[i] != 0) cells[i] = slots[cells[i]];
        int originalIds = Add(key + "/ids", PackInt32s(usedIds.Prepend(0)));
        int atlasAddress = PackLayerAtlas(key, image, size, usedIds, originalIds);
        bool wideCells = usedIds.Length > byte.MaxValue;
        int rowTable = PackRows(key, cells, rows, cols, wideCells);
        int columns = rows > 32 || cols * size > 4096 ? PackDisplayLines(key, cells, flips, cols, rows, size, false) : 0;
        int displayRows = rows > 32 ? PackDisplayLines(key, cells, flips, cols, rows, size, true) : 0;
        int flipAddress = columns == 0 && flips.Any(value => value != 0) ? Add(key + "/flips", flips) : 0;
        using var metadata = new MemoryStream();
        using var writer = new BinaryWriter(metadata);
        int tags = PackTags(tagSets, tileCount, slots, key);
        foreach (int value in new[] { originalIds, atlasAddress, rows, cols, size, tags, 4, 4 + (usedIds.Length + 7) / 8, rowTable, columns, flipAddress, wideCells ? 1 : 0, displayRows }) writer.Write(value);
        return Add(key, metadata.ToArray());
    }

    static byte[] PackInt32s(IEnumerable<int> values)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (int value in values) writer.Write(value);
        return buffer.ToArray();
    }

    int PackLayerAtlas(string key, Images.Pixels image, int size, int[] usedIds, int originalIds)
    {
        int width = usedIds.Length * size;
        var pixels = new int[width * size];
        int columns = image.Width / size;
        for (int slot = 0; slot < usedIds.Length; slot++)
        {
            int tile = usedIds[slot] - 1;
            int source = (tile / columns * image.Width + tile % columns) * size;
            for (int y = 0; y < size; y++)
                Array.Copy(image.Colors, source + y * image.Width, pixels, slot * size + y * width, size);
        }
        var packed = Images.Encode(new Images.Pixels(width, size, pixels));
        // This private descriptor uses the regular BG loader's graphics, palette and dimension fields.
        var descriptor = new int[18];
        descriptor[0] = packed.Tiles.Length == 0 ? 0 : Add(key + "/tiles", packed.Tiles);
        descriptor[1] = packed.Tiles.Length;
        descriptor[2] = Add(key + "/palette", packed.Palette);
        descriptor[6] = 8; // Compact LDtk atlas
        descriptor[15] = width;
        descriptor[16] = size;
        descriptor[17] = originalIds;
        return Add(key + "/atlas", PackInt32s(descriptor));
    }

    int PackRows(string key, int[] cells, int rows, int cols, bool wide)
    {
        int stride = cols * (wide ? 2 : 1);
        var pointers = new int[rows];
        // Keep each row in one ROM bank, including full 8192px levels with two-byte cell indices.
        for (int first = 0; first < rows;)
        {
            int count = Math.Min(32768 / stride, rows - first);
            byte[] data = new byte[count * stride];
            for (int i = 0; i < count * cols; i++)
            {
                int slot = cells[first * cols + i];
                if (wide) System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i * 2), (ushort)slot);
                else data[i] = (byte)slot;
            }
            int address = Add(key + "/cells/" + first, data);
            for (int i = 0; i < count; i++) pointers[first + i] = address + i * stride;
            first += count;
        }
        return Add(key + "/rows", PackInt32s(pointers));
    }

    // Each line is a bank-local DMA source. Tall maps use both layouts for contiguous edge transfers.
    int PackDisplayLines(string key, int[] cells, byte[] flips, int cols, int rows, int size, bool horizontal)
    {
        using var pointers = new MemoryStream();
        using var writer = new BinaryWriter(pointers);
        string prefix = horizontal ? "/displayRows" : "/displayCols";
        int lines = horizontal ? rows : cols;
        int length = horizontal ? cols : rows;
        int stride = length * sizeof(ushort);
        for (int first = 0; first < lines;)
        {
            int count = Math.Min(32768 / stride, lines - first);
            byte[] packed = new byte[count * stride];
            for (int line = 0; line < count; line++)
                for (int i = 0; i < length; i++)
                {
                    int cell = horizontal ? (first + line) * cols + i : i * cols + first + line;
                    int index = cells[cell] - 1;
                    if (index < 0) continue;
                    int character = size == 8 ? 96 + index : 128 + (index / 8) * 32 + (index % 8) * 2;
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(
                        packed.AsSpan(line * stride + i * 2), (ushort)(0x0400 | character | (TileFlip(flips, cell) << 14)));
                }
            int address = Add(key + prefix + "/" + first, packed);
            // The horizontal-only streamer programs the full column length from byte four.
            for (int line = 0; line < count; line++) writer.Write((address + line * stride) | (rows <= 32 ? stride << 24 : 0));
            first += count;
        }
        return Add(key + prefix, pointers.ToArray());
    }

    // Entity records contain an interned identifier and the level-local pivot in pixels.
    int PackEntities(JsonElement layers, string key)
    {
        using var records = new MemoryStream();
        using var writer = new BinaryWriter(records);
        foreach (var layer in layers.EnumerateArray())
        {
            if (layer.GetProperty("__type").GetString() != "Entities") continue;
            int dx = Number(layer, "__pxTotalOffsetX"), dy = Number(layer, "__pxTotalOffsetY");
            foreach (var entity in layer.GetProperty("entityInstances").EnumerateArray())
            {
                var px = entity.GetProperty("px");
                writer.Write(Literal(entity.GetProperty("__identifier").GetString()!));
                writer.Write(checked(px[0].GetInt32() + dx));
                writer.Write(checked(px[1].GetInt32() + dy));
                writer.Write(PackEntityFields(entity, key + "/fields/" + records.Position));
                writer.Write(entity.TryGetProperty("iid", out var iid) ? TextLiteral(iid.GetString()!) : 0);
            }
        }
        int count = (int)records.Length / 20;
        int data = count == 0 ? 0 : Add(key + "/entities", records.ToArray());
        using var metadata = new MemoryStream();
        using var descriptor = new BinaryWriter(metadata);
        foreach (int value in new[] { data, count, 0, 0, 0, 0, 5 }) descriptor.Write(value);
        return Add(key, metadata.ToArray());
    }

    static int TileFlip(byte[] flips, int cell) => (flips[cell >> 2] >> ((cell & 3) * 2)) & 3;

    static bool CoversTile(Images.Pixels image, int size, int lower, int lowerFlip, int upper, int upperFlip)
    {
        bool Opaque(int id, int flip, int x, int y)
        {
            if ((flip & 1) != 0) x = size - 1 - x;
            if ((flip & 2) != 0) y = size - 1 - y;
            int px = id % (image.Width / size) * size + x;
            int py = id / (image.Width / size) * size + y;
            return image.Colors[py * image.Width + px] != -1;
        }
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (Opaque(lower, lowerFlip, x, y) && !Opaque(upper, upperFlip, x, y)) return false;
        return true;
    }

    // Each tag record holds its interned name and one bit per atlas tile.
    int PackTags(IEnumerable<(string Name, int[] Ids)> tagSets, int tileCount, Dictionary<int, int> slots, string key)
    {
        var tags = tagSets.ToList();
        if (tags.Count == 0) return 0;
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var tag in tags)
        {
            writer.Write(Literal(tag.Name));
            var bits = new byte[(slots.Count + 7) / 8];
            foreach (int id in tag.Ids)
            {
                if (id < 0 || id >= tileCount) throw new InvalidDataException($"Invalid tagged tile ID: {id}.");
                if (slots.TryGetValue(id + 1, out int slot))
                    bits[(slot - 1) >> 3] |= (byte)(1 << ((slot - 1) & 7));
            }
            writer.Write(bits);
        }
        writer.Write(0);
        return Add(key + "/tags", buffer.ToArray());
    }

    static int Number(JsonElement item, string key) => item.GetProperty(key).GetInt32();

    static JsonElement Named(JsonElement list, string key, string name)
    {
        foreach (var item in list.EnumerateArray())
            if (item.GetProperty(key).GetString() == name) return item;
        throw new InvalidDataException($"Could not find '{name}'. Check the identifier in LDtk.");
    }
}
