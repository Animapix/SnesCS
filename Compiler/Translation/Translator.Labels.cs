// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

sealed partial class Translator
{
    /// <summary>Named areas of low WRAM for the debugger: static fields, type initializer
    /// guards, the transfer queue and the variables of each method frame (parameters, then
    /// locals named from the portable PDB when it is there). An address that several frames
    /// share lists every owner.</summary>
    public List<(int Address, int Size, List<string> Owners)> WramSymbols()
    {
        var slots = new SortedDictionary<int, (int Size, List<string> Owners)>();
        void Add(int address, int size, string name)
        {
            if (!slots.TryGetValue(address, out var slot)) slots[address] = slot = (size, []);
            slot.Owners.Add(name);
        }
        foreach (var (field, address) in staticFields) Add(address, 4, $"{field.DeclaringType?.FullName}.{field.Name}");
        foreach (var (type, address) in initializers) Add(address, 4, $"{type.FullName}.cctor_done");
        if (TransferQueue is int queue) Add(queue, 136, "SuperNes.Video.TransferQueue");
        foreach (var (method, frame) in frames)
        {
            int slots4 = frameBytes[method] / 4;
            if (slots4 == 0) continue;
            var variables = new List<string>();
            if (!method.IsStatic) variables.Add("this");
            variables.AddRange(method.GetParameters().Select((p, i) => string.IsNullOrEmpty(p.Name) ? $"arg{i}" : p.Name));
            var locals = SourceLocations.LocalNames(method);
            for (int i = 0; variables.Count < slots4; i++) variables.Add(locals.GetValueOrDefault(i, $"local{i}"));
            string name = $"{method.DeclaringType?.FullName}.{method.Name}";
            for (int i = 0; i < slots4; i++) Add(frame.Base + 4 * i, 4, $"{name}.{variables[i]}");
        }
        return slots.Select(s => (s.Key, s.Value.Size, s.Value.Owners)).ToList();
    }
}
