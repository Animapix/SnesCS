// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;

// Optional Tiled import. Reads one tile layer of a finite orthogonal map saved as JSON (.tmj) and packs it with the
// LDtk layer packer, so TiledLayer reads the same ROM layout as LdtkLayer. Anything outside this subset stops the build with its reason.
sealed partial class Resources
{
    const uint TiledFlipX = 0x80000000, TiledFlipY = 0x40000000, TiledDiagonal = 0x20000000, TiledHexagonal = 0x10000000;

    int ImportTiled(string reference)
    {
        if (ldtkLayers.TryGetValue(reference, out int address)) return address;
        try
        {
            if (reference.Contains(".tmx#", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Tiled XML maps (.tmx) are not imported. Save the map as JSON (.tmj) in Tiled.");
            int separator = reference.IndexOf(".tmj#", StringComparison.OrdinalIgnoreCase) + 4;
            string layerName = reference[(separator + 1)..];
            if (string.IsNullOrWhiteSpace(layerName) || layerName.Contains('/'))
                throw new InvalidDataException("Expected map.tmj#Layer, with a top-level tile layer.");
            string file = ProjectFile(projectDirectory, reference[..separator]);
            using var json = JsonDocument.Parse(File.ReadAllBytes(file));
            var map = json.RootElement;
            string orientation = map.TryGetProperty("orientation", out var o) ? o.GetString() ?? "" : "";
            if (orientation != "orthogonal")
                throw new InvalidDataException($"Only orthogonal Tiled maps are imported, not '{orientation}'.");
            if (map.TryGetProperty("infinite", out var infinite) && infinite.GetBoolean())
                throw new InvalidDataException("Infinite Tiled maps are not imported. Uncheck Infinite in the map properties.");
            int size = Number(map, "tilewidth"), rows = Number(map, "height"), cols = Number(map, "width");
            if (Number(map, "tileheight") != size || size is not (8 or 16))
                throw new InvalidDataException("Use square 8 or 16 pixel tiles.");
            if (rows < 1 || cols < 1 || rows > 8192 / size || cols > 8192 / size)
                throw new InvalidDataException("Use a map up to 8192 pixels on each axis (subject to cartridge capacity).");

            JsonElement layer = default;
            bool found = false;
            foreach (var item in map.GetProperty("layers").EnumerateArray())
                if (item.GetProperty("name").GetString() == layerName) { layer = item; found = true; break; }
            if (!found) throw new InvalidDataException($"Could not find the top-level layer '{layerName}'. Check its name in Tiled.");
            if (layer.GetProperty("type").GetString() != "tilelayer")
                throw new InvalidDataException("Expected a tile layer.");
            if (Number(layer, "width") != cols || Number(layer, "height") != rows)
                throw new InvalidDataException("The tile layer must have the size of the map.");
            if (Optional(layer, "offsetx") != 0 || Optional(layer, "offsety") != 0)
                throw new InvalidDataException("Tile layer offsets must be zero.");
            if (layer.TryGetProperty("opacity", out var opacity) && opacity.GetDouble() != 1)
                throw new InvalidDataException("The tile layer must be fully opaque.");
            uint[] gids = TiledData(layer, rows * cols);

            var tilesets = map.GetProperty("tilesets").EnumerateArray().ToList();
            if (tilesets.Any(t => t.TryGetProperty("source", out _)))
                throw new InvalidDataException("External tilesets (.tsj, .tsx) are not imported. Embed the tileset in the map.");
            if (tilesets.Count == 0) throw new InvalidDataException("The map has no tileset.");
            // The tileset of a global ID is the one with the highest firstgid not above it.
            JsonElement TilesetOf(uint gid) => tilesets.Where(t => Number(t, "firstgid") <= gid)
                .OrderByDescending(t => Number(t, "firstgid")).FirstOrDefault();
            uint firstUsed = gids.Where(g => g != 0).Select(g => g & 0x0fffffff).DefaultIfEmpty(1u).First();
            var tileset = TilesetOf(firstUsed);
            if (tileset.ValueKind != JsonValueKind.Object) throw new InvalidDataException("The layer uses a tile outside every tileset.");
            int first = Number(tileset, "firstgid");
            if (!tileset.TryGetProperty("image", out var imageName))
                throw new InvalidDataException("Image collection tilesets are not imported. Use a tileset based on one PNG.");
            int width = Number(tileset, "imagewidth"), height = Number(tileset, "imageheight");
            if (Number(tileset, "tilewidth") != size || Number(tileset, "tileheight") != size ||
                Optional(tileset, "margin") != 0 || Optional(tileset, "spacing") != 0 ||
                width <= 0 || height <= 0 || width % size != 0 || height % size != 0 || Number(tileset, "columns") != width / size)
                throw new InvalidDataException("Expected an aligned tileset of map-sized tiles without margin or spacing.");
            string png = ProjectFile(Path.GetDirectoryName(file)!, imageName.GetString()!);
            if (!png.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected a PNG tileset.");
            var image = Images.ReadPixels(png, 4096 * 4096);
            if (image.Width != width || image.Height != height)
                throw new InvalidDataException("Tileset dimensions changed. Reload the image in Tiled.");
            int tileCount = (width / size) * (height / size);

            var cells = new int[rows * cols];
            var flips = new byte[(cells.Length + 3) / 4];
            for (int i = 0; i < cells.Length; i++)
            {
                uint gid = gids[i];
                if (gid == 0) continue;
                int x = i % cols * size, y = i / cols * size;
                if ((gid & TiledDiagonal) != 0)
                    throw new InvalidDataException($"Rotated tile at ({x}, {y}). The Super NES flips tiles but cannot rotate them.");
                if ((gid & TiledHexagonal) != 0)
                    throw new InvalidDataException($"Hexagonal rotation flag at ({x}, {y}).");
                long id = (gid & 0x0fffffff) - (long)first;
                if (id < 0 || id >= tileCount || Number(TilesetOf(gid & 0x0fffffff), "firstgid") != first)
                    throw new InvalidDataException($"Tile at ({x}, {y}) comes from another tileset. Use one tileset per layer.");
                cells[i] = (int)id + 1;
                int flip = ((gid & TiledFlipX) != 0 ? 1 : 0) | ((gid & TiledFlipY) != 0 ? 2 : 0);
                flips[i >> 2] |= (byte)(flip << ((i & 3) * 2));
            }
            address = PackTileLayer("$ldtk/" + ldtkLayers.Count, image, size, rows, cols, tileCount, cells, flips, TiledTags(tileset));
            ldtkLayers.Add(reference, address);
            return address;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or KeyNotFoundException or InvalidDataException or FormatException or ArgumentException)
        {
            throw new InvalidDataException($"{reference}: {ex.Message}", ex);
        }
    }

    static int Optional(JsonElement item, string key) => item.TryGetProperty(key, out var value) ? value.GetInt32() : 0;

    // Global tile IDs in row order, from a JSON array (CSV in Tiled) or uncompressed Base64.
    static uint[] TiledData(JsonElement layer, int count)
    {
        string encoding = layer.TryGetProperty("encoding", out var e) ? e.GetString() ?? "csv" : "csv";
        if (layer.TryGetProperty("compression", out var c) && !string.IsNullOrEmpty(c.GetString()))
            throw new InvalidDataException($"Compressed tile layer data ({c.GetString()}) is not imported. Choose CSV or uncompressed Base64.");
        var data = layer.GetProperty("data");
        uint[] gids;
        if (encoding == "csv")
        {
            if (data.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Expected the tile layer data as an array.");
            gids = data.EnumerateArray().Select(v => v.GetUInt32()).ToArray();
        }
        else if (encoding == "base64")
        {
            var bytes = Convert.FromBase64String(data.GetString()!);
            if (bytes.Length % 4 != 0) throw new InvalidDataException("Base64 tile layer data must hold 4 bytes per cell.");
            gids = new uint[bytes.Length / 4];
            for (int i = 0; i < gids.Length; i++) gids[i] = BitConverter.ToUInt32(bytes, i * 4);
        }
        else throw new InvalidDataException($"Unknown tile layer encoding '{encoding}'.");
        if (gids.Length != count) throw new InvalidDataException($"The tile layer holds {gids.Length} cells instead of {count}.");
        return gids;
    }

    // A tag is a bool tile property set to true, or the class of the tile ("type" before Tiled 1.9).
    static IEnumerable<(string Name, int[] Ids)> TiledTags(JsonElement tileset)
    {
        var tags = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        if (!tileset.TryGetProperty("tiles", out var tiles)) return [];
        foreach (var tile in tiles.EnumerateArray())
        {
            int id = Number(tile, "id");
            void Tag(string name)
            {
                if (!tags.TryGetValue(name, out var ids)) tags.Add(name, ids = []);
                if (!ids.Contains(id)) ids.Add(id);
            }
            foreach (string field in new[] { "type", "class" })
                if (tile.TryGetProperty(field, out var kind) && !string.IsNullOrEmpty(kind.GetString())) Tag(kind.GetString()!);
            if (tile.TryGetProperty("properties", out var properties))
                foreach (var property in properties.EnumerateArray())
                    if (property.TryGetProperty("type", out var type) && type.GetString() == "bool" &&
                        property.GetProperty("value").GetBoolean())
                        Tag(property.GetProperty("name").GetString()!);
        }
        return tags.Select(pair => (pair.Key, pair.Value.ToArray())).ToList();
    }
}
