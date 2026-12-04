// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;

sealed partial class Ressources
{
    // Each directory entry stores name, type, element count and pointer.
    // Scalars point directly to their payload. Arrays point to a table of payload pointers (zero for null).
    int PackEntityFields(JsonElement entity, string key)
    {
        if (!entity.TryGetProperty("fieldInstances", out var fields)) return 0;
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var field in fields.EnumerateArray())
        {
            string name = field.GetProperty("__identifier").GetString()!;
            string type = field.GetProperty("__type").GetString()!;
            bool array = type.StartsWith("Array<") && type.EndsWith('>');
            string element = array ? type[6..^1] : type;
            int kind = element switch {
                "Int" => 1, "Bool" => 2, "Float" => 3, "String" or "Multilines" => 4,
                "Color" => 5, "FilePath" => 6, "Point" => 7, "Tile" => 8, "EntityRef" => 9,
                _ when element.StartsWith("LocalEnum.") || element.StartsWith("ExternEnum.") => 10,
                _ => throw new InvalidDataException($"Unsupported LDtk field {name}: {type}.")
            };
            var value = field.GetProperty("__value");
            string prefix = key + "/" + buffer.Position;
            int address = 0, count = 0;
            if (value.ValueKind != JsonValueKind.Null)
            {
                if (array)
                {
                    using var pointers = new MemoryStream();
                    using var entries = new BinaryWriter(pointers);
                    foreach (var item in value.EnumerateArray())
                        entries.Write(PackFieldValue(prefix + "/" + count++, kind, item));
                    if (count > 0) address = Add(prefix, pointers.ToArray());
                }
                else
                {
                    count = 1;
                    address = PackFieldValue(prefix, kind, value);
                }
            }
            writer.Write(TextLiteral(name));
            writer.Write(array ? kind + 128 : kind);
            writer.Write(count);
            writer.Write(address);
        }
        if (buffer.Length == 0) return 0;
        writer.Write(0);
        return Add(key, buffer.ToArray());
    }

    int PackFieldValue(string key, int kind, JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Null) return 0;
        using var bytes = new MemoryStream();
        using var w = new BinaryWriter(bytes);
        switch (kind)
        {
            case 1: w.Write(v.GetInt32()); break;
            case 2: w.Write(v.GetBoolean() ? 1 : 0); break;
            case 3:
                float number = v.GetSingle();
                if (!float.IsFinite(number)) throw new InvalidDataException($"Float exceeds binary32 range: {key}");
                w.Write(BitConverter.SingleToInt32Bits(number));
                double fixedValue = Math.Round((double)number * 65536);
                bool fits = fixedValue >= int.MinValue && fixedValue <= int.MaxValue;
                w.Write(fits ? 1 : 0);
                w.Write(fits ? (int)fixedValue : 0);
                break;
            case 4: case 6: case 10:
                return TextLiteral(v.GetString()!);
            case 5: w.Write(Convert.ToInt32(v.GetString()![1..], 16)); break;
            case 7: w.Write(Number(v,"cx")); w.Write(Number(v,"cy")); break;
            case 8:
                foreach (string part in new[] {"tilesetUid","x","y","w","h"}) w.Write(Number(v,part));
                break;
            case 9:
                foreach (string part in new[] {"entityIid","layerIid","levelIid","worldIid"})
                    w.Write(TextLiteral(v.GetProperty(part).GetString()!));
                break;
        }
        return Add(key, bytes.ToArray());
    }
}
