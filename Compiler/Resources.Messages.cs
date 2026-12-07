// SPDX-License-Identifier: MPL-2.0
#nullable enable
using System.Text.Json;

sealed partial class Resources
{
    // Each directory row holds an interned identifier and a 24-bit ROM address
    // in two little-endian 32-bit words. Sorting by descriptor enables binary lookup.
    int ImportMessages(string path)
    {
        string prefix = "$messages/" + path;
        if (addresses.TryGetValue(prefix, out int cached)) return cached;
        using var json = JsonDocument.Parse(File.ReadAllBytes(ProjectFile(projectDirectory, path)));
        JsonProperty[] Entries(JsonElement obj, string location)
        {
            if (obj.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"{path}: expected an object at {location}.");
            var rows = obj.EnumerateObject().ToArray();
            if (rows.Length == 0 || rows.Any(p => string.IsNullOrWhiteSpace(p.Name)) ||
                rows.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != rows.Length)
                throw new InvalidDataException($"{path}: expected unique, nonempty identifiers at {location}.");
            return rows;
        }

        int Table(string name, List<(int Key, int Value)> rows)
        {
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            writer.Write(rows.Count);
            foreach (var row in rows.OrderBy(r => r.Key))
            {
                writer.Write(row.Key);
                writer.Write(row.Value);
            }
            return Add(name, buffer.ToArray());
        }

        var languages = new List<(int, int)>();
        HashSet<string>? keys = null;
        foreach (var language in Entries(json.RootElement, "root"))
        {
            var messages = new List<(int, int)>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in Entries(language.Value, language.Name))
            {
                if (entry.Value.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException($"{path}: {language.Name}/{entry.Name} must contain text.");
                names.Add(entry.Name);
                messages.Add((TextLiteral(entry.Name), TextLiteral(entry.Value.GetString()!)));
            }
            if (keys != null && !keys.SetEquals(names))
                throw new InvalidDataException($"{path}: mismatched message identifiers in {language.Name}: {string.Join(", ", keys.Except(names).Concat(names.Except(keys)))}.");
            keys = names;
            languages.Add((TextLiteral(language.Name), Table(prefix + "/" + languages.Count, messages)));
        }
        // Keep a normal-sized resource descriptor for SDK type checks.
        int directory = Table(prefix + "/languages", languages);
        byte[] descriptor = new byte[28];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(descriptor, directory);
        descriptor[24] = 0x4d;
        return Add(prefix, descriptor);
    }
}
