// SPDX-License-Identifier: MPL-2.0
using System.Reflection.Emit;

sealed partial class Translator
{
    // Locals that a path can read before any store, so the method entry must clear them.
    // A forward analysis over the basic blocks: a local is assigned at the start of a block
    // when every path that reaches the block has stored it. An address taken with ldloca
    // counts as a read, since the callee may read through it.
    static HashSet<int> LocalsNeedingZero(byte[] il, int locals)
    {
        var needed = new HashSet<int>();
        if (locals == 0) return needed;
        var steps = new List<(int Offset, int Next, int Local, bool Store, int[] Targets, bool Falls)>();
        for (int p = 0; p < il.Length;)
        {
            int offset = p;
            int id = il[p++];
            if (id == 0xfe) id = 0xfe00 | il[p++];
            var op = Codes[(ushort)id];
            int local = id switch
            {
                >= 0x06 and <= 0x09 => id - 0x06, >= 0x0a and <= 0x0d => id - 0x0a,
                0x11 or 0x12 or 0x13 => il[p],
                0xfe0c or 0xfe0d or 0xfe0e => BitConverter.ToUInt16(il, p), _ => -1
            };
            bool store = id is >= 0x0a and <= 0x0d or 0x13 or 0xfe0e;
            int[] targets = [];
            switch (op.OperandType)
            {
                case OperandType.ShortInlineBrTarget: targets = [p + 1 + (sbyte)il[p]]; p += 1; break;
                case OperandType.InlineBrTarget: targets = [p + 4 + BitConverter.ToInt32(il, p)]; p += 4; break;
                case OperandType.InlineSwitch:
                    int count = BitConverter.ToInt32(il, p), end = p + 4 + 4 * count;
                    targets = Enumerable.Range(0, count).Select(i => end + BitConverter.ToInt32(il, p + 4 + 4 * i)).ToArray();
                    p = end;
                    break;
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineI or OperandType.ShortInlineVar: p += 1; break;
                case OperandType.InlineVar: p += 2; break;
                case OperandType.InlineI8 or OperandType.InlineR: p += 8; break;
                default: p += 4; break;
            }
            bool falls = op.FlowControl is not (FlowControl.Branch or FlowControl.Return or FlowControl.Throw);
            steps.Add((offset, p, local, store, targets, falls));
        }
        var index = new Dictionary<int, int>();
        for (int i = 0; i < steps.Count; i++) index[steps[i].Offset] = i;
        // assigned[i]: locals stored on every path to instruction i; null until a path reaches it.
        var assigned = new bool[steps.Count][];
        var work = new Stack<int>();
        void Reach(int i, bool[] state)
        {
            if (assigned[i] == null) { assigned[i] = (bool[])state.Clone(); work.Push(i); return; }
            bool changed = false;
            for (int l = 0; l < locals; l++)
                if (assigned[i][l] && !state[l]) { assigned[i][l] = false; changed = true; }
            if (changed) work.Push(i);
        }
        Reach(0, new bool[locals]);
        while (work.Count != 0)
        {
            int i = work.Pop();
            var state = (bool[])assigned[i].Clone();
            var step = steps[i];
            if (step.Local >= 0 && step.Local < locals)
            {
                if (step.Store) state[step.Local] = true;
                else if (!state[step.Local]) needed.Add(step.Local);
            }
            foreach (int target in step.Targets)
                if (index.TryGetValue(target, out int t)) Reach(t, state);
            if (step.Falls && i + 1 < steps.Count) Reach(i + 1, state);
        }
        return needed;
    }
}
