// SPDX-License-Identifier: MPL-2.0
using System.Text;

sealed partial class Resources
{
    readonly Dictionary<Rune, byte> glyphs;

    static Dictionary<Rune, byte> ReadGlyphs(string path)
    {
        var result = new Dictionary<Rune, byte>();
        if (!File.Exists(path))
        {
            for (int c = 32; c <= 126; c++) result.Add(new Rune(c), (byte)c);
            return result;
        }

        string layout = string.Concat(File.ReadAllLines(path)).Normalize();
        foreach (Rune rune in layout.EnumerateRunes())
        {
            if (result.Count >= 96 || Rune.IsControl(rune) || !result.TryAdd(rune, (byte)(32 + result.Count)))
                throw new InvalidDataException($"{path}: expected 96 distinct printable glyphs in tile order.");
        }
        if (result.Count != 96)
            throw new InvalidDataException($"{path}: expected 96 glyphs, found {result.Count}.");
        foreach (char c in " #-0123456789?")
            if (!result.TryGetValue(new Rune(c), out byte code) || code != c)
                throw new InvalidDataException($"{path}: '{c}' must occupy tile {c - 32}.");
        return result;
    }

    byte[] EncodeDisplayText(string value)
    {
        var bytes = new List<byte>(value.Length + 1);
        foreach (Rune rune in value.Normalize().EnumerateRunes())
            bytes.Add(rune.Value is 0 or 10 or 13 ? (byte)rune.Value :
                glyphs.GetValueOrDefault(rune, (byte)'?'));
        bytes.Add(0);
        return bytes.ToArray();
    }
}
