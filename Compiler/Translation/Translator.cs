// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Reflection.Emit;
#nullable enable annotations

// Each method owns an area for its parameters and locals in low WRAM.
// The hardware stack holds the IL values (high word, then low word) and the JSR returns.
// Call cycles are refused as long as frames are not reentrant.
sealed partial class Translator(Assembly assembly, LoRom output, Resources assets,
    Translator.FrameLayout? frameLayout = null, bool firstPass = false)
{
    static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes).GetFields()
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(op => (ushort)op.Value);
    record Frame(int Base, int Args, MethodBody Body, Dictionary<int, int>? Structs = null, Dictionary<Type, int>? Temps = null);
    /// <summary>Addresses of the method frames, planned after a first translation. Static fields
    /// keep the first StaticBytes bytes.</summary>
    public sealed record FrameLayout(int StaticBytes, IReadOnlyDictionary<MethodBase, int> Bases, int DirectPageBytes);
    readonly Dictionary<MethodBase, int> frameBytes = [];
    readonly Dictionary<MethodBase, Frame> frames = [];
    readonly Dictionary<MethodBase, HashSet<MethodBase>> calls = [];
    readonly Queue<MethodBase> pending = [];
    readonly Dictionary<FieldInfo,int> staticFields=[];
    readonly Dictionary<Type,int> initializers=[];
    int ReserveStatic()
    {
        int address = frameLayout == null ? nextFrame : FrameStart + staticBytes;
        staticBytes += 4;
        if (frameLayout != null && staticBytes > frameLayout.StaticBytes)
            throw new InvalidOperationException("The second translation reserved more static fields than the first.");
        nextFrame = Math.Max(nextFrame, address + 4);
        if(!firstPass && nextFrame>FrameLimit) throw new NotSupportedException("Out of memory for static fields.");
        return address;
    }
    int staticBytes;
    /// <summary>Low WRAM address of the transfer queue of Video.QueueVram, if the game uses it:
    /// an 8-byte header cleared at startup, then 16 entries of 8 bytes.</summary>
    public int? TransferQueue { get; private set; }
    /// <summary>Echo delay reserved in audio RAM, in steps of 16 ms and 2 KB: the longest constant passed to Audio.EnableEcho.</summary>
    public int EchoSteps { get; private set; }
    readonly List<int> clearedStatics = [];
    int ReserveTransferQueue()
    {
        if (TransferQueue is int known) return known;
        int start = ReserveStatic();
        clearedStatics.Add(start);
        clearedStatics.Add(ReserveStatic());
        for (int i = 0; i < 32; i++) ReserveStatic();
        TransferQueue = start;
        return start;
    }
    void InitializeType(Type type,MethodBase caller)
    {
        var ctor=type.TypeInitializer;
        if(ctor==null || ctor==caller) return;
        if(!initializers.TryGetValue(type,out int guard)) initializers[type]=guard=ReserveStatic();
        string done=Fresh();
        Code($"lda {Hex(guard)}|bne {done}|inc {Hex(guard)}");
        Call(caller,ctor,"call");
        Place(done);
    }
    // Frames grow up from OAM while the hardware stack grows down from $1fff.
    const int FrameLimit = 0x1800, FrameStart = 0x0420;
    int nextFrame = FrameStart;
    /// <summary>Low WRAM used by static fields and method frames, and its limit.</summary>
    public (int Used, int Limit) Variables => (nextFrame - FrameStart + (frameLayout?.DirectPageBytes ?? 0),
        FrameLimit - FrameStart + DirectPageEnd - DirectPageStart);
    // Direct page bytes free for frames: $00-$1f are the translator's scratch, $20-$27 the audio installer's.
    const int DirectPageStart = 0x28, DirectPageEnd = 0x100;
    /// <summary>Deepest hardware stack use from Main, and its limit.</summary>
    public (int Used, int Limit) Stack { get; private set; }
    /// <summary>Code bytes and static frame bytes of each translated method, for snes-code.json.</summary>
    public List<(string Method, string Label, int Code, int Variables)> MethodSizes { get; } = [];
    int StaticAddress(FieldInfo field)
    {
        if (!staticFields.TryGetValue(field, out int address))
        {
            staticFields[field] = address = ReserveStatic();
            // The other slots of a struct follow; the startup code clears them all.
            for (int k = 1; k < Slots(field.FieldType); k++) clearedStatics.Add(ReserveStatic());
        }
        return address;
    }
    int serial;
    readonly Dictionary<Type,int> tags = [];
    static bool HasTag(Type t) => t.BaseType != typeof(object) || t.GetMethods(BindingFlags.Instance |
        BindingFlags.Public | BindingFlags.NonPublic).Any(m=>m.IsVirtual && m.DeclaringType!=typeof(object));
    int Tag(Type type)
    {
        if(!tags.TryGetValue(type,out int tag)) tags[type]=tag=checked(tags.Count+1);
        return tag;
    }
    // The methods of FixedList<int> and FixedList<Position> share their token: a number per closed class
    // tells them apart.
    static readonly Dictionary<Type, int> closedClasses = [];
    static string Name(MethodBase m)
    {
        if (m.DeclaringType is not { IsGenericType: true } type) return "fn_" + m.MetadataToken;
        lock (closedClasses)
        {
            if (!closedClasses.TryGetValue(type, out int number)) closedClasses[type] = number = closedClasses.Count;
            return "fn_" + m.MetadataToken + "_" + number;
        }
    }
    static bool Result(MethodBase m) => m is MethodInfo info && info.ReturnType != typeof(void);
    static string Hex(int n) => "$" + n.ToString("x4");
    readonly LoRom parent=output;
    LoRom rom=output;
    readonly HashSet<string> nativeCalls=[];
    // Values waiting to be pushed: the top of the IL stack, above the hardware stack.
    // Load and Constant only note a variable or a literal here. Store copies the top value
    // straight to its destination. Any other code, label or data first pushes them, in
    // order, exactly as Load and Constant used to do, so the generated code is never worse.
    readonly List<(bool Literal, int Value)> waiting = [];
    void Settle()
    {
        if (waiting.Count == 0) return;
        var values = waiting.ToList();
        waiting.Clear();
        foreach (var (literal, value) in values)
        {
            if (literal) Raw($"pea {Hex((int)((uint)value >> 16))}|pea {Hex(value & 65535)}");
            else if (value <= 0xfc) Raw($"pei (${value + 2:x2})|pei (${value:x2})");
            else Raw($"lda {Hex(value + 2)}|pha|lda {Hex(value)}|pha");
        }
    }
    /// <summary>Places a label after pushing the waiting values.</summary>
    void Place(string label) { Settle(); elementCache = null; xHolds = null; rom.Label(label); }
    void Code(string instructions)
    {
        Settle();
        Raw(instructions);
    }
    void Raw(string instructions)
    {
        foreach(string instruction in instructions.Split('|'))
        {
            string line=instruction;
            // "jsr.local" and "rts.local": a subroutine inside one native body, which stays in its bank.
            bool local = line == "rts.local" || line.StartsWith("jsr.local ");
            if (local) line = line.Replace(".local", "");
            WatchElementCache(line, lastLines.Previous, lastLines.BeforePrevious);
            WatchX(line, line.EndsWith(':') && lastLines.Previous.StartsWith("jmp ") && lastLines.BeforePrevious.EndsWith(" " + line[..^1]));
            lastLines = (line, lastLines.Previous);
            if(!local && parent.MultiBank && rom!=parent)
            {
                if(line=="rts") line="rtl";
                else if(line is "jmp fault" or "jmp stop") line="jml "+line[4..];
                else if(line.StartsWith("jsr "))
                {
                    string target=line[4..];
                    if(target.StartsWith("fn_")) line="jsl "+target;
                    else { nativeCalls.Add(target); line="jsl bridge_"+target; }
                }
            }
            rom.Queue(line);
        }
    }
    (string Previous, string BeforePrevious) lastLines = ("", "");
    string Fresh() => "internal_" + serial++;
    void Require(string condition, string destination = "fault")
    {
        string ok = Fresh();
        Code($"{condition} {ok}|jmp {destination}|{ok}:");
    }
    void TypeCheck(Type t)
    {
        if (t == typeof(byte) || t == typeof(ushort)) return;
        if (t.IsArray && t.GetArrayRank() == 2 && IsPackedNumber(t.GetElementType()!)) return;
        if (t.IsArray && t.GetArrayRank() == 2 && IsStruct(t.GetElementType()!))
            throw new ProfileException(ProfileCodes.Type, $"Two-dimensional array of structs not available on the Super NES: {t.GetElementType()!.Name}[,]. Use a one-dimensional array indexed by row * columns + column.");
        if (t.IsSZArray && !t.GetElementType()!.IsArray) { TypeCheck(t.GetElementType()!); return; }
        if (AcceptStruct(t)) return;
        if (t == typeof(string) || t == typeof(int) || t == typeof(bool) || t == typeof(void)) return;
        // A reference returned by a method or kept in a ref local: a 4-byte address, like a struct address.
        if (t.IsByRef) { TypeCheck(t.GetElementType()!); return; }
        // A closed generic class, such as FixedList<Position>, derived directly from object.
        if (t.IsClass && t.IsConstructedGenericType && t.Assembly == assembly && t.BaseType == typeof(object) && !typeof(Delegate).IsAssignableFrom(t))
        {
            foreach (var argument in t.GetGenericArguments())
            {
                if (argument.IsArray) throw ProfileCodes.TypeError(t);
                TypeCheck(argument);
            }
            return;
        }
        if (t.IsClass && t.Assembly == assembly && !t.IsGenericType && !typeof(Delegate).IsAssignableFrom(t)
            && !t.IsExplicitLayout && t.GetMethod("Finalize",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) == null) { if(t.BaseType != typeof(object)) TypeCheck(t.BaseType!); return; }
        throw ProfileCodes.TypeError(t);
    }
    Frame Register(MethodBase m)
    {
        if (frames.TryGetValue(m, out var existing)) return existing;
        TypeCheck(m.DeclaringType!);
        if (m.Module.Assembly != assembly || m.IsAbstract || m.IsGenericMethod ||
            m.GetMethodBody() is not MethodBody body ||
            m.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Synchronized))
            throw new NotSupportedException($"Method outside the SNES profile: {m}");
        // These refusals concern the method's own code: report them there, not at the call.
        if (body.ExceptionHandlingClauses.Count != 0)
            throw new SourceException(ProfileCodes.Exception, "try, catch, finally and using are not available on the Super NES",
                m, body.ExceptionHandlingClauses.Min(c => c.TryOffset));
        try
        {
            foreach (var p in m.GetParameters()) TypeCheck(p.ParameterType);
            if (m is MethodInfo info) TypeCheck(info.ReturnType);
        }
        catch (ProfileException error) { throw SourceException.At(error, m, -1); }
        foreach (var v in body.LocalVariables)
            try { TypeCheck(v.LocalType); }
            catch (ProfileException error)
            { throw SourceException.At(error, m, SourceLocations.FirstLocalUse(body.GetILAsByteArray()!, v.LocalIndex)); }
        int args = m.GetParameters().Length + (m.IsStatic ? 0 : 1);
        int start = nextFrame;
        if (frameLayout != null && !frameLayout.Bases.TryGetValue(m, out start))
            throw new InvalidOperationException($"The second translation found a new method: {m}");
        Frame frame;
        // The native sprite-range writer uses the evaluation stack; the index pool
        // uses registers. Neither needs a static frame for arguments or locals.
        int size = 0;
        if (m != rangeDrawMethod && !UsesNativeIndexPool(m))
        {
            int locals = UsesNativeAreaTraversal(m) || UsesNativeTileLookup(m) ? 0 : body.LocalVariables.Count;
            if (UsesNativeUniformArea(m)) locals = Math.Max(locals, UniformAreaLocals);
            size = 4 * (args + locals);
        }
        var (structs, temps, structBytes) = size == 0 ? (new Dictionary<int, int>(), new Dictionary<Type, int>(), 0) : StructStorage(m, body, args, size);
        size += structBytes;
        frame = new Frame(start, args, body, structs, temps);
        nextFrame = Math.Max(nextFrame, start + size);
        if (!firstPass && nextFrame > FrameLimit) throw new NotSupportedException("Out of memory for method frames.");
        frameBytes.Add(m, size);
        frames.Add(m, frame);
        calls[m] = [];
        pending.Enqueue(m);
        return frame;
    }
    static Resources.PoseSheetOptions PoseSheetOptions(CustomAttributeData poses)
    {
        object Named(string name) => poses.NamedArguments.Where(a => a.MemberName == name).Select(a => a.TypedValue.Value).FirstOrDefault();
        var args = poses.ConstructorArguments;
        return new Resources.PoseSheetOptions(
            (int)args[1].Value!, (int)args[2].Value!, (int?)Named("SpriteSize") ?? 0, (bool?)Named("Columns") ?? false,
            (int?)Named("PoseCount") ?? 0, (string)Named("Transitions") ?? "", (bool?)Named("KeepColorIndexes") ?? false,
            (string)Named("SharedPalette") ?? "", (string)Named("ReservedColorIndexes") ?? "");
    }

    // The ldstr of the PNG path of each Graphics.LoadSheet call with a shared palette, by method and IL offset after the
    // instruction, with the palette name; the ldstr of the palette name, which gives null at run time.
    readonly Dictionary<(Module, int, int), string> sharedSheetPaths = [];
    // The ldstr of the PNG path of each Graphics.LoadPoseBlock call, with its pose sheet.
    readonly Dictionary<(Module, int, int), Resources.PoseSheetOptions> poseBlockPaths = [];
    readonly HashSet<(Module, int, int)> sharedSheetNames = [];
    // True when the program calls Graphics.LoadPoses: PoseSheet.Draw and Write then also read the tile of each sprite of
    // each pose from poseSprites. Known before translation, so that both passes emit the same code.
    bool compactPoses;

    // Every [PoseSheet] with a SharedPalette and every Graphics.LoadSheet call with a shared palette, before translation:
    // a shared palette holds the colors of all its sheets, wherever they are declared.
    void DeclarePoseSheets()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        sharedSheetPaths.Clear();
        poseBlockPaths.Clear();
        sharedSheetNames.Clear();
        compactPoses = false;
        foreach (var type in assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(all))
            {
                if (!method.IsStatic) continue;
                var poses = method.CustomAttributes.SingleOrDefault(a => a.AttributeType.FullName == "SuperNes.PoseSheetAttribute");
                if (poses == null) continue;
                assets.DeclarePoseSheet((string)poses.ConstructorArguments[0].Value!, PoseSheetOptions(poses));
            }
            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                if (method.GetMethodBody()?.GetILAsByteArray() is not byte[] il) continue;
                foreach (var (pathEnd, path, nameEnd, name, size, compact) in SourceLocations.SharedSheetCalls(method, il))
                {
                    // A LoadPoseBlock sheet is a [PoseSheet] of square poses, one sprite each; a LoadPoses sheet, one of
                    // poses cut into sprites of the given size.
                    var poses = size is not var (width, height, sprite) ? null : new Resources.PoseSheetOptions(width, height, sprite, false, 0, "", SharedPalette: name ?? "");
                    compactPoses |= compact;
                    try
                    {
                        if (poses != null) assets.DeclarePoseSheet(path, poses);
                        else assets.DeclareSharedSheet(path, name);
                    }
                    catch (InvalidDataException e) { throw new SourceException(ProfileCodes.Other, e.Message, method, pathEnd - 5); }
                    if (poses != null) poseBlockPaths[(method.Module, method.MetadataToken, pathEnd)] = poses;
                    else sharedSheetPaths[(method.Module, method.MetadataToken, pathEnd)] = name;
                    if (nameEnd >= 0) sharedSheetNames.Add((method.Module, method.MetadataToken, nameEnd));
                }
            }
        }
    }

    public void Generate()
    {
        var main = assembly.EntryPoint!;
        DeclarePoseSheets();
        if (!main.IsStatic || main.GetParameters().Length != 0 || Result(main))
            throw new SourceException(ProfileCodes.EntryPoint, "The game must start in a static void Main() method without parameters. Put the game code in this method.", main, -1);
        try { Register(main); }
        catch (NotSupportedException error) when (error is not SourceException)
        { throw SourceException.At(error, main, -1); }
        Place("main");
        Code($"{(parent.MultiBank?"jsl":"jsr")} {Name(main)}|jmp stop");
        // Read only calls SDK sampling helpers. Emit it after discovering all game
        // callers so ordinary controllers retain the original sampling-only code.
        var controller = assembly.GetType("SuperNes.Controller");
        var read = controller?.GetMethod("Read", Type.EmptyTypes);
        var sample = controller?.GetMethod("Sample", BindingFlags.NonPublic | BindingFlags.Instance);
        var twoPorts = controller?.GetMethod("SampleTwoPorts", BindingFlags.NonPublic | BindingFlags.Instance);
        // Read is emitted last, so every game call to Multitap.Detect is known by then.
        bool UsesMultitap() => frames.Keys.Any(m => m.DeclaringType?.FullName == "SuperNes.Multitap" && m.Name == "Detect");
        bool readPending = false;
        while (pending.Count != 0 || readPending)
        {
            if (pending.TryDequeue(out var method))
            {
                if (method == read) { readPending = true; continue; }
                rom = parent.SectionMethode();
                int start = rom.Position;
                if (method == sample && twoPorts != null && !UsesMultitap()) Emit(method, twoPorts.GetMethodBody());
                else Emit(method);
                if (waiting.Count != 0) throw new InvalidOperationException($"Values left on the IL stack after {method}.");
                RecordSize(method, rom.Position - start);
            }
            else
            {
                readPending = false;
                var body = (UsesMultitap() || twoPorts == null ? sample : twoPorts)?.GetMethodBody();
                bool repeats = frames.Keys.Any(m => m.DeclaringType == controller && m.Name == "IsButtonRepeated");
                rom = parent.SectionMethode();
                int start = rom.Position;
                Emit(read!, repeats ? null : body);
                RecordSize(read!, rom.Position - start);
            }
        }
        if (frames.Keys.Any(method => method.DeclaringType?.FullName == "SuperNes.Graphics" && method.Name == "LoadBackdrop"))
            assets.PrepareBackdrops();
        rom=parent;
        foreach(string native in nativeCalls) Code($"bridge_{native}:|jsr {native}|rtl");
        if (dynamicDraw != null) Code(dynamicDraw);
        if(staticFields.Count+initializers.Count+clearedStatics.Count>0)
        {
            rom.MoveEntry("main","main_after_init");
            foreach(int addr in staticFields.Values.Concat(initializers.Values).Concat(clearedStatics)) Code($"stz {Hex(addr)}|stz {Hex(addr+2)}");
            Code("jmp main_after_init");
        }
        var lengths = new Dictionary<MethodBase,int>();
        var visiting = new HashSet<MethodBase>();
        int StackBytes(MethodBase m)
        {
            if (lengths.TryGetValue(m, out int known)) return known;
            if (!visiting.Add(m)) throw new SourceException(ProfileCodes.Recursion, "Recursive call outside the profile: a method cannot call itself, directly or through other methods.", m, -1);
            int below = calls[m].Select(StackBytes).DefaultIfEmpty().Max();
            visiting.Remove(m);
            return lengths[m] = 4 * Math.Max(frames[m].Body.MaxStackSize, stackSlots.GetValueOrDefault(m)) + 8 + below;
        }
        Stack = (StackBytes(main), Math.Min(4096, 0x2000 - nextFrame - 8));
        if (!firstPass && Stack.Used > Stack.Limit) throw new NotSupportedException("Not enough hardware stack.");
    }
    /// <summary>After a first translation, places each frame just above the frames of all its callers.
    /// Methods that are never active at the same time then share the same bytes. Recursion is refused,
    /// so the call graph has no cycle. Null when a method has no known caller: frames stay separate.</summary>
    public FrameLayout? PlanSharedFrames()
    {
        var main = assembly.EntryPoint!;
        var callers = frames.Keys.ToDictionary(m => m, _ => new List<MethodBase>());
        foreach (var (caller, targets) in calls)
            foreach (var target in targets) callers[target].Add(caller);
        if (callers.Any(c => c.Key != main && c.Value.Count == 0)) return null;
        // Each frame starts at an offset just above the frames of all its callers.
        var offsets = new Dictionary<MethodBase, int>();
        int Offset(MethodBase m) => offsets.TryGetValue(m, out int known) ? known
            : offsets[m] = callers[m].Select(c => Offset(c) + frameBytes[c]).DefaultIfEmpty().Max();
        // The frames that end within the free direct page go there: the methods near Main, whose
        // variables live across the whole frame loop. The others keep their offsets in low WRAM,
        // shifted down to the first of them. Two frames active together have disjoint offsets,
        // so they are disjoint in both areas, and the two areas never meet.
        var bases = new Dictionary<MethodBase, int>();
        int page = 0;
        foreach (var m in frames.Keys)
            if (DirectPageStart + Offset(m) + frameBytes[m] <= DirectPageEnd)
            {
                bases[m] = DirectPageStart + Offset(m);
                page = Math.Max(page, Offset(m) + frameBytes[m]);
            }
        var rest = frames.Keys.Where(m => !bases.ContainsKey(m)).ToList();
        int cut = rest.Select(Offset).DefaultIfEmpty().Min();
        int start = FrameStart + staticBytes;
        foreach (var m in rest) bases[m] = start + Offset(m) - cut;
        return new FrameLayout(staticBytes, bases, page);
    }
    static FieldInfo[] Fields(Type t)
    {
        if(t==typeof(object)) return [];
        return [..Fields(t.BaseType!),..t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.DeclaredOnly).OrderBy(f=>f.MetadataToken)];
    }
    void Load(int addr) => waiting.Add((false, addr));
    void Constant(int value) => waiting.Add((true, value));
    void Store(int addr)
    {
        if (waiting.Count == 0) { Raw($"pla|sta {Hex(addr)}|pla|sta {Hex(addr+2)}"); return; }
        var (literal, value) = waiting[^1];
        static bool Overlap(int a, int b) => a < b + 4 && b < a + 4;
        // A value that only partly overlaps its destination goes through the stack.
        if (!literal && value != addr && Overlap(value, addr)) { Settle(); Store(addr); return; }
        waiting.RemoveAt(waiting.Count - 1);
        // The values below must still read what the variable holds before this store.
        if (waiting.Any(w => !w.Literal && Overlap(w.Value, addr))) Settle();
        if (!literal)
        {
            if (value != addr) Raw($"lda {Hex(value)}|sta {Hex(addr)}|lda {Hex(value+2)}|sta {Hex(addr+2)}");
            return;
        }
        int low = value & 65535, high = (int)((uint)value >> 16);
        Raw(low == 0 ? $"stz {Hex(addr)}" : $"lda #{Hex(low)}|sta {Hex(addr)}");
        Raw(high == 0 ? $"stz {Hex(addr+2)}" : high == low ? $"sta {Hex(addr+2)}" : $"lda #{Hex(high)}|sta {Hex(addr+2)}");
    }
    void Reference()
    {
        Code("plx|pla|txa");
        Require("bne");
    }
    // A branch can jump straight to the second instruction of a potential pair
    // (for example after a conditional expression). Never fuse across that boundary.
    static HashSet<int> BranchTargets(byte[] il, int locals, out HashSet<int> initialized)
    {
        var targets = new HashSet<int>();
        initialized = [];
        var seen = new HashSet<int>();
        bool straightLine = locals != 0;
        using var r = new BinaryReader(new MemoryStream(il));
        while (r.BaseStream.Position < il.Length)
        {
            int id = r.ReadByte();
            if (id == 0xfe) id = 0xfe00 | r.ReadByte();
            var operand = Codes[(ushort)id].OperandType;
            if (straightLine)
            {
                // In the entry block, an unconditional first store dominates
                // all later reads. Keep zero-initialization for every other local.
                int p = (int)r.BaseStream.Position;
                int local = id switch {
                    >= 0x06 and <= 0x09 => id - 0x06, >= 0x0a and <= 0x0d => id - 0x0a,
                    0x11 or 0x12 or 0x13 => il[p],
                    0xfe0c or 0xfe0d or 0xfe0e => BitConverter.ToUInt16(il, p), _ => -1 };
                if (local >= 0 && seen.Add(local) && (id is >= 0x0a and <= 0x0d or 0x13 or 0xfe0e))
                    initialized.Add(local);
                if (Codes[(ushort)id].FlowControl is FlowControl.Branch or FlowControl.Cond_Branch or FlowControl.Return or FlowControl.Throw)
                    straightLine = false;
            }
            if (operand is OperandType.ShortInlineBrTarget or OperandType.InlineBrTarget)
            {
                int delta = operand == OperandType.InlineBrTarget ? r.ReadInt32() : r.ReadSByte();
                targets.Add((int)r.BaseStream.Position + delta);
                continue;
            }
            int size = operand switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                // Switch is outside the profile; the ordinary emitter reports the offending IL.
                OperandType.InlineSwitch => checked(r.ReadInt32() * 4),
                _ => 4
            };
            r.BaseStream.Position += size;
        }
        return targets;
    }

    // Consume a frame slot or literal directly where the 65816 has a matching
    // addressing mode. The unconsumed left operand is still on the IL stack.
    bool TryUseOperand(byte[] il, BinaryReader r, HashSet<int> targets, int value, bool literal, MethodBase method)
    {
        int pos = (int)r.BaseStream.Position;
        if (pos == il.Length || targets.Contains(pos)) return false;
        int next = il[pos];
        if (literal && next == 0x6f && TryInputBranch(il, r, targets, method, value)) return true;
        if (literal && next == 0x28 &&
            TryCameraViewport(method.ResolveMethod(BitConverter.ToInt32(il, pos + 1))!, value))
        {
            r.BaseStream.Position += 5;
            return true;
        }
        if (next == 0x28 && IsCameraProjection(method.ResolveMethod(BitConverter.ToInt32(il, pos + 1))!))
        {
            string rightLow = literal ? "#" + Hex(value & 65535) : Hex(value);
            string rightHigh = literal ? "#" + Hex((int)((uint)value >> 16)) : Hex(value + 2);
            Code($"sec|pla|sbc {rightLow}|tay|pla|sbc {rightHigh}|pha|phy");
            r.BaseStream.Position += 5;
            return true;
        }
        if (!literal && TryIndexPoolSlot(il, r, targets, method, value)) return true;
        if (!literal && next == 0x6f && TryRangeBoundary(il, r, method, value)) return true;
        if (!literal && TryConstantMetaspriteDraw(il, r, targets, value, method)) return true;
        if (TryConstantRandom(il, r, targets, value, literal, method)) return true;
        if (!literal && TryAdjustField(il, r, targets, method, value)) return true;
        if (!literal && next is 0x7b or 0x28 or 0x6f)
        {
            int token = BitConverter.ToInt32(il, pos + 1);
            var field = next == 0x7b ? method.ResolveField(token) :
                AccessorField(method.ResolveMethod(token)!, false);
            // A plain call such as ToPixels(local) can consume the scalar below.
            if (field == null)
                return next == 0x28 && TryScalarTail(il, r, targets, method, pos,
                    Hex(value), Hex(value + 2), Hex(value + 1));
            TypeCheck(field.FieldType);
            TypeCheck(field.DeclaringType!);
            if (IsStruct(field.FieldType)) return false;
            int offset = FieldOffset(field);
            if (offset < 0) throw new NotSupportedException(field.Name);
            if (field.FieldType.IsSZArray && TryReadVector(il, r, targets, pos + 5, method, value, offset))
                return true;
            Code($"ldx {Hex(value)}"); Require("bne");
            string fieldLow = $"${0x7e0000 + offset:x6},x", fieldHigh = $"${0x7e0002 + offset:x6},x";
            if (TryScalarTail(il, r, targets, method, pos + 5, fieldLow, fieldHigh, $"${0x7e0001 + offset:x6},x")) return true;
            Code($"lda.l {fieldHigh}|pha|lda.l {fieldLow}|pha");
            r.BaseStream.Position += 5;
            return true;
        }

        if (!literal && TryReadVector(il, r, targets, pos, method, value)) return true;
        if (literal && TryConstantShift(next, value))
        {
            r.BaseStream.Position++;
            return true;
        }

        string low = literal ? "#" + Hex(value & 65535) : Hex(value);
        string high = literal ? "#" + Hex((int)((uint)value >> 16)) : Hex(value + 2);
        if (TryScalarTail(il, r, targets, method, pos, low, high, literal ? "#" + Hex((value >> 8) & 65535) : Hex(value + 1))) return true;
        // Only relational branches: br/leave and single-operand truth tests
        // don't consume a pair. Short and long encodings have parallel opcodes.
        if (next is >= 0x2e and <= 0x37 or >= 0x3b and <= 0x44)
        {
            var branch = Codes[(ushort)next];
            r.BaseStream.Position++;
            int delta = branch.OperandType == OperandType.InlineBrTarget ? r.ReadInt32() : r.ReadSByte();
            CompareOperand(branch.Name!.Replace(".s", ""), low, high, Name(method) + "_" + (r.BaseStream.Position + delta));
            return true;
        }

        string operation = next switch
        {
            0x58 => "adc", 0x59 => "sbc", 0x5f => "and", 0x60 => "ora", 0x61 => "eor",
            _ => null
        };
        if (operation == null) return false;
        if (operation == "adc") Code("clc");
        if (operation == "sbc") Code("sec");
        Code($"pla|{operation} {low}|tay|pla|{operation} {high}|pha|phy");
        r.BaseStream.Position++;
        return true;
    }

    // Read a vector indexed by a frame slot, including arrays held in an object's
    // fields. Keep its header in X and the index in A instead of stacking both.
    bool TryReadVector(byte[] il, BinaryReader r, HashSet<int> targets, int pos, MethodBase method, int source, int field = -1)
    {
        var frame = frames[method];
        if (pos >= il.Length || targets.Contains(pos)) return false;
        int load = il[pos++];
        int slot;
        switch (load)
        {
            case >= 0x02 and <= 0x05: slot = load - 0x02; break; // ldarg.0..3
            case >= 0x06 and <= 0x09: slot = frame.Args + load - 0x06; break; // ldloc.0..3
            case 0x0e: slot = il[pos++]; break; // ldarg.s
            case 0x11: slot = frame.Args + il[pos++]; break; // ldloc.s
            default: return false;
        }
        if (pos >= il.Length || targets.Contains(pos)) return false;
        int end = pos + 1;
        int bytes = il[pos] switch
        {
            0x91 => 1, 0x93 => 2, 0x94 or 0x9a => 4, // ldelem.u1/u2/i4/ref
            _ => 0
        };
        // A nonvirtual getter returning this.vector[index] can share the same
        // checked array read without passing the receiver and index on the stack.
        if (bytes == 0 && field < 0 && il[pos] is 0x28 or 0x6f &&
            method.ResolveMethod(BitConverter.ToInt32(il, pos + 1)) is MethodInfo getter &&
            getter.Module.Assembly == assembly && !getter.IsStatic && !getter.IsVirtual &&
            !getter.IsGenericMethod && getter.DeclaringType!.TypeInitializer == null &&
            getter.ReturnType == typeof(int) && getter.GetParameters() is [{ ParameterType: var indexType }] &&
            indexType == typeof(int) && !getter.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Synchronized) &&
            getter.GetMethodBody() is MethodBody body && body.ExceptionHandlingClauses.Count == 0 &&
            body.GetILAsByteArray() is [0x02, 0x7b, _, _, _, _, 0x03, 0x94, 0x2a] getterIl)
        {
            var vector = getter.ResolveField(BitConverter.ToInt32(getterIl, 2))!;
            if (vector.FieldType != typeof(int[])) return false;
            field = FieldOffset(vector);
            if (field < 0) return false;
            bytes = 4;
            end = pos + 5;
        }
        if (bytes == 0) return false;

        string array = Hex(source);
        Code($"ldx {array}"); Require("bne");
        if (field >= 0)
        {
            Code($"lda.l ${0x7e0000 + field:x6},x|tax"); Require("bne");
            array = "$08";
            Code($"stx {array}");
        }
        int index = frame.Base + 4 * slot;
        Code($"lda {Hex(index + 2)}"); Require("beq");
        Code($"lda {Hex(index)}|cmp.l $7e0000,x"); Require("bcc");
        if (bytes >= 2) Code("asl");
        if (bytes == 4) Code("asl");
        Code($"clc|adc {array}|tax");
        if (il[pos] == 0x9a && field < 0 && TryInPlaceObjectField(il, r, targets, method, frame, end)) return true;
        if (bytes == 4 && TryScalarTail(il, r, targets, method, end, "$7e0004,x", "$7e0006,x", "$7e0005,x"))
            return true;
        Code(bytes == 4 ? "lda.l $7e0006,x|pha" : "pea $0000");
        Code("lda.l $7e0004,x");
        if (bytes == 1) Code("and #$00ff");
        Code("pha");
        r.BaseStream.Position = end;
        return true;
    }

    // Treat multiplication by a single set bit as an unchecked left shift.
    // C# signed division rounds toward zero; a negative dividend needs a bias.
    bool TryConstantShift(int opcode, int value)
    {
        bool left, signed;
        bool divide = opcode == OpCodes.Div.Value || opcode == OpCodes.Div_Un.Value;
        int bits;
        if (opcode == OpCodes.Mul.Value || divide)
        {
            uint scale = (uint)value;
            if (!System.Numerics.BitOperations.IsPow2(scale) || (opcode == OpCodes.Div.Value && value < 0))
                return false;
            bits = System.Numerics.BitOperations.TrailingZeroCount(scale);
            left = !divide;
            signed = opcode == OpCodes.Div.Value;
        }
        else
        {
            if (opcode != OpCodes.Shl.Value && opcode != OpCodes.Shr.Value && opcode != OpCodes.Shr_Un.Value)
                return false;
            bits = value & 31;
            left = opcode == OpCodes.Shl.Value;
            signed = opcode == OpCodes.Shr.Value;
        }
        if (bits == 0) return true;
        // Pixel-to-cell conversions usually shift a nonnegative 16-bit coordinate.
        // Keep it in A throughout; larger and negative values use the full Int32 path.
        string wordDone = null;
        if (!left && bits <= 7)
        {
            string wide = Fresh();
            wordDone = Fresh();
            Code($"plx|pla|bne {wide}|txa");
            for (int i = 0; i < bits; i++) Code("lsr");
            Code($"pea $0000|pha|jmp {wordDone}|{wide}:|pha|phx");
        }
        Store(0x14);
        if (divide && signed)
        {
            uint mask = (1u << bits) - 1;
            string ready = Fresh();
            Code($"lda $16|bpl {ready}|clc|lda $14|adc #{Hex((int)(mask & 65535))}|sta $14|lda $16|adc #{Hex((int)(mask >> 16))}|sta $16|{ready}:");
        }

        // Move whole bytes by reading the same little-endian word at an offset,
        // with zero/sign padding on the appropriate side. At most 7 bits remain.
        int bytes = bits >> 3;
        int addr = left ? 0x14 - bytes : 0x14 + bytes;
        if (bytes != 0)
        {
            if (left)
            {
                Code("stz $12");
                if (bytes == 3) Code("stz $10");
            }
            else if (signed)
            {
                string pad = Fresh();
                Code($"ldx #$0000|lda $16|bpl {pad}|dex|{pad}:|stx $18");
                if (bytes == 3) Code("stx $1a");
            }
            else
            {
                Code("stz $18");
                if (bytes == 3) Code("stz $1a");
            }
        }
        int remaining = bits & 7;
        if (remaining > 0)
        {
            string lo = "$" + addr.ToString("x2"), hi = "$" + (addr + 2).ToString("x2");
            string step = left ? $"asl {lo}|rol {hi}" :
                signed ? $"lda {hi}|cmp #$8000|ror {hi}|ror {lo}" : $"lsr {hi}|ror {lo}";
            if (remaining <= 2)
                for (int i = 0; i < remaining; i++) Code(step);
            else
            {
                string again = Fresh();
                Code($"ldx #{Hex(remaining)}|{again}:|{step}|dex|bne {again}");
            }
        }
        Load(addr);
        if (wordDone != null) Place(wordDone);
        return true;
    }

    void CompareOperand(string test, string low, string high, string target)
    {
        if (test is "beq" or "bne.un")
        {
            Code($"pla|eor {low}|sta $00|pla|eor {high}|ora $00");
            Require(test == "beq" ? "bne" : "beq", target);
            return;
        }

        // low CMP supplies the borrow to high SBC. Reverse the operands to
        // express > and <= via < and >=. PLA and TYA preserve overflow/carry.
        bool reverse = test is "bgt" or "ble" or "bgt.un" or "ble.un";
        if (reverse)
            Code($"lda {low}|cmp $01,s|lda {high}|sbc $03,s|tay|pla|pla|tya");
        else
            Code($"pla|cmp {low}|pla|sbc {high}");
        bool less = test is "blt" or "bgt" or "blt.un" or "bgt.un";
        if (test.EndsWith(".un"))
            Require(less ? "bcs" : "bcc", target);
        else
        {
            string sign = Fresh();
            Code($"bvc {sign}|eor #$8000|{sign}:");
            Require(less ? "bpl" : "bmi", target);
        }
    }

    void RecordSize(MethodBase m, int code)
    {
        MethodSizes.Add(($"{m.DeclaringType?.FullName}.{m.Name}", Name(m), code, frameBytes[m]));
    }

    void Emit(MethodBase m, MethodBody alternateBody = null)
    {
        Frame f = frames[m];
        if (alternateBody != null) f = f with { Body = alternateBody };
        Place(Name(m));
        InitializeType(m.DeclaringType!,m);
        if (EmitSdkBody(m, f)) return;
        var il = f.Body.GetILAsByteArray()!;
        var targets = BranchTargets(il, f.Body.LocalVariables.Count, out _);
        var zero = LocalsNeedingZero(il, f.Body.LocalVariables.Count);
        StructFlow? structFlow = null;
        if (UsesStructs)
        {
            structFlow = StructStacks(m, f.Body);
            stackSlots[m] = structFlow.MaxSlots;
        }
        for (int i = 0; i < f.Body.LocalVariables.Count; i++)
            if (zero.Contains(i) && f.Structs != null && f.Structs.TryGetValue(f.Args + i, out int rel))
                for (int b = 0; b < 4 * Slots(f.Body.LocalVariables[i].LocalType); b += 2) Code($"stz {Hex(f.Base + rel + b)}");
            else if (zero.Contains(i))
                Code($"stz {Hex(f.Base + 4*(f.Args+i))}|stz {Hex(f.Base + 4*(f.Args+i)+2)}");
        using var r = new BinaryReader(new MemoryStream(il));
        while (r.BaseStream.Position < r.BaseStream.Length)
        {
            long offset = r.BaseStream.Position;
            string Label(long pos) => Name(m) + "_" + pos;
            // Only branch targets need a label. Other instructions stay unlabeled,
            // so Peephole can work across them.
            if (offset == 0 || targets.Contains((int)offset)) Place(Label(offset));
            ushort id = r.ReadByte();
            if (id == 0xfe) id = (ushort)(0xfe00 | r.ReadByte());
            var op = Codes[id];
            string n = op.Name!;
            int Index() => n.EndsWith(".s") ? r.ReadByte() : char.IsDigit(n[^1]) ? n[^1]-'0' : r.ReadUInt16();
            try
            {
                if (structFlow != null && TryStruct(n, il, r, m, f, structFlow, (int)offset, targets)) continue;
                if (n.StartsWith("ldc.i4"))
                {
                    int value = n switch { "ldc.i4" => r.ReadInt32(), "ldc.i4.s" => r.ReadSByte(),
                        "ldc.i4.m1" => -1, _ => n[^1]-'0' };
                    if (!TryUseOperand(il, r, targets, value, true, m)) Constant(value);
                }
                else if (n == "ldarg" || n.StartsWith("ldarg.") || n == "ldloc" || n.StartsWith("ldloc."))
                {
                    int addr = f.Base + 4 * (Index() + (n.StartsWith("ldloc") ? f.Args : 0));
                    if (!TryUseOperand(il, r, targets, addr, false, m)) Load(addr);
                }
                else if (n == "stloc" || n.StartsWith("stloc.")) Store(f.Base + 4*(f.Args + Index()));
                else if (n is "ldsfld" or "stsfld")
                {
                    var field=m.ResolveField(r.ReadInt32())!;
                    if(field.Module.Assembly!=assembly || field.IsDefined(typeof(ThreadStaticAttribute),false) ||
                       field.Attributes.HasFlag(FieldAttributes.HasFieldRVA)) throw new NotSupportedException(field.ToString());
                    TypeCheck(field.FieldType);
                    // Emit() already entered the declaring type before this method's IL.
                    if (field.DeclaringType != m.DeclaringType) InitializeType(field.DeclaringType!,m);
                    int addr = StaticAddress(field);
                    if (n == "stsfld") Store(addr);
                    else if (!TryUseOperand(il, r, targets, addr, false, m)) Load(addr);
                }
                else if (n is "ldfld" or "stfld")
                {
                    var field = m.ResolveField(r.ReadInt32())!;
                    TypeCheck(field.FieldType);
                    TypeCheck(field.DeclaringType!);
                    int at = FieldOffset(field);
                    if (at < 0) throw new NotSupportedException(field.Name);
                    string Addr(int delta) => "$" + (0x7e0000 + at + delta).ToString("x6") + ",x";
                    if (n == "stfld") Store(0);
                    Reference();
                    if (n == "ldfld") Code($"lda.l {Addr(2)}|pha|lda.l {Addr(0)}|pha");
                    else Code($"lda $0000|sta.l {Addr(0)}|lda $0002|sta.l {Addr(2)}");
                }
                else if (n is "call" or "newobj" or "callvirt")
                {
                    var callee = m.ResolveMethod(r.ReadInt32())!;
                    if (n == "newobj" || !TryListElement(il, r, targets, f, callee))
                        Call(m, callee, n);
                }
                else if (op.OperandType is OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget)
                {
                    int delta = op.OperandType == OperandType.InlineBrTarget ? r.ReadInt32() : r.ReadSByte();
                    string target = Label(r.BaseStream.Position + delta);
                    switch (n.Replace(".s",""))
                    {
                        case "br": Code("jmp " + target); break;
                        case "brtrue": case "brfalse":
                            Code("pla|sta $00|pla|ora $00");
                            Require(n.StartsWith("brtrue") ? "beq" : "bne", target);
                            break;
                        default: Compare(n.Replace(".s",""), target); break;
                    }
                }
                else switch (n)
                {
                    case "ldstr":
                        string literal=m.Module.ResolveString(r.ReadInt32());
                        var sheetKey = (m.Module, m.MetadataToken, (int)r.BaseStream.Position);
                        // The PNG path of a Graphics.LoadSheet call with a shared palette gives the sheet in that palette.
                        if (sharedSheetPaths.TryGetValue(sheetKey, out string sheetPalette)) Constant(assets.SharedSheet(literal, sheetPalette));
                        // The PNG path of a Graphics.LoadPoseBlock call gives its pose sheet.
                        else if (poseBlockPaths.TryGetValue(sheetKey, out var poseBlock)) Constant(assets.PoseSheet(literal, poseBlock));
                        else if (sharedSheetNames.Contains(sheetKey)) Constant(0);
                        // A path written in a Video.LoadPackedVram call gives the compressed resource.
                        else if (SourceLocations.FeedsCall(m, il, (int)r.BaseStream.Position, "SuperNes.Video", "LoadPackedVram"))
                        { Constant(assets.PackedAddress(literal)); packedPaths++; }
                        // A path written in a Packed.Unpack or Packed.Size call gives the compressed file.
                        else if (SourceLocations.FeedsCall(m, il, (int)r.BaseStream.Position, "SuperNes.Packed", "Unpack")
                            || SourceLocations.FeedsCall(m, il, (int)r.BaseStream.Position, "SuperNes.Packed", "Size"))
                        { Constant(assets.UnpackAddress(literal)); unpackPaths++; }
                        else Constant(assets.Literal(literal));
                        break;
                    case "ldnull": Constant(0); break;
                    case "conv.i4": case "conv.u4": break;
                    case "conv.u1": case "conv.u2":
                        Code("pla|tax|pla|lda #$0000|pha|txa");
                        if (n == "conv.u1") Code("and #$00ff");
                        Code("pha");
                        break;
                    case "newarr":
                        var element = m.ResolveType(r.ReadInt32())!;
                        TypeCheck(element);
                        if (element.IsArray) throw new NotSupportedException("Nested arrays are not supported.");
                        AllocateArray(ElementBytes(element), false);
                        break;
                    case "ldlen":
                        Reference(); Code("lda #$0000|pha|lda.l $7e0000,x|pha"); break;
                    case "ldelem.i4": case "stelem.i4": case "ldelem.ref": case "stelem.ref":
                    case "ldelem.u1": case "stelem.i1": case "ldelem.u2": case "stelem.i2":
                        int width = n[^1] switch { '1' => 1, '2' => 2, _ => 4 };
                        ArrayAccess(width, false, n.StartsWith("stelem"));
                        break;
                    case "ldelema":
                        var item = m.ResolveType(r.ReadInt32())!;
                        TypeCheck(item);
                        if (item == typeof(int) && TryInPlaceElement(il, r, targets, f)) break;
                        ArrayAccess(ElementBytes(item), false, false, addressOnly: true);
                        break;
                    case "ldind.u1": case "ldind.u2": case "ldind.i4":
                    case "stind.i1": case "stind.i2": case "stind.i4":
                        IndirectElement(n[^1] - '0', n.StartsWith("stind"));
                        break;
                    case "ldind.ref": case "stind.ref":
                        IndirectElement(4, n.StartsWith("stind"));
                        break;
                    // The element type is a type argument: FixedList<int> reads items[i] with ldelem T.
                    case "ldelem": case "stelem":
                        var generic = m.ResolveType(r.ReadInt32());
                        TypeCheck(generic);
                        ArrayAccess(ElementBytes(generic), false, n == "stelem");
                        break;
                    case "ldtoken":
                        InitializeArrayLiteral(m, r);
                        break;
                    case "nop": break;
                    // readonly. only lets ldelema skip a type check that the Super NES never does.
                    case "readonly.": break;
                    // Copy the high word first. The push then puts the low word at +3.
                    case "dup": Code("lda $03,s|pha|lda $03,s|pha"); break;
                    case "pop": Code("pla|pla"); break;
                    case "ret": if (Result(m)) Store(0); Code("rts"); break;
                    case "shl": case "shr": case "shr.un":
                        Store(0); Store(8);
                        string done = Fresh(), repeat = Fresh();
                        Code($"lda $0000|and #$001f|tax|beq {done}|{repeat}:");
                        if (n=="shl") Code("asl $0008|rol $000a");
                        else if (n=="shr.un") Code("lsr $000a|ror $0008");
                        else Code("lda $000a|cmp #$8000|ror $000a|ror $0008");
                        Code($"dex|bne {repeat}|{done}:"); Load(8); break;
                    case "and": case "or": case "xor": case "add": case "sub":
                        Store(0);
                        string operation = n switch { "add" => "adc", "sub" => "sbc", "or" => "ora", "xor" => "eor", _ => "and" };
                        if (n is "add" or "sub") Code(n == "add" ? "clc" : "sec");
                        Code($"pla|{operation} $00|tay|pla|{operation} $02|pha|phy");
                        break;
                    case "not":
                        Store(0); Code("lda $0002|eor #$ffff|pha|lda $0000|eor #$ffff|pha"); break;
                    case "neg":
                        Store(0); Code("sec|lda #$0000|sbc $0000|sta $0000|lda #$0000|sbc $0002|pha|lda $0000|pha"); break;
                    case "div": case "div.un": case "rem": case "rem.un":
                        Division(n); break;
                    case "mul":
                        Store(0); Store(8);
                        Code("jsr multiply_i32");
                        Load(12); break;
                    case "clt.un": case "cgt.un": case "clt": case "cgt": case "ceq":
                        string yes = Fresh(), end = Fresh();
                        Compare("b" + n[1..], yes);
                        Constant(0); Code($"jmp {end}|{yes}:"); Constant(1); Place(end);
                        break;
                    default: throw ProfileCodes.InstructionError(n, m, il, (int)offset);
                }
            }
            catch (NotSupportedException error) when (error is not SourceException)
            { throw SourceException.At(error, m, (int)offset, n); }
        }
    }
    void NegateAt(int address)
    {
        Code($"sec|lda #$0000|sbc {Hex(address)}|sta {Hex(address)}|lda #$0000|sbc {Hex(address+2)}|sta {Hex(address+2)}");
    }
    void Division(string op)
    {
        bool signed=!op.EndsWith(".un"), quotient=op.StartsWith("div");
        Store(0); Store(8);
        // A runtime tile size is commonly 8 or 16. For word-sized positive
        // operands these cases need neither sign normalization nor a division loop.
        string full = Fresh(), eight = Fresh(), fastDone = Fresh();
        Code($"lda $0a|ora $02|bne {full}|lda $00|cmp #$0008|beq {eight}|cmp #$0010|bne {full}");
        if (quotient)
            Code($"lda $08|lsr|bra {fastDone}|{eight}:|lda $08|{fastDone}:|lsr|lsr|lsr");
        else
            Code($"lda $08|and #$000f|bra {fastDone}|{eight}:|lda $08|and #$0007|{fastDone}:");
        string done = Fresh();
        Code($"pea $0000|pha|jmp {done}|{full}:");
        Code("lda $0000|ora $0002"); Require("bne");
        if(signed)
        {
            string safe=Fresh(),positiveA=Fresh(),positiveB=Fresh();
            // Nonnegative word-sized operands need neither overflow checks nor negation.
            string normalize = Fresh(), magnitudesReady = Fresh();
            Code($"lda $000a|ora $0002|bne {normalize}|stz {Hex(quotient ? 28 : 30)}|bra {magnitudesReady}|{normalize}:");
            Code($"lda $000a|cmp #$8000|bne {safe}|lda $0008|bne {safe}|lda $0000|and $0002|cmp #$ffff");
            Require("bne"); Place(safe);
            Code("lda $000a|sta $001e|eor $0002|sta $001c");
            Code($"lda $000a|bpl {positiveA}"); NegateAt(8); Place(positiveA);
            Code($"lda $0002|bpl {positiveB}"); NegateAt(0); Place(positiveB);
            Place(magnitudesReady);
        }
        // Work on unsigned magnitudes. The shared epilogue restores the C# result sign.
        string general = Fresh(), wordDivision = Fresh(), calculated = Fresh();
        Code($"lda $000a|ora $0002|bne {general}"); // Both magnitudes must fit in one word.
        Code($"lda $0000|dec|and $0000|bne {wordDivision}"); // Nonzero power of two.
        if (quotient)
        {
            string shift = Fresh(), ready = Fresh();
            Code($"lda $0008|{shift}:|lsr $0000|bcs {ready}|lsr|bra {shift}|{ready}:|sta $0008");
        }
        else
            Code("lda $0000|dec|and $0008|sta $0018|stz $001a");
        Code($"jmp {calculated}|{wordDivision}:|jsr divide_u16|jmp {calculated}|{general}:");
        string loop=Fresh(), subtract=Fresh(), next=Fresh();
        Code($"stz $0018|stz $001a|ldx #$0020|{loop}:|asl $0008|rol $000a|rol $0018|rol $001a");
        Code($"lda $001a|cmp $0002|bcc {next}|bne {subtract}|lda $0018|cmp $0000|bcc {next}");
        Code($"{subtract}:|sec|lda $0018|sbc $0000|sta $0018|lda $001a|sbc $0002|sta $001a|inc $0008|{next}:|dex|bne {loop}");
        Place(calculated);
        int result=quotient?8:24;
        if(signed)
        {
            string positive=Fresh();
            Code($"lda {Hex(quotient?28:30)}|bpl {positive}"); NegateAt(result); Place(positive);
        }
        Load(result);
        Place(done);
    }
    void Compare(string test, string target)
    {
        Store(0);
        if (test is "beq" or "bne.un")
        {
            Code("pla|eor $0000|sta $0000|pla|eor $0002|ora $0000");
            Require(test == "beq" ? "bne" : "beq", target);
            return;
        }
        if (test is "blt" or "bge")
        {
            string noOverflow = Fresh();
            Code($"pla|cmp $0000|pla|sbc $0002|bvc {noOverflow}|eor #$8000|{noOverflow}:");
            Require(test == "blt" ? "bpl" : "bmi", target);
            return;
        }
        Store(8);
        if (test.EndsWith(".un"))
        {
            bool invert=test is "bgt.un" or "ble.un";
            int left=invert?0:8,right=8-left;
            string different=Fresh();
            Code($"lda {Hex(left+2)}|cmp {Hex(right+2)}|bne {different}|lda {Hex(left)}|cmp {Hex(right)}|{different}:");
            Require(test is "blt.un" or "bgt.un"?"bcs":"bcc",target);
            return;
        }
        if (test is not ("bgt" or "blt" or "bge" or "ble")) throw new NotSupportedException(test);
        bool reverse = test is "bgt" or "ble";
        int a = reverse ? 0 : 8, b = 8-a;
        string sign = Fresh();
        // The low comparison prepares the carry. N xor V gives the mathematical sign.
        Code($"lda {Hex(a)}|cmp {Hex(b)}|lda {Hex(a+2)}|sbc {Hex(b+2)}|bvc {sign}|eor #$8000|{sign}:");
        Require(test is "blt" or "bgt" ? "bpl" : "bmi", target);
    }
    // A common coordinate property returns a static Int32 field plus a small
    // constant inset. Emit the same wrapping addition without a call frame.
    bool TryEmitStaticGetter(MethodInfo info, MethodBase caller)
    {
        if (!info.IsSpecialName || !info.Name.StartsWith("get_") ||
            info.ReturnType != typeof(int) || info.GetParameters().Length != 0 ||
            info.IsGenericMethod || info.GetMethodBody() is not MethodBody body ||
            body.ExceptionHandlingClauses.Count != 0 ||
            info.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Synchronized)) return false;
        var il = body.GetILAsByteArray();
        if (il == null || il.Length < 6 || il[0] != OpCodes.Ldsfld.Value || il[^1] != OpCodes.Ret.Value) return false;
        int inset;
        if (il.Length == 6) inset = 0;
        else if (il.Length == 8 && il[6] == OpCodes.Add.Value && il[5] is >= 0x15 and <= 0x1e)
            inset = il[5] - 0x16; // ldc.i4.m1 through ldc.i4.8
        else if (il.Length == 9 && il[7] == OpCodes.Add.Value && il[5] == OpCodes.Ldc_I4_S.Value)
            inset = (sbyte)il[6];
        else return false;
        var field = info.ResolveField(BitConverter.ToInt32(il, 1))!;
        if (field.DeclaringType != info.DeclaringType || field.FieldType != typeof(int) || !field.IsStatic ||
            field.IsDefined(typeof(ThreadStaticAttribute), false) || field.Attributes.HasFlag(FieldAttributes.HasFieldRVA)) return false;
        InitializeType(info.DeclaringType!, caller);
        int address = StaticAddress(field);
        if (inset == 0) Load(address);
        else Code($"lda {Hex(address)}|clc|adc #{Hex(inset & 65535)}|tay|lda {Hex(address+2)}|adc #{Hex(inset < 0 ? 65535 : 0)}|pha|phy");
        return true;
    }

    // Inline exact IL shapes for an instance field and an indexed Int32 field.
    // These reads still use the normal WRAM layout, null checks and vector bounds.
    bool TryEmitFieldReader(MethodBase method, MethodBase caller)
    {
        if (method is not MethodInfo info || info.IsStatic || info.IsVirtual ||
            info.Module.Assembly != assembly || info.ReturnType != typeof(int)) return false;
        if (info.IsGenericMethod || info.GetMethodBody() is not MethodBody body ||
            body.ExceptionHandlingClauses.Count != 0 ||
            info.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Synchronized)) return false;
        var il = body.GetILAsByteArray();
        bool vector = il is [0x02, 0x7b, _, _, _, _, 0x03, 0x94, 0x2a];
        if (!vector && il is not [0x02, 0x7b, _, _, _, _, 0x2a]) return false;
        var args = info.GetParameters();
        if (vector ? args.Length != 1 || args[0].ParameterType != typeof(int) : args.Length != 0) return false;
        var field = info.ResolveField(BitConverter.ToInt32(il!, 2))!;
        if (field.FieldType != (vector ? typeof(int[]) : typeof(int))) return false;
        int offset = FieldOffset(field);
        if (offset < 0) return false;
        TypeCheck(info.DeclaringType!);
        InitializeType(info.DeclaringType!, caller);
        if (vector)
        {
            Code("ply|pla"); // Keep the low index in Y and validate its high word.
            Require("beq");
        }
        Reference();
        if (vector)
        {
            Code($"lda.l ${0x7e0000 + offset:x6},x|tax");
            Require("bne");
            Code("tya|cmp.l $7e0000,x"); Require("bcc");
            Code("asl|asl|stx $08|clc|adc $08|tax|lda.l $7e0006,x|pha|lda.l $7e0004,x|pha");
        }
        else Code($"lda.l ${0x7e0002 + offset:x6},x|pha|lda.l ${0x7e0000 + offset:x6},x|pha");
        return true;
    }

    bool IsCameraProjection(MethodBase target) => target.Module.Assembly == assembly &&
        target.DeclaringType?.FullName == "SuperNes.Camera2D" && target.Name == "ToScreen";

    // At a literal viewport call site the two remaining stack values are the
    // requested position and world size. Keep signed Int32 semantics on both axes.
    bool TryCameraViewport(MethodBase target, int viewport)
    {
        if (target.Module.Assembly != assembly || target.DeclaringType?.FullName != "SuperNes.Camera2D" ||
            target.Name is not ("Clamp" or "CenterOn")) return false;
        if (viewport <= 0)
        {
            Code("pla|pla|pla|pla|pea $0000|pea $0000");
            return true;
        }
        string small = Fresh(), zero = Fresh(), limit = Fresh(), result = Fresh(), done = Fresh();
        // Compute the last origin, admitting only nonnegative world sizes >= viewport.
        Code($"pla|sec|sbc #{Hex(viewport & 65535)}|sta $08|pla|bmi {small}|sbc #{Hex(viewport >> 16)}|bcc {small}|sta $0a");
        int half = target.Name == "CenterOn" ? viewport >> 1 : 0;
        if (half != 0)
            Code($"pla|sec|sbc #{Hex(half & 65535)}|tax|pla|bmi {zero}|sbc #{Hex(half >> 16)}|bcc {zero}");
        else Code($"pla|tax|pla|bmi {zero}");
        Code($"cmp $0a|bcc {result}|bne {limit}|cpx $08|bcc {result}");
        Code($"{limit}:|lda $0a|ldx $08|{result}:|pha|phx|bra {done}");
        Code($"{small}:|pla|pla|{zero}:|pea $0000|pea $0000|{done}:");
        return true;
    }

    int packedPaths, unpackPaths;
    void Call(MethodBase caller, MethodBase target, string opcode)
    {
        if (target.DeclaringType?.FullName == "SuperNes.Video" && target.Name == "LoadPackedVram"
            && caller.DeclaringType?.FullName != "SuperNes.Video")
        {
            if (packedPaths == 0)
                throw new NotSupportedException("Video.LoadPackedVram needs its file name written in the call, for example Video.LoadPackedVram(\"Graphics/tiles.png\", 0x1000).");
            packedPaths--;
        }
        if (target.DeclaringType?.FullName == "SuperNes.Packed" && target.Name is "Unpack" or "Size"
            && caller.DeclaringType?.FullName != "SuperNes.Packed")
        {
            if (unpackPaths == 0)
                throw new NotSupportedException($"Packed.{target.Name} needs its file name written in the call, for example Packed.Unpack(\"Levels/room.bin\", buffer).");
            unpackPaths--;
        }
        if (target.DeclaringType == typeof(object) && target.IsConstructor && opcode == "call")
        { Code("pla|pla"); return; }
        if (target.DeclaringType?.FullName == "SuperNes.Audio" && target.Name == "EnableEcho")
        {
            // The delay sets the size of the echo buffer, reserved in audio RAM by the build.
            if (waiting.Count == 0 || !waiting[^1].Literal || waiting[^1].Value is < 1 or > 240)
                throw new ProfileException(ProfileCodes.Other,
                    "Audio.EnableEcho needs a constant delay from 1 to 240 ms: the build reserves its memory in the audio RAM.");
            EchoSteps = Math.Max(EchoSteps, (waiting[^1].Value + 15) / 16);
        }
        if (target.DeclaringType?.FullName == "SuperNes.Audio" && target.Name == "EchoPage")
        { Code("pea $0000|pea audio_echo_page"); return; }
        if (target.DeclaringType is { IsArray: true } array && array.GetArrayRank() == 2)
        {
            TypeCheck(array);
            int bytes = ElementBytes(array.GetElementType()!);
            if (opcode == "newobj" && target.GetParameters().Length == 2) AllocateArray(bytes, true);
            else if (target.Name == "Address") ArrayAccess(bytes, true, false, addressOnly: true);
            else if (target.Name is "Set" or "Get") ArrayAccess(bytes, true, target.Name == "Set");
            else throw new NotSupportedException(target.ToString());
            return;
        }
        if (target.DeclaringType == typeof(Array))
        {
            if (target.Name == "GetLength") ArrayDimension();
            else if (target.Name == "get_Length") { Reference(); Code("lda #$0000|pha|lda.l $7e0000,x|pha"); }
            else throw new NotSupportedException(target.ToString());
            return;
        }
        if (target.DeclaringType == typeof(string) && target.Name is "op_Equality" or "op_Inequality")
        {
            // Text literals and imported field values share interned ROM descriptors.
            string yes = Fresh(), end = Fresh();
            Compare(target.Name == "op_Equality" ? "beq" : "bne.un", yes);
            Constant(0); Code($"jmp {end}|{yes}:"); Constant(1); Place(end);
            return;
        }
        if(target.Module.Assembly!=assembly) throw ProfileCodes.LibraryError(target);
        if (IsCameraProjection(target))
        {
            Store(0);
            Code("sec|pla|sbc $00|tay|pla|sbc $02|pha|phy");
            return;
        }
        if (target.DeclaringType!.FullName == "SuperNes.Subpixel")
        {
            if (target.Name == "ToPixels")
            {
                // Bytes 1 and 2 form the low result word; sign-extend byte 3.
                string done = Fresh();
                Code($"lda $02,s|tax|pla|pla|xba|and #$00ff|bit #$0080|beq {done}|ora #$ff00|{done}:|pha|phx");
                return;
            }
            if (target.Name == "Add")
            {
                // Carry links the two words. Overflow on the high word selects saturation.
                string maximum = Fresh(), done = Fresh();
                Store(0);
                Code($"pla|clc|adc $00|tax|pla|adc $02|bvc {done}|bmi {maximum}|ldx #$0000|lda #$8000|bra {done}");
                Code($"{maximum}:|ldx #$ffff|lda #$7fff|{done}:|pha|phx");
                return;
            }
        }
        if (target.DeclaringType!.FullName == "SuperNes.SpriteRange" && target.Name == "TryDraw" && UseRangeDrawStack(target))
        {
            Register(target);
            calls[caller].Add(target);
            Code($"jsr {Name(target)}|tsc|clc|adc #$001c|tcs|pea $0000|phy");
            return;
        }
        if (target.DeclaringType!.FullName == "SuperNes.SpriteImage" && target.Name == "Draw" &&
            EmitSpriteDraw(target, caller)) return;
        if (target.DeclaringType!.FullName == "SuperNes.DynamicSprite" && target.Name == "Draw" &&
            EmitDynamicDraw(target, caller)) return;
        if (target.DeclaringType!.FullName == "SuperNes.Graphics" && target.Name == "CullSprite")
        {
            // Pass the five stacked Int32s directly. Y holds the boolean result.
            Code("tsx|jsr cull_sprite|tsc|clc|adc #$0014|tcs|lda #$0000|pha|phy");
            return;
        }
        if (target.DeclaringType.FullName == "SuperNes.Graphics" && target.Name == "HideSprite")
        {
            string done = Fresh();
            Code($"pla|tax|pla|bne {done}|txa|jsr hide_sprite|{done}:");
            return;
        }
        // ROM string descriptors already have the representation of a string on the evaluation stack.
        if (target.DeclaringType!.FullName == "SuperNes.Text" && target.Name == "FromDescriptor") return;
        if (target.DeclaringType!.FullName == "SuperNes.SnesConsole")
        { Intrinsic(target); return; }
        if (target.DeclaringType.FullName is "SuperNes.Graphics" or "SuperNes.Text" or "SuperNes.Music" or "SuperNes.Video" && target.Name=="GetDescriptor")
        {
            Code("lda $01,s|ora $03,s"); Require("bne"); return;
        }
        var asset = target.CustomAttributes.SingleOrDefault(a => a.AttributeType.FullName == "SuperNes.RomResourceAttribute");
        if (asset != null)
        {
            if (!target.IsStatic || target.GetParameters().Length != 0 || target is not MethodInfo getter || getter.ReturnType != typeof(int))
                throw new NotSupportedException("RomResource requires a parameterless static int method.");
            Constant(assets.Address((string)asset.ConstructorArguments[0].Value!));
            return;
        }
        var poses = target.CustomAttributes.SingleOrDefault(a => a.AttributeType.FullName == "SuperNes.PoseSheetAttribute");
        if (poses != null)
        {
            if (!target.IsStatic || target.GetParameters().Length != 0 || target is not MethodInfo getter || getter.ReturnType != typeof(int))
                throw new NotSupportedException("PoseSheet requires a parameterless static int method.");
            Constant(assets.PoseSheet((string)poses.ConstructorArguments[0].Value!, PoseSheetOptions(poses)));
            return;
        }
        var native = target.CustomAttributes.SingleOrDefault(a => a.AttributeType.FullName == "SuperNes.Routine65816Attribute");
        if (native != null)
        {
            if (!target.IsStatic || target.GetParameters().Length != 0 || Result(target))
                throw new NotSupportedException("Routine65816 requires a parameterless static void method.");
            string label = (string)native.ConstructorArguments[0].Value!;
            if (!System.Text.RegularExpressions.Regex.IsMatch(label, @"^[A-Za-z_][A-Za-z_0-9]*$"))
                throw new NotSupportedException("Invalid assembly routine name.");
            Code("jsr " + label);
            return;
        }
        if (target.DeclaringType.FullName == "SuperNes.Bus" && target.Name is "Read8" or "Write8")
        {
            bool write = target.Name == "Write8";
            // A constant address on the 24-bit bus becomes one long access: no bank check at run time,
            // still exactly one 8-bit read or write.
            int at = write ? 2 : 1;
            if (waiting.Count >= at && waiting[^at].Literal && waiting[^at].Value is >= 0 and <= 0xffffff)
            {
                string port = "$" + waiting[^at].Value.ToString("x6");
                if (write && waiting[^1].Literal)
                {
                    int value = waiting[^1].Value & 0xff;
                    waiting.RemoveRange(waiting.Count - 2, 2);
                    Code($"sep #$20|lda #$" + value.ToString("x2") + $"|sta.l {port}|rep #$20");
                    return;
                }
                if (write) Store(8);
                waiting.RemoveAt(waiting.Count - 1);
                if (write) Code($"sep #$20|lda $0008|sta.l {port}|rep #$20");
                else Code($"lda #$0000|pha|sep #$20|lda.l {port}|rep #$20|and #$00ff|pha");
                return;
            }
            if (write) Store(8);
            Store(16);
            Code("lda $0012|cmp #$0100"); Require("bcc");
            if (write) Code("sep #$20|lda $0008|sta [$10]|rep #$20");
            else Code("lda #$0000|pha|sep #$20|lda [$10]|rep #$20|and #$00ff|pha");
            return;
        }
        if (opcode=="callvirt" && target is MethodInfo { IsVirtual:true } slot)
        {
            int receiverOffset=1+4*slot.GetParameters().Sum(p=>Slots(p.ParameterType));
            if(receiverOffset>255) throw new NotSupportedException("Too many parameters for a virtual call.");
            Code($"lda {"$"+receiverOffset.ToString("x2")},s"); Require("bne");
            Code("sec|sbc #$0004|tax|lda.l $7e0000,x");
            string end=Fresh();
            foreach(var concrete in assembly.GetTypes().Where(t=>!t.IsAbstract && !t.IsGenericType && slot.DeclaringType!.IsAssignableFrom(t)).OrderBy(t=>t.MetadataToken))
            {
                var implementation=concrete.GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)
                    .First(method=>method.GetBaseDefinition().MetadataToken==slot.GetBaseDefinition().MetadataToken
                        && method.GetBaseDefinition().Module==slot.GetBaseDefinition().Module);
                string next=Fresh();
                Code($"cmp #{Hex(Tag(concrete))}"); Require("beq",next);
                Call(caller,implementation.ResolveMethod(implementation.MetadataToken)!,"call");
                Code($"jmp {end}|{next}:");
            }
            Code($"jmp fault|{end}:");
            return;
        }
        if (opcode == "call" && target is MethodInfo { IsStatic: true } getterMethod &&
            TryEmitStaticGetter(getterMethod, caller)) return;
        if (opcode is "call" or "callvirt" && TryEmitFieldReader(target, caller)) return;
        if (opcode is "call" or "callvirt" && AccessorField(target, true) is FieldInfo written)
        {
            TypeCheck(written.FieldType);
            int offset = FieldOffset(written);
            Store(0); Reference();
            Code($"lda $00|sta.l ${0x7e0000 + offset:x6},x|lda $02|sta.l ${0x7e0002 + offset:x6},x");
            return;
        }
        if (TryCallActionRepeat(caller, target, opcode)) return;
        Frame f = Register(target);
        calls[caller].Add(target);
        if (UsesNativeIndexPool(target)) { CallIndexPool(target); return; }
        if (UsesStackOneWay(target))
        {
            Code($"jsr {Name(target)}|tsc|clc|adc #$001c|tcs");
            Load(0);
            return;
        }
        bool create = opcode == "newobj";
        for (int i = f.Args-1; i >= (create ? 1 : 0); i--) StoreArgument(f, target, i);
        if (create)
        {
            var fields = Fields(target.DeclaringType);
            foreach (var field in fields) TypeCheck(field.FieldType);
            bool tagged=HasTag(target.DeclaringType);
            int size = Math.Max(4, ObjectBytes(target.DeclaringType))+(tagged?4:0);
            if (size > 0xdffc) throw new NotSupportedException("Object too large.");
            Code($"lda $0004|tax|clc|adc #{Hex(size)}");
            Require("bcc");
            Code($"sta $0004|txa|sta {Hex(f.Base)}|stz {Hex(f.Base+2)}");
            if(tagged) Code($"clc|adc #$0004|sta {Hex(f.Base)}");
            Load(f.Base);
            string zero = Fresh();
            Code($"lda #$0000|{zero}:|sta.l $7e0000,x|inx|inx|txa|cmp $0004|lda #$0000|bcc {zero}");
        }
        if (create && HasTag(target.DeclaringType))
            Code($"lda {Hex(f.Base)}|sec|sbc #$0004|tax|lda #{Hex(Tag(target.DeclaringType))}|sta.l $7e0000,x");
        if (opcode == "callvirt") { Code("lda " + Hex(f.Base)); Require("bne"); }
        Code("jsr " + Name(target));
        if (Result(target)) LoadResult(target);
    }
    void Intrinsic(MethodBase method)
    {
        var types = method.GetParameters().Select(p => p.ParameterType).ToArray();
        if (!method.IsStatic || method is not MethodInfo info || types.Any(t => t != typeof(int)))
            throw new NotSupportedException(method.ToString());
        switch (method.Name, types.Length, info.ReturnType.Name)
        {
            // Both also set the copy of INIDISP that Video keeps, XOR $80.
            case ("Initialize", 0, "Void"): Code($"jsr video|lda #$008f|sta {Hex(DisplayStatic(method, "display"))}"); break;
            case ("InitializeBlank", 0, "Void"): Code($"jsr video_blank|stz {Hex(DisplayStatic(method, "display"))}"); break;
            case ("WaitForFrame", 0, "Void"): Code("jsr frame"); break;
            case ("ReadController", 1, "Int32"):
                Store(0); Code("lda $0002"); Require("beq");
                Code("lda $0000|cmp #$0002"); Require("bcc");
                Code("asl|tax|lda #$0000|pha|lda $4218,x|pha"); break;
            case ("SetSpritePosition", 3, "Void"):
                Store(0); Store(8); Store(12); // y, x, number
                Code("lda $000e"); Require("beq");
                Code("lda $000c|cmp #$0080"); Require("bcc");
                Code("asl|asl|tax|sep #$20|lda $0008|sta $0200,x|lda $0000|sta $0201,x");
                Code("lda #$04|sta $0202,x|lda $000c|and #$01");
                string attr = Fresh();
                Code($"beq {attr}|lda #$40|{attr}:|ora #$30|sta $0203,x|rep #$20");
                break;
            default: throw new NotSupportedException(method.ToString());
        }
    }
}
