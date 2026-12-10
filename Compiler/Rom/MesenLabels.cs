// SPDX-License-Identifier: MPL-2.0
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Writes the debugger labels of a build next to the ROM, in the .mlb format of Mesen 2.
/// Mesen loads Game.mlb with Game.sfc and shows the C# names in the disassembly, the memory
/// viewer, the breakpoints and the watch list. Nothing is added to the ROM.
/// </summary>
static class MesenLabels
{
    public static void Write(string file, IReadOnlyDictionary<string, int> romOffsets,
        List<(string Method, string Label, int Code, int Variables)> methods,
        List<(int Address, int Size, List<string> Owners)> wram)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        // Mesen accepts letters, digits, '_' and '@', and no digit first.
        string Unique(string name)
        {
            name = Regex.Replace(name, "[^A-Za-z0-9_]", "_");
            if (char.IsDigit(name[0])) name = "_" + name;
            string label = name;
            for (int i = 2; !names.Add(label); i++) label = $"{name}_{i}";
            return label;
        }
        static string Comment(string text) => text.Replace("\n", "\\n");

        // ROM: methods first, then the native routines. One label per address.
        var code = new SortedDictionary<int, (string Label, int Size, string Comment)>();
        foreach (var (method, label, size, _) in methods.OrderBy(m => m.Method, StringComparer.Ordinal))
            if (romOffsets.TryGetValue(label, out int offset) && !code.ContainsKey(offset))
                code[offset] = (Unique(method), size, method);
        foreach (var (label, offset) in romOffsets.OrderBy(s => s.Key, StringComparer.Ordinal))
            if (!label.StartsWith("internal_") && !label.StartsWith("fn_") && !code.ContainsKey(offset))
                code[offset] = (Unique(label), 1, "");
        var starts = code.Keys.ToArray();
        var lines = new StringBuilder();
        for (int i = 0; i < starts.Length; i++)
        {
            var (label, size, comment) = code[starts[i]];
            // A method covers its bytes, so Mesen shows Player_Update+12 inside it.
            int next = i + 1 < starts.Length ? starts[i + 1] : int.MaxValue;
            int end = size > 1 && starts[i] + size <= next ? starts[i] + size - 1 : starts[i];
            lines.Append($"SnesPrgRom:{starts[i]:X4}{(end > starts[i] ? $"-{end:X4}" : "")}:{label}");
            lines.Append(comment.Length > 0 ? $":{Comment(comment)}\n" : "\n");
        }

        // Low WRAM: the OAM copy, static fields, then the frames of the methods.
        lines.Append("SnesWorkRam:0200-041F:SuperNes_OamCopy:OAM copy sent during vertical blank\n");
        foreach (var (address, size, owners) in wram.OrderBy(w => w.Address))
        {
            string range = size > 1 ? $"{address:X4}-{address + size - 1:X4}" : $"{address:X4}";
            // Methods that are never active at the same time share frame addresses.
            if (owners.Count == 1) lines.Append($"SnesWorkRam:{range}:{Unique(owners[0])}:{Comment(owners[0])}\n");
            else lines.Append($"SnesWorkRam:{range}:{Unique($"frame_{address:X4}")}:{Comment("Shared by:\n" + string.Join("\n", owners))}\n");
        }
        File.WriteAllText(file, lines.ToString());
    }
}
