// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;

sealed partial class Ressources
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
            var layer = Named(layers, "__identifier", names[1]);
            if (layer.GetProperty("__type").GetString() != "Tiles")
                throw new InvalidDataException("Expected a manually painted Tiles layer.");
            int size = Number(layer, "__gridSize"), rows = Number(layer, "__cHei"), cols = Number(layer, "__cWid");
            if (size is not (8 or 16) || rows < 1 || cols < 1 || rows > 256 / size || cols > 8192 / size)
                throw new InvalidDataException("Use 8 or 16 pixel tiles in a map up to 8192 by 256 pixels.");
            if (Number(layer, "__pxTotalOffsetX") != 0 || Number(layer, "__pxTotalOffsetY") != 0)
                throw new InvalidDataException("Tile layer offsets must be zero.");

            var atlas = root.GetProperty("defs").GetProperty("tilesets").EnumerateArray()
                .Single(t => Number(t, "uid") == Number(layer, "__tilesetDefUid"));
            int width = Number(atlas, "pxWid"), height = Number(atlas, "pxHei");
            if (Number(atlas, "padding") != 0 || Number(atlas, "spacing") != 0 ||
                Number(atlas, "tileGridSize") != size || width <= 0 || height <= 0 ||
                width % size != 0 || height % size != 0 || (long)width * height / 64 > (size == 16 ? 384 : 416))
                throw new InvalidDataException("Expected an aligned atlas without spacing or padding that fits BG1.");
            string png = ProjectFile(Path.GetDirectoryName(file)!, atlas.GetProperty("relPath").GetString()!);
            if (!png.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected a PNG tileset.");
            using (var stream = File.OpenRead(png))
            {
                var header = new byte[24];
                stream.ReadExactly(header);
                if (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)) != width ||
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)) != height)
                    throw new InvalidDataException("Tileset dimensions changed. Refresh the PNG in LDtk.");
            }
            int atlasAddress = Adresse(Path.GetRelativePath(projectDirectory, png));
            var cells = new byte[rows * cols];
            byte[] atlasPixels = null;
            foreach (var tile in layer.GetProperty("gridTiles").EnumerateArray())
            {
                var px = tile.GetProperty("px");
                int x = px[0].GetInt32(), y = px[1].GetInt32(), id = Number(tile, "t");
                if (x < 0 || y < 0 || x >= cols * size || y >= rows * size || x % size != 0 || y % size != 0 ||
                    id < 0 || id >= 255 || id >= (width / size) * (height / size))
                    throw new InvalidDataException($"Invalid position or tile ID at ({x}, {y}).");
                int index = (y / size) * cols + x / size;
                if (Number(tile, "f") != 0)
                    throw new InvalidDataException($"Flipped tile at ({x}, {y}).");
                if (tile.TryGetProperty("a", out var alpha) && alpha.GetDouble() != 1)
                    throw new InvalidDataException($"Translucent tile at ({x}, {y}).");
                if (cells[index] != 0)
                {
                    atlasPixels ??= Images.Convertir(png).Tiles;
                    if (!CoversTile(atlasPixels, width, size, cells[index] - 1, id))
                        throw new InvalidDataException($"Two tiles contribute visible pixels at ({x}, {y}). This BG1 importer supports one visible tile per cell.");
                }
                cells[index] = (byte)(id + 1);
            }
            string key = "$ldtk/" + ldtkLayers.Count;
            // A full 1024 x 32 byte layer occupies an entire LoROM bank.
            int data = Add(key + "/cells", cells);
            using var rowIndex = new MemoryStream();
            using var rowWriter = new BinaryWriter(rowIndex);
            for (int row = 0; row < rows; row++) rowWriter.Write(data + row * cols);
            int rowTable = Add(key + "/rows", rowIndex.ToArray());
            int columns = cols * size > 4096 ? PackDisplayColumns(key, cells, cols, rows, size) : 0;
            using var metadata = new MemoryStream();
            using var writer = new BinaryWriter(metadata);
            int tileCount = (width / size) * (height / size);
            int tags = PackTags(atlas, tileCount, key);
            foreach (int value in new[] { data, atlasAddress, rows, cols, size, tags, 4, 4 + (tileCount + 7) / 8, rowTable, columns }) writer.Write(value);
            address = Add(key, metadata.ToArray());
            ldtkLayers.Add(reference, address);
            return address;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or KeyNotFoundException or InvalidDataException or FormatException or ArgumentException)
        {
            throw new InvalidDataException($"{reference}: {ex.Message}", ex);
        }
    }

    // Each column is one bank-local DMA source. Group the payloads to avoid one resource per column.
    int PackDisplayColumns(string key, byte[] cells, int cols, int rows, int size)
    {
        using var pointers = new MemoryStream();
        using var writer = new BinaryWriter(pointers);
        int stride = rows * sizeof(ushort);
        for (int first = 0; first < cols;)
        {
            int count = Math.Min(32768 / stride, cols - first);
            byte[] packed = new byte[count * stride];
            for (int col = 0; col < count; col++)
                for (int row = 0; row < rows; row++)
                {
                    int index = cells[row * cols + first + col] - 1;
                    if (index < 0) continue;
                    int character = size == 8 ? 96 + index : 128 + (index / 8) * 32 + (index % 8) * 2;
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(
                        packed.AsSpan(col * stride + row * 2), (ushort)(0x0400 | character));
                }
            int address = Add(key + "/display/" + first, packed);
            // The fourth descriptor byte programs DAS1L alongside the source bank.
            for (int col = 0; col < count; col++) writer.Write((address + col * stride) | (stride << 24));
            first += count;
        }
        return Add(key + "/columns", pointers.ToArray());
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

    // OR the four SNES bitplanes to get an 8-pixel opacity mask (palette index zero is transparent).
    static bool CoversTile(byte[] pixels, int width, int size, int lower, int upper)
    {
        int Mask(int id, int x, int y)
        {
            int px = id % (width / size) * size + x;
            int py = id / (width / size) * size + y;
            int p = (py / 8 * (width / 8) + px / 8) * 32 + py % 8 * 2;
            return pixels[p] | pixels[p + 1] | pixels[p + 16] | pixels[p + 17];
        }
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x += 8)
                if ((Mask(lower, x, y) & ~Mask(upper, x, y)) != 0) return false;
        return true;
    }

    // Each tag record holds its interned name and one bit per atlas tile.
    int PackTags(JsonElement atlas, int tileCount, string key)
    {
        if (!atlas.TryGetProperty("enumTags", out var tags) || tags.GetArrayLength() == 0) return 0;
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var tag in tags.EnumerateArray())
        {
            writer.Write(Literal(tag.GetProperty("enumValueId").GetString()!));
            var bits = new byte[(tileCount + 7) / 8];
            foreach (var item in tag.GetProperty("tileIds").EnumerateArray())
            {
                int id = item.GetInt32();
                if (id < 0 || id >= tileCount) throw new InvalidDataException($"Invalid tagged tile ID: {id}.");
                bits[id >> 3] |= (byte)(1 << (id & 7));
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
