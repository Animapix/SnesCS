// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;

// Shared sprite palettes: [PoseSheet(..., SharedPalette = "name")] sheets and Graphics.LoadSheet(path, size, "name")
// calls of one name get a single 16-color palette, built at compile time from the exact SNES colors of all their PNGs. Index 0 stays transparent. A KeepColorIndexes
// sheet keeps its indexes; the colors of the other sheets take the free indexes, in the order the sheets are declared.
// ReservedColorIndexes keeps indexes out of the allocation, for colors the game writes itself (a flash, color math).
// A KeepColorIndexes sheet may still draw with a reserved index on purpose: its PNG color is the starting color.
sealed partial class Resources
{
    // Source names the API in messages: PoseSheet or LoadSheet.
    sealed record PaletteMember(string File, string Relative, PoseSheetOptions Options, string Source = "PoseSheet");
    sealed record SharedPaletteData(int Address, int[] Colors);

    readonly Dictionary<string, List<PaletteMember>> paletteMembers = new(StringComparer.Ordinal);
    readonly Dictionary<string, SharedPaletteData> sharedPalettes = new(StringComparer.Ordinal);

    // Called for every [PoseSheet] of the game before translation, so that the palette of a group holds the colors
    // of all its sheets, even those translated later or never loaded.
    public void DeclarePoseSheet(string name, PoseSheetOptions options)
    {
        if (string.IsNullOrEmpty(options.SharedPalette)) return;
        var (file, relative) = PoseSheetFile(name);
        if (!paletteMembers.TryGetValue(options.SharedPalette, out var members))
            paletteMembers[options.SharedPalette] = members = [];
        if (!members.Any(m => m.File == file && m.Options.KeepColorIndexes == options.KeepColorIndexes))
            members.Add(new PaletteMember(file, relative, options));
    }

    // Called for every Graphics.LoadSheet(path, frameSize, sharedPalette) of the game before translation. The sheet
    // takes free indexes like a [PoseSheet] without KeepColorIndexes.
    public void DeclareSharedSheet(string name, string group)
    {
        var (file, relative) = SheetFile(name, "LoadSheet");
        if (!paletteMembers.TryGetValue(group, out var members))
            paletteMembers[group] = members = [];
        if (!members.Any(m => m.File == file && !m.Options.KeepColorIndexes))
            members.Add(new PaletteMember(file, relative, new PoseSheetOptions(0, 0, 0, false, 0, "", SharedPalette: group), "LoadSheet"));
    }

    // Descriptor of a LoadSheet PNG in the shared palette of its group, the same layout as an ordinary PNG.
    public int SharedSheet(string name, string group)
    {
        var (file, relative) = SheetFile(name, "LoadSheet");
        string key = $"$shared/{group}/{relative}";
        if (addresses.TryGetValue(key, out int known)) return known;
        var palette = SharedPalette(group);
        try { return LoadPng(file, key, palette); }
        catch (InvalidDataException e) { throw new InvalidDataException($"{relative}: LoadSheet: {e.Message}", e); }
    }

    static (byte[] Tiles, byte[] Palette, int Width, int Height) MappedPng(string file, SharedPaletteData palette)
    {
        var pixels = Images.ReadPixels(file, 65536);
        var tiles = Images.EncodeMapped(pixels, color => Array.IndexOf(palette.Colors, color, 1));
        return (tiles, null, pixels.Width, pixels.Height);
    }

    SharedPaletteData SharedPalette(string name)
    {
        if (sharedPalettes.TryGetValue(name, out var known)) return known;
        string group = $"shared palette \"{name}\"";
        var members = paletteMembers.GetValueOrDefault(name) ?? [];
        var reserved = new bool[16];
        foreach (var member in members)
            foreach (int index in ParseColorIndexes(member.Options.ReservedColorIndexes, $"{member.Relative}: ReservedColorIndexes"))
                reserved[index] = true;

        var colors = Enumerable.Repeat(-1, 16).ToArray();
        var owners = new string[16];
        var images = members.Select(m => Images.ReadPixels(m.File, 1 << 20)).ToList();
        // Fixed indexes first: they cannot move.
        for (int i = 0; i < members.Count; i++)
        {
            if (!members[i].Options.KeepColorIndexes) continue;
            var image = images[i];
            try { Images.EncodeIndexes(image); }
            catch (InvalidDataException e) { throw new InvalidDataException($"{members[i].Relative}: {members[i].Source}: {e.Message}", e); }
            for (int p = 0; p < image.Colors.Length; p++)
            {
                if (image.Colors[p] < 0) continue;
                int index = image.Indexes![p], color = image.Palette![index];
                string where = $"{members[i].Relative}: PoseSheet: pixel ({p % image.Width},{p / image.Width})";
                if (colors[index] >= 0 && colors[index] != color)
                    throw new InvalidDataException($"{where}: color index {index} is SNES color ${color:x4} here and ${colors[index]:x4} in {owners[index]}; the {group} has one color per index.");
                colors[index] = color; owners[index] ??= members[i].Relative;
            }
        }
        // Then the colors of the other sheets, in the order they first appear, on the free indexes.
        var missing = new List<int>();
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].Options.KeepColorIndexes) continue;
            foreach (int color in images[i].Colors)
            {
                if (color == -2) throw new InvalidDataException($"{members[i].Relative}: {members[i].Source}: partial transparency; use binary PNG transparency.");
                if (color < 0 || Array.IndexOf(colors, color, 1) > 0 || missing.Contains(color)) continue;
                int free = Enumerable.Range(1, 15).FirstOrDefault(k => colors[k] < 0 && !reserved[k]);
                if (free == 0) { missing.Add(color); continue; }
                colors[free] = color; owners[free] = members[i].Relative;
            }
        }
        if (missing.Count > 0)
        {
            // Reserved indexes that a KeepColorIndexes sheet draws with hold a color like the others.
            int opaque = colors.Skip(1).Count(c => c >= 0) + missing.Count;
            int room = 15 - Enumerable.Range(1, 15).Count(k => reserved[k] && colors[k] < 0);
            throw new InvalidDataException($"The {group} needs {opaque} opaque SNES colors for {string.Join(", ", members.Select(m => m.Relative))}; " +
                $"a sprite palette holds {room}{(room < 15 ? " once the reserved indexes are set aside" : "")}. Remove {opaque - room} color{(opaque - room == 1 ? "" : "s")} or split the group.");
        }
        var bytes = new byte[32];
        for (int k = 1; k < 16; k++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(k * 2), (ushort)Math.Max(colors[k], 0));
        int used = colors.Skip(1).Count(c => c >= 0);
        string report = $"{group}: {used} colors for {members.Count} sheet{(members.Count == 1 ? "" : "s")}";
        if (reserved.Any(r => r)) report += $", indexes {Ranges(Enumerable.Range(1, 15).Where(k => reserved[k]))} reserved";
        if (!SheetReports.Contains(report + ".")) SheetReports.Add(report + ".");
        return sharedPalettes[name] = new SharedPaletteData(Add($"$poses/palette/{name}", bytes), colors);
    }

    // 1, 2, 3, 5 → "1-3, 5".
    static string Ranges(IEnumerable<int> indexes)
    {
        var parts = new List<string>();
        foreach (int k in indexes)
        {
            if (parts.Count > 0 && parts[^1].Split('-')[^1] == (k - 1).ToString())
                parts[^1] = $"{parts[^1].Split('-')[0]}-{k}";
            else parts.Add(k.ToString());
        }
        return string.Join(", ", parts);
    }

    // "14-15" or "3, 14-15": palette indexes from 1 to 15.
    static IEnumerable<int> ParseColorIndexes(string text, string what)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (string item in text.Split(','))
        {
            string part = item.Trim();
            if (part.Length == 0) continue;
            string[] ends = part.Split('-');
            if (ends.Length > 2 || !int.TryParse(ends[0].Trim(), out int first) || !int.TryParse(ends[^1].Trim(), out int last)
                || first < 1 || last > 15 || first > last)
                throw new InvalidDataException($"{what}: \"{part}\" is not an index or a range of indexes from 1 to 15. Index 0 is always transparent.");
            for (int k = first; k <= last; k++) yield return k;
        }
    }
}
