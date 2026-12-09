// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Writes snes-budget.json next to the build's intermediate files after each successful
/// build: how full the cartridge and the console memories are. Editors such as the SnesCS
/// extension for VS Code show it as gauges. Every size is in bytes.
/// </summary>
static class Budget
{
    public static void Write(string file, int romSize, int romLimit, int codeBytes, Dictionary<string, int> resources,
        (int Used, int Limit) variables, (int Used, int Limit) stack, string audioBudget, string region, string cartridge)
    {
        var parts = new Dictionary<string, int> { ["code"] = codeBytes };
        foreach (string kind in new[] { "graphics", "levels", "audio", "text", "other" })
            parts[kind] = resources.GetValueOrDefault(kind);

        // "Audio RAM: 12345/65536 bytes allocated" once per audio bank; the fullest bank counts.
        object audio = null;
        if (audioBudget != null)
        {
            var used = Regex.Matches(audioBudget, @"Audio RAM: (\d+)/65536").Select(m => int.Parse(m.Groups[1].Value)).ToList();
            if (used.Count > 0) audio = new { used = used.Max(), limit = 65536, banks = used.Count };
        }

        var report = new
        {
            version = 1,
            cartridge,
            region,
            rom = new { used = parts.Values.Sum(), size = romSize, limit = romLimit, parts },
            variables = new { used = variables.Used, limit = variables.Limit },
            stack = new { used = stack.Used, limit = stack.Limit },
            audio,
        };
        File.WriteAllText(file, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Writes the code and variable bytes of each method, largest code first.</summary>
    public static void WriteMethods(string file, List<(string Method, int Code, int Variables)> sizes)
    {
        var methods = sizes.OrderByDescending(s => s.Code).ThenBy(s => s.Method)
            .Select(s => new { method = s.Method, code = s.Code, variables = s.Variables });
        File.WriteAllText(file, JsonSerializer.Serialize(new { version = 1, methods }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
