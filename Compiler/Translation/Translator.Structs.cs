// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Reflection.Emit;
#nullable enable annotations

// Structs declared by the game are flattened. A value takes one 4-byte slot per scalar field, nested
// structs included, in declaration order. On the IL stack it is that many Int32 values, the first field
// deepest. Locals and parameters keep their slots after the other variables of the frame, static fields
// in low WRAM, class fields inside the object. The address of a struct (ldloca, this in a struct method,
// ldflda) has the representation of an object reference: $7e in the high word, the WRAM offset in the low
// word. Field accesses through an address or a reference therefore share the same code, and an address
// known at compile time turns field accesses into plain variable accesses.
sealed partial class Translator
{
    // 16 slots keep every stack offset of a value below 256 bytes.
    const int StructSlotLimit = 16;

    static bool IsStruct(Type t) => t.IsValueType && !t.IsPrimitive && !t.IsEnum && t != typeof(void);

    bool IsGameStruct(Type? t) => t != null && IsStruct(t) && t.Assembly == assembly && !t.FullName!.Contains('<');

    static FieldInfo[] StructFields(Type t) => t.GetFields(BindingFlags.Instance | BindingFlags.Public |
        BindingFlags.NonPublic).OrderBy(f => f.MetadataToken).ToArray();

    static int Slots(Type t) => IsStruct(t) ? Math.Max(1, StructFields(t).Sum(f => Slots(f.FieldType))) : 1;

    /// <summary>Byte offset of an instance field in its object or struct, or -1.</summary>
    static int FieldOffset(FieldInfo field)
    {
        var owner = field.DeclaringType!;
        int offset = 0;
        foreach (var f in IsStruct(owner) ? StructFields(owner) : Fields(owner))
        {
            if (f.Equals(field)) return offset;
            offset += 4 * Slots(f.FieldType);
        }
        return -1;
    }

    static int ObjectBytes(Type t) => Fields(t).Sum(f => 4 * Slots(f.FieldType));

    readonly HashSet<Type> checkedStructs = [];
    bool AcceptStruct(Type t)
    {
        if (!IsGameStruct(t) || t.IsGenericType || t.IsByRefLike || t.IsExplicitLayout) return false;
        if (!checkedStructs.Add(t)) return true;
        foreach (var field in StructFields(t)) TypeCheck(field.FieldType);
        if (Slots(t) > StructSlotLimit)
            throw new ProfileException(ProfileCodes.Type,
                $"Struct too large for the Super NES: struct {t.Name} has more than {StructSlotLimit} fields. Use a class.");
        return true;
    }

    bool? usesStructs;
    bool UsesStructs => usesStructs ??= assembly.GetTypes().Any(IsGameStruct);

    readonly Dictionary<Type, int> returnBuffers = [];
    // A struct result goes through a static buffer: the caller reads it right after the call.
    int ReturnBuffer(Type type)
    {
        if (!returnBuffers.TryGetValue(type, out int address))
        {
            returnBuffers[type] = address = ReserveStatic();
            for (int k = 1; k < Slots(type); k++) ReserveStatic();
        }
        return address;
    }

    void LoadStruct(int address, int slots)
    {
        for (int k = 0; k < slots; k++) Load(address + 4 * k);
    }
    void StoreStruct(int address, int slots)
    {
        for (int k = slots - 1; k >= 0; k--) Store(address + 4 * k);
    }
    void DropSlots(int slots)
    {
        if (slots == 1) Code("pla|pla");
        else if (slots > 1) Code($"tsc|clc|adc #{Hex(4 * slots)}|tcs");
    }

    // The address of a struct variable, known at compile time, at the given depth of the waiting values.
    bool LiteralAddress(int depth, out int address)
    {
        address = 0;
        if (waiting.Count < depth) return false;
        var (literal, value) = waiting[^depth];
        if (!literal || value < 0x7e0000 + DirectPageStart || value >= 0x7e0000 + FrameLimit) return false;
        address = value - 0x7e0000;
        return true;
    }

    /// <summary>Struct storage of a frame: slots of struct parameters and locals (keys: arguments, then
    /// Args + local index), and one temporary per struct built with newobj, after the 4-byte variables.</summary>
    (Dictionary<int, int> Slots, Dictionary<Type, int> Temps, int Bytes) StructStorage(MethodBase m, MethodBody body, int args, int start)
    {
        var slots = new Dictionary<int, int>();
        var temps = new Dictionary<Type, int>();
        if (!UsesStructs) return (slots, temps, 0);
        int at = start;
        var parameters = m.GetParameters();
        int first = m.IsStatic ? 0 : 1;
        for (int i = first; i < args; i++)
            if (IsGameStruct(parameters[i - first].ParameterType))
            { slots[i] = at; at += 4 * Slots(parameters[i - first].ParameterType); }
        foreach (var local in body.LocalVariables)
            if (IsGameStruct(local.LocalType))
            { slots[args + local.LocalIndex] = at; at += 4 * Slots(local.LocalType); }
        var il = body.GetILAsByteArray()!;
        foreach (var (offset, op, _) in Decode(il))
            if (op.Value == OpCodes.Newobj.Value &&
                m.ResolveMethod(BitConverter.ToInt32(il, offset + op.Size))!.DeclaringType is Type built &&
                IsGameStruct(built) && !temps.ContainsKey(built))
            { temps[built] = at; at += 4 * Slots(built); }
            // A word per element address of a struct array, in case it stays hidden.
            else if (op.Value == OpCodes.Ldelema.Value &&
                IsGameStruct(m.ResolveType(BitConverter.ToInt32(il, offset + op.Size))) || IsStructListIndexer(m, il, offset, op))
            { slots[-1 - offset] = at; at += 2; }
        return (slots, temps, at - start);
    }

    static List<(int Offset, OpCode Op, int Next)> Decode(byte[] il)
    {
        var list = new List<(int, OpCode, int)>();
        for (int p = 0; p < il.Length;)
        {
            int offset = p;
            ushort id = il[p++];
            if (id == 0xfe) id = (ushort)(0xfe00 | il[p++]);
            var op = Codes[id];
            p += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, p),
                _ => 4,
            };
            list.Add((offset, op, p));
        }
        return list;
    }

    // Addresses that never reach the console stack. An address of a struct variable known at compile
    // time (ldloca, ldarga, ldsflda, then ldflda on such an address), whose uses only read or write
    // through it, is not pushed: each use reads or writes the variable directly.
    sealed class StructFlow
    {
        public readonly Dictionary<int, Type?[]> Stacks = [];
        // The instruction that pushed the address each instruction uses.
        public readonly Dictionary<int, int> Receivers = [];
        public readonly HashSet<int> Hidden = [];
        // Each hidden address: a WRAM word that holds its base at run time (-1: none), plus an offset.
        public readonly Dictionary<int, (int Cell, int Offset)> Addresses = [];
        public int MaxSlots;
        // Arguments and locals whose address reaches the stack: (argument, number). Writes through such an
        // address are not seen, so an element address computed from them is not kept.
        public readonly HashSet<(bool Argument, int Number)> Escaped = [];
    }

    /// <summary>For each instruction, the IL stack before it, deepest first: the struct type of each
    /// struct value, null for the other values. Also the deepest stack, in 4-byte slots, and the
    /// addresses that can stay hidden.</summary>
    StructFlow StructStacks(MethodBase m, MethodBody body)
    {
        var flow = new StructFlow();
        var producers = new Dictionary<int, int[]>();
        var uses = new Dictionary<int, List<string>>();
        var mixed = new HashSet<int>();
        var il = body.GetILAsByteArray()!;
        var steps = Decode(il);
        var index = new Dictionary<int, int>();
        for (int i = 0; i < steps.Count; i++) index[steps[i].Offset] = i;
        var stacks = flow.Stacks;
        var work = new Stack<int>();
        void Reach(int offset, Type?[] stack, int[] from)
        {
            if (stacks.TryAdd(offset, stack)) { producers[offset] = from; work.Push(offset); return; }
            // Two paths that meet with different producers keep their addresses on the stack.
            var known = producers[offset];
            for (int i = 0; i < known.Length && i < from.Length; i++)
                if (known[i] != from[i]) { mixed.Add(known[i]); mixed.Add(from[i]); }
        }
        Reach(0, [], []);
        var parameters = m.GetParameters();
        int first = m.IsStatic ? 0 : 1;
        int deepest = 0;
        while (work.Count > 0)
        {
            int offset = work.Pop();
            var (_, op, next) = steps[index[offset]];
            var stack = new List<Type?>(stacks[offset]);
            var origin = new List<int>(producers[offset]);
            deepest = Math.Max(deepest, stack.Sum(t => t == null ? 1 : Slots(t)));
            int operand = offset + op.Size;
            string name = op.Name!;
            int Token() => BitConverter.ToInt32(il, operand);
            int Variable() => op.OperandType switch
            {
                OperandType.ShortInlineVar => il[operand],
                OperandType.InlineVar => BitConverter.ToUInt16(il, operand),
                _ => name[^1] - '0',
            };
            var callee = op.OperandType == OperandType.InlineMethod ? m.ResolveMethod(Token()) : null;
            void Use(int depth)
            {
                int producer = origin[^depth];
                if (!uses.TryGetValue(producer, out var list)) uses[producer] = list = [];
                list.Add(name);
                flow.Receivers[offset] = producer;
            }
            if (op.Value == OpCodes.Dup.Value) { Use(1); stack.Add(stack[^1]); origin.Add(origin[^1]); }
            else
            {
                int pops = op.StackBehaviourPop switch
                {
                    StackBehaviour.Pop0 => 0,
                    StackBehaviour.Varpop => name == "ret" ? (Result(m) ? 1 : 0)
                        : callee!.GetParameters().Length + (name != "newobj" && !callee.IsStatic ? 1 : 0),
                    var other => other.ToString().Split('_').Length,
                };
                if (pops > stack.Count) throw new InvalidOperationException($"IL stack underflow in {m} at {offset}.");
                // The address operand: below the value of stfld and stobj, the only operand of the others.
                if (name is "stfld" or "stobj" or "stind.i4" or "stind.i1" or "stind.i2") Use(2);
                else if (name is "ldfld" or "ldflda" or "ldobj" or "initobj" or "ldind.i4" or "ldind.u1" or "ldind.u2") Use(1);
                else for (int depth = 1; depth <= pops; depth++)
                    {
                        int producer = origin[^depth];
                        if (!uses.TryGetValue(producer, out var list)) uses[producer] = list = [];
                        list.Add(name);
                    }
                stack.RemoveRange(stack.Count - pops, pops);
                origin.RemoveRange(origin.Count - pops, pops);
                if (op.StackBehaviourPush != StackBehaviour.Push0)
                {
                    Type? pushed = null;
                    if (op.StackBehaviourPush == StackBehaviour.Varpush)
                    {
                        if (name == "newobj") pushed = callee!.DeclaringType;
                        else if (callee is MethodInfo info && info.ReturnType != typeof(void)) pushed = info.ReturnType;
                        else pushed = typeof(void);
                    }
                    else if (name.StartsWith("ldloc") && !name.StartsWith("ldloca"))
                        pushed = body.LocalVariables[Variable()].LocalType;
                    else if (name.StartsWith("ldarg") && !name.StartsWith("ldarga"))
                    {
                        int arg = Variable();
                        pushed = arg < first ? null : parameters[arg - first].ParameterType;
                    }
                    else if (name is "ldfld" or "ldsfld") pushed = m.ResolveField(Token())!.FieldType;
                    else if (name is "ldobj" or "ldelem") pushed = m.ResolveType(Token());
                    if (pushed != typeof(void)) { stack.Add(IsGameStruct(pushed) ? pushed : null); origin.Add(offset); }
                }
            }
            var after = stack.ToArray();
            var from = origin.ToArray();
            int Target(int delta) => next + delta;
            switch (op.FlowControl)
            {
                case FlowControl.Return or FlowControl.Throw: break;
                case FlowControl.Branch: Reach(Target(op.OperandType == OperandType.ShortInlineBrTarget ? (sbyte)il[operand] : BitConverter.ToInt32(il, operand)), after, from); break;
                case FlowControl.Cond_Branch:
                    if (op.OperandType == OperandType.InlineSwitch)
                    {
                        int count = BitConverter.ToInt32(il, operand);
                        for (int i = 0; i < count; i++) Reach(Target(BitConverter.ToInt32(il, operand + 4 + 4 * i)), after, from);
                    }
                    else Reach(Target(op.OperandType == OperandType.ShortInlineBrTarget ? (sbyte)il[operand] : BitConverter.ToInt32(il, operand)), after, from);
                    if (next < il.Length) Reach(next, after, from);
                    break;
                default: if (next < il.Length) Reach(next, after, from); break;
            }
        }
        flow.MaxSlots = deepest;
        // Hidden addresses: their only uses read or write through them, and each one comes from a
        // struct variable or from a field of a hidden address.
        foreach (var (offset, op, _) in steps)
        {
            string name = op.Name!;
            if (mixed.Contains(offset) || !uses.TryGetValue(offset, out var list) ||
                list.Any(u => u is not ("ldfld" or "stfld" or "ldflda" or "ldobj" or "stobj" or "initobj" or "dup" or
                    "ldind.i4" or "ldind.u1" or "ldind.u2" or "stind.i4" or "stind.i1" or "stind.i2"))) continue;
            if (name.StartsWith("ldloca") || name.StartsWith("ldarga") || name == "ldsflda" ||
                name == "ldelema" && IsGameStruct(m.ResolveType(BitConverter.ToInt32(il, offset + op.Size))) ||
                IsStructListIndexer(m, il, offset, op) ||
                name == "ldflda" && flow.Receivers.TryGetValue(offset, out int source) && flow.Hidden.Contains(source))
                flow.Hidden.Add(offset);
        }
        foreach (var (offset, op, _) in steps)
        {
            string name = op.Name!;
            if (flow.Hidden.Contains(offset) || !(name.StartsWith("ldloca") || name.StartsWith("ldarga"))) continue;
            int operand = offset + (op.Size);
            int number = name.EndsWith(".s") ? il[operand] : BitConverter.ToUInt16(il, operand);
            flow.Escaped.Add((name.StartsWith("ldarga"), number));
        }
        return flow;
    }

    readonly Dictionary<MethodBase, int> stackSlots = [];

    /// <summary>Translates an instruction that reads, writes or moves a struct, or the address of one.
    /// Returns false for the other instructions, without reading their operand.</summary>
    bool TryStruct(string n, byte[] il, BinaryReader r, MethodBase m, Frame f, StructFlow flow, int at, HashSet<int> targets)
    {
        int operand = (int)r.BaseStream.Position;
        var stack = flow.Stacks.GetValueOrDefault(at);
        bool hidden = flow.Hidden.Contains(at);
        // The address this instruction uses, when it never reached the stack.
        var (cell, known) = flow.Receivers.TryGetValue(at, out int source) && flow.Hidden.Contains(source) ? flow.Addresses[source] : (-1, -1);
        Type? top = stack is [.., var last] ? last : null;
        int Variable() => n.EndsWith(".s") ? il[operand] : char.IsDigit(n[^1]) ? n[^1] - '0' : BitConverter.ToUInt16(il, operand);
        void Skip() => r.BaseStream.Position = operand + (n.EndsWith(".s") ? 1 : char.IsDigit(n[^1]) ? 0 : 2);
        int Storage(int slot) => f.Structs != null && f.Structs.TryGetValue(slot, out int rel) ? f.Base + rel : -1;
        Type? ArgumentType(int arg) => arg < (m.IsStatic ? 0 : 1) ? null : m.GetParameters()[arg - (m.IsStatic ? 0 : 1)].ParameterType;

        if (n.StartsWith("ldloc") || n.StartsWith("stloc") || n.StartsWith("ldarg"))
        {
            bool argument = n.StartsWith("ldarg");
            int slot = Variable() + (argument ? 0 : f.Args);
            int address = Storage(slot);
            if (address < 0) return false;
            Type type = argument ? ArgumentType(slot)! : f.Body.LocalVariables[slot - f.Args].LocalType;
            Skip();
            if (n.StartsWith("ldloca") || n.StartsWith("ldarga"))
            {
                if (hidden) flow.Addresses[at] = (-1, address);
                else Constant(0x7e0000 + address);
            }
            else if (n.StartsWith("stloc")) StoreStruct(address, Slots(type));
            else LoadStruct(address, Slots(type));
            return true;
        }
        switch (n)
        {
            case "call" or "callvirt" when IsStructListIndexer(m, il, at, n == "call" ? OpCodes.Call : OpCodes.Callvirt):
            {
                IsListIndexer(m.ResolveMethod(BitConverter.ToInt32(il, operand))!, out var list, out var item);
                int slots = Slots(item);
                var element = ListOperands();
                bool direct = element.ArrayAddress >= 0;
                int word = Storage(-1 - at);
                r.BaseStream.Position = operand + 4;
                // The same element of the same list, with no call since: Count has not changed.
                if (direct && hidden && elementCache is (var cachedList, var cachedIndex, var cachedSlots, var cachedWord, true) &&
                    cachedList == element.Array && cachedIndex == element.Low && cachedSlots == slots)
                {
                    flow.Addresses[at] = (cachedWord, 4);
                    return true;
                }
                ListElementAt(element, list, 4 * slots);
                Code($"stx {Hex(word)}");
                // Valid until a label, a call, or a write to the list or index variable.
                elementCache = direct && KeptOperands(element, f, flow, true) ? (element.Array, element.Low, slots, word, true) : null;
                if (hidden) flow.Addresses[at] = (word, 4);
                else Code("lda #$007e|pha|txa|clc|adc #$0004|pha");
                return true;
            }
            case "ldfld" or "stfld" or "ldflda":
            {
                var field = m.ResolveField(BitConverter.ToInt32(il, operand))!;
                var owner = field.DeclaringType!;
                if (!IsGameStruct(owner) && !IsGameStruct(field.FieldType)) return false;
                TypeCheck(field.FieldType);
                TypeCheck(owner);
                int offset = FieldOffset(field), slots = Slots(field.FieldType);
                if (known >= 0)
                {
                    if (n == "ldflda")
                    {
                        if (hidden) flow.Addresses[at] = (cell, known + offset);
                        else if (cell >= 0) Code($"lda #$007e|pha|lda {Hex(cell)}|clc|adc #{Hex(known + offset)}|pha");
                        else Constant(0x7e0000 + known + offset);
                    }
                    else if (n == "ldfld" && field.FieldType == typeof(int) &&
                        TryInPlaceHidden(il, r, targets, f, flow, at, cell, known + offset, BitConverter.ToInt32(il, operand))) return true;
                    else if (n == "ldfld") LoadAt(cell, known + offset, slots);
                    else StoreAt(cell, known + offset, slots);
                }
                else if (n == "ldfld" && top == owner)
                {
                    // A struct value: keep the slots of the field, drop the others.
                    int all = Slots(owner), skip = offset / 4;
                    if (waiting.Count >= all)
                    {
                        int start = waiting.Count - all;
                        var kept = waiting.GetRange(start + skip, slots);
                        waiting.RemoveRange(start, all);
                        waiting.AddRange(kept);
                    }
                    else
                    {
                        Settle();
                        DropSlots(all - skip - slots);
                        if (skip > 0)
                        {
                            for (int i = 0; i < 4 * slots; i += 2) Code($"lda ${1 + i:x2},s|sta ${1 + i + 4 * skip:x2},s");
                            DropSlots(skip);
                        }
                    }
                }
                else if (n == "ldflda")
                {
                    if (LiteralAddress(1, out int address))
                    {
                        waiting.RemoveAt(waiting.Count - 1);
                        Constant(0x7e0000 + address + offset);
                    }
                    else if (PointerVariable(il, flow, at) && field.FieldType == typeof(int) &&
                        TryInPlaceThrough(il, r, targets, f, operand + 4, offset)) return true;
                    else
                    {
                        Reference();
                        Code(offset == 0 ? "lda #$007e|pha|phx" : $"lda #$007e|pha|txa|clc|adc #{Hex(offset)}|pha");
                    }
                }
                else if (n == "ldfld")
                {
                    if (LiteralAddress(1, out int address))
                    {
                        waiting.RemoveAt(waiting.Count - 1);
                        LoadStruct(address + offset, slots);
                    }
                    else
                    {
                        // A ref local or parameter: its low word is the address in bank $7e, never null.
                        if (PointerVariable(il, flow, at))
                        {
                            var pointer = waiting[^1];
                            waiting.RemoveAt(waiting.Count - 1);
                            LoadX(Hex(pointer.Value));
                        }
                        else Reference();
                        for (int k = 0; k < slots; k++)
                            Code($"lda.l ${0x7e0002 + offset + 4 * k:x6},x|pha|lda.l ${0x7e0000 + offset + 4 * k:x6},x|pha");
                    }
                }
                else StoreThrough(offset, slots);
                r.BaseStream.Position = operand + 4;
                return true;
            }
            case "ldsfld" or "stsfld" or "ldsflda":
            {
                var field = m.ResolveField(BitConverter.ToInt32(il, operand))!;
                if (n != "ldsflda" && !IsGameStruct(field.FieldType)) return false;
                if (field.Module.Assembly != assembly || field.IsDefined(typeof(ThreadStaticAttribute), false) ||
                    field.Attributes.HasFlag(FieldAttributes.HasFieldRVA)) throw new NotSupportedException(field.ToString());
                TypeCheck(field.FieldType);
                if (field.DeclaringType != m.DeclaringType) InitializeType(field.DeclaringType!, m);
                int address = StaticAddress(field);
                if (n == "ldsflda")
                {
                    if (hidden) flow.Addresses[at] = (-1, address);
                    else Constant(0x7e0000 + address);
                }
                else if (n == "ldsfld") LoadStruct(address, Slots(field.FieldType));
                else StoreStruct(address, Slots(field.FieldType));
                r.BaseStream.Position = operand + 4;
                return true;
            }
            case "initobj" or "ldobj" or "stobj":
            {
                var type = m.ResolveType(BitConverter.ToInt32(il, operand))!;
                if (!IsGameStruct(type)) return false;
                TypeCheck(type);
                int slots = Slots(type);
                if (known >= 0)
                {
                    if (n == "stobj") StoreAt(cell, known, slots);
                    else if (n == "ldobj") LoadAt(cell, known, slots);
                    else ClearAt(cell, known, slots);
                }
                else if (n == "stobj") StoreThrough(0, slots);
                else if (LiteralAddress(1, out int address))
                {
                    waiting.RemoveAt(waiting.Count - 1);
                    if (n == "ldobj") LoadStruct(address, slots);
                    else for (int k = 0; k < slots; k++) { Constant(0); Store(address + 4 * k); }
                }
                else
                {
                    Reference();
                    if (n == "initobj")
                    {
                        Code("lda #$0000");
                        for (int i = 0; i < 4 * slots; i += 2) Code($"sta.l ${0x7e0000 + i:x6},x");
                    }
                    else
                        for (int k = 0; k < slots; k++)
                            Code($"lda.l ${0x7e0002 + 4 * k:x6},x|pha|lda.l ${0x7e0000 + 4 * k:x6},x|pha");
                }
                r.BaseStream.Position = operand + 4;
                return true;
            }
            case "newobj":
            {
                var ctor = m.ResolveMethod(BitConverter.ToInt32(il, operand))!;
                var type = ctor.DeclaringType!;
                if (!IsGameStruct(type)) return false;
                TypeCheck(type);
                // The constructor fills the temporary of this method through its address.
                int temp = f.Base + f.Temps![type];
                var callee = Register(ctor);
                calls[m].Add(ctor);
                for (int i = callee.Args - 1; i >= 1; i--) StoreArgument(callee, ctor, i);
                Constant(0x7e0000 + temp);
                Store(callee.Base);
                Code("jsr " + Name(ctor));
                LoadStruct(temp, Slots(type));
                r.BaseStream.Position = operand + 4;
                return true;
            }
            case "newarr" or "ldelema" or "ldelem" or "stelem":
            {
                var type = m.ResolveType(BitConverter.ToInt32(il, operand))!;
                if (!IsGameStruct(type)) return false;
                TypeCheck(type);
                int slots = Slots(type);
                if (n == "newarr") AllocateStructArray(4 * slots);
                else if (n == "stelem" && TakeElementOperands(slots, out var written))
                {
                    var values = waiting.GetRange(waiting.Count - slots, slots);
                    waiting.RemoveRange(waiting.Count - slots, slots);
                    ElementAt(written, 4 * slots);
                    for (int k = 0; k < slots; k++)
                    {
                        var (low, high) = Operand(values[k]);
                        Code($"lda {low}|sta.l ${0x7e0004 + 4 * k:x6},x|lda {high}|sta.l ${0x7e0006 + 4 * k:x6},x");
                    }
                }
                else if (n == "stelem")
                {
                    StructElement(4 * slots, slots);
                    for (int k = slots - 1; k >= 0; k--)
                        Code($"pla|sta.l ${0x7e0004 + 4 * k:x6},x|pla|sta.l ${0x7e0006 + 4 * k:x6},x");
                    DropSlots(2);
                }
                else
                {
                    bool direct = TakeElementOperands(0, out var element);
                    int word = n == "ldelema" ? Storage(-1 - at) : -1;
                    // The same element of the same array, whose address is still in a word: no new check.
                    if (direct && hidden && elementCache is var (cachedArray, cachedIndex, cachedSlots, cachedWord, _) &&
                        cachedArray == element.Array && cachedIndex == element.Low && cachedSlots == slots)
                    {
                        flow.Addresses[at] = (cachedWord, 4);
                        r.BaseStream.Position = operand + 4;
                        return true;
                    }
                    if (direct) ElementAt(element, 4 * slots);
                    else { StructElement(0, slots); DropSlots(2); }
                    if (word >= 0)
                    {
                        Code($"stx {Hex(word)}");
                        // Valid until a label or a write to the array or index variable.
                        elementCache = direct && KeptOperands(element, f, flow, false) ? (element.Array, element.Low, slots, word, false) : null;
                    }
                    // A hidden element address stays in its WRAM word for the uses that follow.
                    if (hidden) flow.Addresses[at] = (word, 4);
                    else if (n == "ldelema") Code("lda #$007e|pha|txa|clc|adc #$0004|pha");
                    else
                        for (int k = 0; k < slots; k++)
                            Code($"lda.l ${0x7e0006 + 4 * k:x6},x|pha|lda.l ${0x7e0004 + 4 * k:x6},x|pha");
                }
                r.BaseStream.Position = operand + 4;
                return true;
            }
            case "pop" when top != null:
            {
                int slots = Slots(top);
                int dropped = Math.Min(slots, waiting.Count);
                waiting.RemoveRange(waiting.Count - dropped, dropped);
                DropSlots(slots - dropped);
                return true;
            }
            case "dup" when known >= 0:
                return true;
            // Each field of a struct takes a whole slot, already in the range of its type.
            case "ldind.i4" when known >= 0 && TryInPlaceHidden(il, r, targets, f, flow, at, cell, known, 0):
                return true;
            case "ldind.i4" or "ldind.u1" or "ldind.u2" when known >= 0:
                LoadAt(cell, known, 1);
                return true;
            case "stind.i4" or "stind.i1" or "stind.i2" when known >= 0:
                StoreAt(cell, known, 1);
                return true;
            case "dup" when top != null:
            {
                int slots = Slots(top);
                Settle();
                for (int k = 0; k < slots; k++) Code($"lda ${4 * slots - 1:x2},s|pha|lda ${4 * slots - 1:x2},s|pha");
                return true;
            }
            case "dup" when LiteralAddress(1, out _):
                waiting.Add(waiting[^1]);
                return true;
            case "dup" when PointerVariable(il, flow, at) && TryInPlacePointer(il, r, targets, m, f):
                return true;
            case "ret" when m is MethodInfo info && IsGameStruct(info.ReturnType):
                StoreStruct(ReturnBuffer(info.ReturnType), Slots(info.ReturnType));
                Code("rts");
                return true;
            case "cpobj" or "box" or "unbox" or "unbox.any" or "constrained." or "sizeof" or "mkrefany":
                throw new ProfileException(ProfileCodes.Type,
                    $"This use of a struct is not available on the Super NES ({n}): copy it with = and call its methods directly.");
        }
        return false;
    }

    // Reads, writes or clears slots at a hidden address: a WRAM variable, or a base held in a word.
    void LoadAt(int cell, int offset, int slots)
    {
        if (cell < 0) { LoadStruct(offset, slots); return; }
        LoadX(Hex(cell));
        for (int k = 0; k < slots; k++)
            Code($"lda.l ${0x7e0002 + offset + 4 * k:x6},x|pha|lda.l ${0x7e0000 + offset + 4 * k:x6},x|pha");
    }
    void StoreAt(int cell, int offset, int slots)
    {
        if (cell < 0) { StoreStruct(offset, slots); return; }
        if (slots == 1 && waiting.Count > 0)
        {
            var (literal, value) = waiting[^1];
            waiting.RemoveAt(waiting.Count - 1);
            string low = literal ? "#" + Hex(value & 65535) : Hex(value);
            string high = literal ? "#" + Hex((int)((uint)value >> 16)) : Hex(value + 2);
            LoadX(Hex(cell));
            Code($"lda {low}|sta.l ${0x7e0000 + offset:x6},x|lda {high}|sta.l ${0x7e0002 + offset:x6},x");
            return;
        }
        LoadX(Hex(cell));
        for (int k = slots - 1; k >= 0; k--)
            Code($"pla|sta.l ${0x7e0000 + offset + 4 * k:x6},x|pla|sta.l ${0x7e0002 + offset + 4 * k:x6},x");
    }
    void ClearAt(int cell, int offset, int slots)
    {
        if (cell < 0)
        {
            for (int k = 0; k < slots; k++) { Constant(0); Store(offset + 4 * k); }
            return;
        }
        LoadX(Hex(cell));
        Code("lda #$0000");
        for (int i = 0; i < 4 * slots; i += 2) Code($"sta.l ${0x7e0000 + offset + i:x6},x");
    }

    // The last element address kept in a word: array or list and index operands, slots, word, list.
    (string Array, string Index, int Slots, int Word, bool List)? elementCache;

    // The address this instruction uses comes straight from ldloc or ldarg of a ref variable, and still waits:
    // the variable holds 0x7e0000 + address.
    bool PointerVariable(byte[] il, StructFlow flow, int at)
    {
        if (!flow.Receivers.TryGetValue(at, out int producer) || flow.Hidden.Contains(producer)) return false;
        if (waiting.Count == 0 || waiting[^1].Literal || ScratchValue(waiting[^1])) return false;
        int code = il[producer];
        if (code == 0xfe) code = 0xfe00 | il[producer + 1];
        return code is >= 0x02 and <= 0x09 or 0x0e or 0x11 or 0xfe09 or 0xfe0c;
    }

    // A call to FixedList<S>.get_Item, S a struct: its result can stay hidden like ldelema S.
    bool IsStructListIndexer(MethodBase m, byte[] il, int offset, OpCode op) =>
        (op.Value == OpCodes.Call.Value || op.Value == OpCodes.Callvirt.Value) &&
        IsListIndexer(m.ResolveMethod(BitConverter.ToInt32(il, offset + op.Size))!, out _, out var item) && IsGameStruct(item);

    // The array (or list) and index variables of a kept element address. A variable whose address reached
    // the stack can change unseen. A static field can change only in another method: a list address is
    // dropped at every call, so a static list or index can keep it.
    static bool KeptOperands((string Array, int ArrayAddress, string Low, string? High) element, Frame f, StructFlow flow, bool list)
    {
        bool Kept(int address)
        {
            int number = (address - f.Base) / 4;
            bool inFrame = address >= f.Base && number < f.Args + f.Body.LocalVariables.Count;
            if (!inFrame) return list;
            if ((address - f.Base) % 4 != 0) return false;
            return !flow.Escaped.Contains(number < f.Args ? (true, number) : (false, number - f.Args));
        }
        return Kept(element.ArrayAddress) && (element.High == null || Kept(Convert.ToInt32(element.Low[1..], 16)));
    }

    // The variable that X holds, when the code since it was loaded or stored has not changed X or it.
    string? xHolds;
    void LoadX(string operand)
    {
        Settle();
        if (xHolds != operand) Code($"ldx {operand}");
    }
    void WatchX(string line, bool requireLabel)
    {
        if (line.EndsWith(':')) { if (!requireLabel) xHolds = null; return; }
        int space = line.IndexOf(' ');
        string mnemonic = space < 0 ? line : line[..space], target = space < 0 ? "" : line[(space + 1)..];
        bool variable = target.StartsWith('$') && !target.Contains(',');
        if (mnemonic is "stx" or "ldx" && variable) { xHolds = target; return; }
        if (mnemonic is "ldx" or "tax" or "tsx" or "tyx" or "inx" or "dex" or "plx" or "jsr" or "jsl" or
            "rep" or "sep" or "mvn" or "mvp" or "brk" or "cop") { xHolds = null; return; }
        if (xHolds != null && variable && mnemonic is "sta" or "sty" or "stz" or "inc" or "dec" or "asl" or "lsr" or "rol" or
            "ror" or "tsb" or "trb")
        {
            int written = Convert.ToInt32(target[1..], 16), held = Convert.ToInt32(xHolds[1..], 16);
            if (written >= held - 1 && written <= held + 1) xHolds = null;
        }
    }

    // A write to the array or index variable, or a label that a branch can reach, ends the cache.
    void WatchElementCache(string line, string previous, string beforePrevious)
    {
        if (elementCache is not var (array, index, _, _, list)) return;
        if (line.EndsWith(':'))
        {
            // Require: "bxx ok", "jmp destination", "ok:". Only the branch above reaches ok.
            string label = line[..^1];
            if (!(previous.StartsWith("jmp ") && beforePrevious.EndsWith(" " + label))) elementCache = null;
            return;
        }
        int space = line.IndexOf(' ');
        if (space < 0) return;
        string mnemonic = line[..space], target = line[(space + 1)..];
        if (list && mnemonic is "jsr" or "jsl" or "jmp" or "jml") { elementCache = null; return; }
        if (mnemonic is not ("sta" or "stx" or "sty" or "stz" or "inc" or "dec" or "asl" or "lsr" or "rol" or "ror" or "tsb" or "trb")) return;
        if (!target.StartsWith('$') || target.Contains(',')) return;
        int written;
        try { written = Convert.ToInt32(target[1..], 16); } catch (FormatException) { return; }
        bool Hits(string operand) => operand.StartsWith('$') && Convert.ToInt32(operand[1..], 16) is int at &&
            written >= at - 1 && written <= at + 3;
        if (Hits(array) || Hits(index)) elementCache = null;
    }

    // A struct array: the element count, a zero word, then the elements, cleared.
    void AllocateStructArray(int stride)
    {
        Store(8);
        Code("lda $000a"); Require("beq");
        Code($"lda $0008|sta $0014|sta $0010|lda #{Hex(stride)}|sta $0012");
        MultiplyDimensions();
        Code("clc|adc #$0005"); Require("bcc");
        Code("and #$fffe|clc|adc $0004"); Require("bcc");
        Code("ldx $0004|sta $0004|lda #$0000|pha|txa|pha");
        Code("lda $0014|sta.l $7e0000,x|lda #$0000|sta.l $7e0002,x");
        string clear = Fresh(), done = Fresh();
        Code($"txa|clc|adc #$0004|tax|lda #$0000|{clear}:|cpx $0004|beq {done}|sta.l $7e0000,x|inx|inx|bra {clear}|{done}:");
    }

    // Checks the array and the index found at the given depth of the stack (the array below the index),
    // and leaves in X the address of the element minus 4: its first slot is at $7e0004,x.
    void StructElement(int depth, int slots)
    {
        Settle();
        Code($"lda ${depth + 3:x2},s"); Require("beq");
        Code($"lda ${depth + 5:x2},s|tax"); Require("bne");
        Code($"lda ${depth + 1:x2},s|cmp.l $7e0000,x"); Require("bcc");
        // index * slots by shifts and additions, then * 4. The allocation has checked that it fits.
        Code("sta $0008");
        string bits = Convert.ToString(slots, 2);
        for (int i = 1; i < bits.Length; i++) Code(bits[i] == '1' ? "asl|clc|adc $0008" : "asl");
        Code("asl|asl|stx $000a|clc|adc $000a|tax");
    }

    // Writes a value of the given slots, on top of the stack, through the address or reference below it.
    void StoreThrough(int offset, int slots)
    {
        if (LiteralAddress(slots + 1, out int address))
        {
            int before = waiting.Count;
            StoreStruct(address + offset, slots);
            // Store pushes the values below when one of them reads the destination.
            if (waiting.Count == before - slots) waiting.RemoveAt(waiting.Count - 1);
            else Code("pla|pla");
            return;
        }
        Settle();
        Code($"lda ${4 * slots + 1:x2},s|tax");
        Require("bne");
        for (int k = slots - 1; k >= 0; k--)
            Code($"pla|sta.l ${0x7e0000 + offset + 4 * k:x6},x|pla|sta.l ${0x7e0002 + offset + 4 * k:x6},x");
        Code("pla|pla");
    }

    // Copies argument i from the stack to the callee frame: one slot, or the slots of a struct.
    void StoreArgument(Frame callee, MethodBase target, int i)
    {
        if (callee.Structs != null && callee.Structs.TryGetValue(i, out int rel))
        {
            var type = target.GetParameters()[i - (target.IsStatic ? 0 : 1)].ParameterType;
            StoreStruct(callee.Base + rel, Slots(type));
        }
        else Store(callee.Base + 4 * i);
    }

    void LoadResult(MethodBase target)
    {
        if (target is MethodInfo info && IsGameStruct(info.ReturnType))
            LoadStruct(ReturnBuffer(info.ReturnType), Slots(info.ReturnType));
        else Load(0);
    }
}
