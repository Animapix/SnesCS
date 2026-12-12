// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

/// <summary>Error codes of C# the SNES profile refuses. docs/sdk/build.md lists them for users.</summary>
static class ProfileCodes
{
    public const string Other = "SNES002";
    public const string Library = "SNES010";      // .NET library call: Math, Console...
    public const string Number = "SNES011";       // float, double, decimal, long, ulong
    public const string Type = "SNES012";         // List<T>, Random, char, struct, interface...
    public const string Delegate = "SNES013";     // lambda, Func, Action, event
    public const string Exception = "SNES014";    // try, catch, finally (also using, lock)
    public const string Recursion = "SNES015";
    public const string Text = "SNES016";         // number to text: ToString, "text" + n, $"..."
    public const string Instruction = "SNES017";  // other C# operation without SNES code
    public const string EntryPoint = "SNES018";   // static void Main()

    /// <summary>The C# name of a type, as a student wrote it: float, List&lt;int&gt;, Point[].</summary>
    public static string Friendly(Type t)
    {
        if (t.IsByRef) return Friendly(t.GetElementType()!);
        if (t.IsArray) return Friendly(t.GetElementType()!) + "[" + new string(',', t.GetArrayRank() - 1) + "]";
        string alias = System.Type.GetTypeCode(t) switch
        {
            TypeCode.Single => "float", TypeCode.Double => "double", TypeCode.Decimal => "decimal",
            TypeCode.Int64 => "long", TypeCode.UInt64 => "ulong", TypeCode.Char => "char",
            TypeCode.Int16 => "short", TypeCode.UInt16 => "ushort", TypeCode.UInt32 => "uint",
            TypeCode.SByte => "sbyte", TypeCode.Byte => "byte", TypeCode.Int32 => "int",
            TypeCode.Boolean => "bool", TypeCode.String => "string", _ => null,
        };
        if (alias != null && !t.IsEnum) return alias;
        string name = t.Name;
        int tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];
        if (t.IsGenericType) name += "<" + string.Join(", ", t.GetGenericArguments().Select(Friendly)) + ">";
        return name;
    }

    /// <summary>The code and the description of a type the profile refuses.</summary>
    public static (string Code, string Description) ForType(Type t)
    {
        if (t.FullName == "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler")
            return (Text, "interpolated string $\"...\"");
        if (System.Type.GetTypeCode(t) is TypeCode.Single or TypeCode.Double or TypeCode.Decimal or TypeCode.Int64 or TypeCode.UInt64)
            return (Number, Friendly(t));
        if (typeof(System.Delegate).IsAssignableFrom(t)) return (Delegate, "delegate " + Friendly(t));
        if (t.IsInterface) return (Type, "interface " + Friendly(t));
        if (t.IsValueType && !t.IsPrimitive && !t.IsEnum) return (Type, "struct " + Friendly(t));
        return (Type, Friendly(t));
    }

    public static ProfileException TypeError(Type t)
    {
        var (code, description) = ForType(t);
        return code == Text ? new(code, $"Text built while the game runs is not available on the Super NES: {description}")
            : t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)
                ? new(code, $"Type not available on the Super NES: {description}. Use FixedList<{Friendly(t.GetGenericArguments()[0])}>, a list whose capacity is set when it is created.")
                : new(code, $"Type not available on the Super NES: {description}");
    }

    /// <summary>Calls that build text while the game runs: ToString, string.Concat, $"...".</summary>
    public static bool BuildsText(MethodBase target) =>
        target.Name == "ToString" ||
        target.DeclaringType?.FullName is "System.String" or "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler";

    public static ProfileException LibraryError(MethodBase target)
    {
        string name = $"{Friendly(target.DeclaringType!)}.{(target.IsConstructor ? "new" : target.Name)}";
        return BuildsText(target)
            ? new(Text, $"Text built while the game runs is not available on the Super NES: {name}")
            : new(Library, $".NET function not available on the Super NES: {name}");
    }

    /// <summary>Explains an IL instruction without SNES code from the instruction and the calls just after it.</summary>
    public static ProfileException InstructionError(string opcode, MethodBase method, byte[] il, int offset)
    {
        if (SourceLocations.NextCalls(method, il, offset).Any(BuildsText))
            return new(Text, "Text built while the game runs is not available on the Super NES");
        if (opcode.StartsWith("ldc.r") || opcode.StartsWith("conv.r") || opcode.Contains("i8") || opcode.Contains("u8"))
            return new(Number, "Decimal numbers and 64-bit integers are not available on the Super NES");
        return new(Instruction, "C# operation not available on the Super NES");
    }
}

/// <summary>A refusal raised while translating, with its error code but no location yet.</summary>
sealed class ProfileException(string code, string message) : NotSupportedException(message)
{
    public string Code { get; } = code;
}

/// <summary>A C# construct the SNES profile refuses, with the method and IL offset where it appears.</summary>
/// <param name="ilOffset">Offset of the refused instruction, or -1 when the whole method is concerned.</param>
sealed class SourceException(string code, string reason, MethodBase method, int ilOffset, string opcode = null, Exception inner = null)
    : NotSupportedException(Describe(reason, method, ilOffset, opcode), inner)
{
    public string Code { get; } = code;
    public MethodBase Method { get; } = method;
    public int ILOffset { get; } = ilOffset;

    /// <summary>Locates a refusal raised inside a method, keeping its code.</summary>
    public static SourceException At(NotSupportedException error, MethodBase method, int ilOffset, string opcode = null) =>
        new((error as ProfileException)?.Code ?? ProfileCodes.Other, error.Message, method, ilOffset, opcode, error);

    static string Describe(string reason, MethodBase method, int ilOffset, string opcode)
    {
        string where = $"{method.DeclaringType}.{method.Name}";
        if (ilOffset >= 0) where += $", IL_{ilOffset:X4}";
        if (opcode != null) where += $", {opcode}";
        return $"{reason} ({where})";
    }
}

/// <summary>Maps a method and an IL offset to a C# file, line and column through the portable PDB.</summary>
static class SourceLocations
{
    const int HiddenLine = 0xfeefee;

    /// <summary>Returns "file(line,column)" in the MSBuild format, or null without debug symbols.</summary>
    public static string Find(string assemblyPath, MethodBase method, int ilOffset)
    {
        // Metadata tokens are only meaningful in the game's own module.
        if (!string.Equals(method.Module.Name, Path.GetFileName(assemblyPath), StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var stream = File.OpenRead(assemblyPath);
            using var pe = new PEReader(stream);
            if (!pe.TryOpenAssociatedPortablePdb(assemblyPath, File.OpenRead, out var provider, out _) || provider == null)
                return null;
            using (provider)
            {
                var pdb = provider.GetMetadataReader();
                var handle = MetadataTokens.MethodDefinitionHandle(method.MetadataToken);
                SequencePoint? best = null;
                foreach (var point in pdb.GetMethodDebugInformation(handle).GetSequencePoints())
                {
                    if (point.IsHidden || point.StartLine == HiddenLine) continue;
                    // The statement that contains the instruction starts at or before its offset.
                    if (best == null || point.Offset <= ilOffset) best = point;
                    if (point.Offset > ilOffset && ilOffset >= 0) break;
                }
                if (best is not SequencePoint found) return null;
                string file = pdb.GetString(pdb.GetDocument(found.Document).Name);
                return $"{file}({found.StartLine},{found.StartColumn})";
            }
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    // Readers stay open for the whole build: an embedded PDB lives in the PE image.
    static readonly Dictionary<string, (PEReader Image, MetadataReaderProvider Pdb)> symbols = [];

    /// <summary>Names of the locals of a method by slot, from the portable PDB of its assembly.
    /// Empty without debug symbols. Compiler temporaries are left out.</summary>
    public static Dictionary<int, string> LocalNames(MethodBase method)
    {
        var names = new Dictionary<int, string>();
        string path = method.Module.FullyQualifiedName;
        try
        {
            if (!symbols.TryGetValue(path, out var found))
            {
                var pe = new PEReader(File.OpenRead(path));
                pe.TryOpenAssociatedPortablePdb(path, File.OpenRead, out var provider, out _);
                symbols[path] = found = (pe, provider);
            }
            if (found.Pdb == null) return names;
            var pdb = found.Pdb.GetMetadataReader();
            var handle = MetadataTokens.MethodDefinitionHandle(method.MetadataToken);
            foreach (var scope in pdb.GetLocalScopes(handle))
                foreach (var variable in pdb.GetLocalScope(scope).GetLocalVariables())
                {
                    var local = pdb.GetLocalVariable(variable);
                    if ((local.Attributes & LocalVariableAttributes.DebuggerHidden) == 0) names.TryAdd(local.Index, pdb.GetString(local.Name));
                }
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or InvalidOperationException or ArgumentException) { }
        return names;
    }

    /// <summary>Offset of the first IL instruction that reads, writes or takes the address of a local, or -1.</summary>
    public static int FirstLocalUse(byte[] il, int local)
    {
        int at = 0;
        while (at < il.Length)
        {
            int start = at;
            ushort id = il[at++];
            if (id == 0xfe) id = (ushort)(0xfe00 | il[at++]);
            int index = id switch
            {
                >= 0x06 and <= 0x09 => id - 0x06,                // ldloc.0-3
                >= 0x0a and <= 0x0d => id - 0x0a,                // stloc.0-3
                0x11 or 0x12 or 0x13 => il[at],                  // ldloc.s, ldloca.s, stloc.s
                0xfe0c or 0xfe0d or 0xfe0e => il[at] | il[at + 1] << 8, // ldloc, ldloca, stloc
                _ => -1,
            };
            if (index == local) return start;
            at += OperandSize(id, il, at);
        }
        return -1;
    }

    /// <summary>Whether the method body creates an object with the constructor: a newobj that names it.</summary>
    public static bool Creates(MethodBase method, byte[] il, ConstructorInfo constructor)
    {
        int at = 0;
        while (at < il.Length)
        {
            ushort id = il[at++];
            if (id == 0xfe) id = (ushort)(0xfe00 | il[at++]);
            if (id == 0x73)
            {
                var type = method.DeclaringType;
                var called = method.Module.ResolveMethod(BitConverter.ToInt32(il, at), type?.IsGenericType == true ? type.GetGenericArguments() : null,
                    method.IsGenericMethod ? method.GetGenericArguments() : null);
                if (called == constructor) return true;
            }
            at += OperandSize(id, il, at);
        }
        return false;
    }

    /// <summary>Methods called by the few instructions that start at offset.</summary>
    public static List<MethodBase> NextCalls(MethodBase method, byte[] il, int offset, int count = 5)
    {
        var found = new List<MethodBase>();
        int at = offset;
        for (int i = 0; i < count && at < il.Length; i++)
        {
            ushort id = il[at++];
            if (id == 0xfe) id = (ushort)(0xfe00 | il[at++]);
            if (id is 0x28 or 0x6f or 0x73) // call, callvirt, newobj
                try { found.Add(method.ResolveMethod(BitConverter.ToInt32(il, at))!); }
                catch (ArgumentException) { }
            at += OperandSize(id, il, at);
        }
        return found;
    }

    /// <summary>True if the value pushed just before offset is an argument of the next call, and that call is type.name.
    /// The scan stops at stores, branches, returns and other strings, which end the argument list.</summary>
    public static bool FeedsCall(MethodBase method, byte[] il, int offset, string type, string name)
    {
        int at = offset;
        for (int i = 0; i < 24 && at < il.Length; i++)
        {
            ushort id = il[at++];
            if (id == 0xfe) id = (ushort)(0xfe00 | il[at++]);
            if (id is 0x28 or 0x6f or 0x73) // call, callvirt, newobj
            {
                try { var target = method.ResolveMethod(BitConverter.ToInt32(il, at)); return target?.DeclaringType?.FullName == type && target.Name == name; }
                catch (ArgumentException) { return false; }
            }
            // ldstr, stores, pop, ret and branches end the arguments of a call.
            if (id is 0x72 or >= 0x0a and <= 0x0d or 0x10 or 0x13 or 0x26 or 0x2a or 0x7d or 0x80 or 0x81 or 0xfe0b or 0xfe0e
                || (id >= 0x2b && id <= 0x45)) return false;
            at += OperandSize(id, il, at);
        }
        return false;
    }

    static readonly Dictionary<ushort, System.Reflection.Emit.OpCode> Codes = typeof(System.Reflection.Emit.OpCodes).GetFields()
        .Where(f => f.FieldType == typeof(System.Reflection.Emit.OpCode))
        .Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)!).ToDictionary(op => (ushort)op.Value);

    /// <summary>Each Graphics.LoadSheet(fileName, frameSize, sharedPalette) call of a method: the IL offsets that follow the
    /// two ldstr of its file name and palette name, and their strings. The compiler needs both strings at compile time;
    /// any other form of these arguments stops the build with a message at the call.</summary>
    /// Graphics.LoadPoseBlock(fileName, frameSize, sharedPalette) and Graphics.LoadPoses(fileName, poseWidth, poseHeight,
    /// spriteSize, sharedPalette) calls too, whose sizes are constants and whose palette name may be null: Poses then gives
    /// the pose width, height and sprite size, and Compact is true for LoadPoses. Poses is null for LoadSheet.
    public static List<(int PathEnd, string Path, int NameEnd, string Name, (int Width, int Height, int Sprite)? Poses, bool Compact)> SharedSheetCalls(MethodBase method, byte[] il)
    {
        var found = new List<(int, string, int, string, (int, int, int)?, bool)>();
        var code = new List<(int Start, int End, ushort Id)>();
        var targets = new HashSet<int>();
        for (int at = 0; at < il.Length;)
        {
            int start = at;
            ushort id = il[at++];
            if (id == 0xfe) id = (ushort)(0xfe00 | il[at++]);
            var op = Codes[id];
            if (op.OperandType == System.Reflection.Emit.OperandType.ShortInlineBrTarget) targets.Add(at + 1 + (sbyte)il[at]);
            else if (op.OperandType == System.Reflection.Emit.OperandType.InlineBrTarget) targets.Add(at + 4 + BitConverter.ToInt32(il, at));
            else if (op.OperandType == System.Reflection.Emit.OperandType.InlineSwitch)
            {
                int count = BitConverter.ToInt32(il, at), end = at + 4 + 4 * count;
                for (int k = 0; k < count; k++) targets.Add(end + BitConverter.ToInt32(il, at + 4 + 4 * k));
            }
            at += OperandSize(id, il, at);
            code.Add((start, at, id));
        }
        MethodBase Target(int i)
        {
            try { return method.Module.ResolveMethod(BitConverter.ToInt32(il, code[i].End - 4), method.DeclaringType?.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null); }
            catch (ArgumentException) { return null; }
        }
        string Literal(int i) => code[i].Id == 0x72 ? method.Module.ResolveString(BitConverter.ToInt32(il, code[i].End - 4)) : null;
        // Values an instruction takes from and leaves on the evaluation stack, or -1 when it cannot be known here.
        (int Pop, int Push) Effect(int i)
        {
            var op = Codes[code[i].Id];
            if (op.FlowControl is System.Reflection.Emit.FlowControl.Branch or System.Reflection.Emit.FlowControl.Cond_Branch
                or System.Reflection.Emit.FlowControl.Return or System.Reflection.Emit.FlowControl.Throw) return (-1, -1);
            if (code[i].Id is 0x28 or 0x6f or 0x73)
            {
                var callee = Target(i);
                if (callee == null) return (-1, -1);
                int args = callee.GetParameters().Length;
                if (code[i].Id == 0x73) return (args, 1);
                return (args + (callee.IsStatic ? 0 : 1), callee is MethodInfo info && info.ReturnType != typeof(void) ? 1 : 0);
            }
            int pop = op.StackBehaviourPop switch
            {
                System.Reflection.Emit.StackBehaviour.Pop0 => 0,
                System.Reflection.Emit.StackBehaviour.Pop1 or System.Reflection.Emit.StackBehaviour.Popi or System.Reflection.Emit.StackBehaviour.Popref => 1,
                System.Reflection.Emit.StackBehaviour.Pop1_pop1 or System.Reflection.Emit.StackBehaviour.Popi_pop1 or System.Reflection.Emit.StackBehaviour.Popi_popi
                    or System.Reflection.Emit.StackBehaviour.Popi_popi8 or System.Reflection.Emit.StackBehaviour.Popi_popr4 or System.Reflection.Emit.StackBehaviour.Popi_popr8
                    or System.Reflection.Emit.StackBehaviour.Popref_pop1 or System.Reflection.Emit.StackBehaviour.Popref_popi => 2,
                System.Reflection.Emit.StackBehaviour.Popi_popi_popi or System.Reflection.Emit.StackBehaviour.Popref_popi_popi or System.Reflection.Emit.StackBehaviour.Popref_popi_popi8
                    or System.Reflection.Emit.StackBehaviour.Popref_popi_popr4 or System.Reflection.Emit.StackBehaviour.Popref_popi_popr8
                    or System.Reflection.Emit.StackBehaviour.Popref_popi_popref or System.Reflection.Emit.StackBehaviour.Popref_popi_pop1 => 3,
                _ => -1,
            };
            int push = op.StackBehaviourPush switch
            {
                System.Reflection.Emit.StackBehaviour.Push0 => 0,
                System.Reflection.Emit.StackBehaviour.Push1 or System.Reflection.Emit.StackBehaviour.Pushi or System.Reflection.Emit.StackBehaviour.Pushi8
                    or System.Reflection.Emit.StackBehaviour.Pushr4 or System.Reflection.Emit.StackBehaviour.Pushr8 or System.Reflection.Emit.StackBehaviour.Pushref => 1,
                System.Reflection.Emit.StackBehaviour.Push1_push1 => 2,
                _ => -1,
            };
            return pop < 0 || push < 0 ? (-1, -1) : (pop, push);
        }

        for (int call = 0; call < code.Count; call++)
        {
            if (code[call].Id is not (0x28 or 0x6f)) continue;
            var target = Target(call);
            if (target?.DeclaringType?.FullName != "SuperNes.Graphics") continue;
            if (target.Name == "LoadPoses" && target.GetParameters().Length == 5)
            {
                found.Add(PosesCall(call));
                continue;
            }
            if (target.Name is not ("LoadSheet" or "LoadPoseBlock") || target.GetParameters().Length != 3) continue;
            if (target.Name == "LoadPoseBlock")
            {
                found.Add(PoseBlockCall(call));
                continue;
            }
            string where = "Graphics.LoadSheet with sharedPalette";
            string name = call > 0 && !targets.Contains(code[call].Start) ? Literal(call - 1) : null;
            if (name == null)
                throw new SourceException(ProfileCodes.Other, $"{where}: write the palette name as a string constant in the call, such as sharedPalette: \"actors\". The compiler builds the shared palette at compile time.", method, code[call].Start);
            if (name.Length == 0)
                throw new SourceException(ProfileCodes.Other, $"{where}: the palette name is empty. Give the group a name, such as sharedPalette: \"actors\".", method, code[call].Start);
            // Walk back over the frameSize argument, which leaves one value, to the instruction before it.
            int first = call - 1, need = 1;
            while (need > 0 && --first >= 0 && !targets.Contains(code[first + 1].Start))
            {
                var (pop, push) = Effect(first);
                if (pop < 0 || push > need) break;
                need += pop - push;
            }
            string path = need == 0 && first > 0 && !targets.Contains(code[first].Start) ? Literal(first - 1) : null;
            if (path == null)
                throw new SourceException(ProfileCodes.Other, $"{where}: write the PNG path as a string constant in the call, such as \"Resources/hero.png\". The compiler reads the PNG at compile time to build the shared palette. Compute frameSize before the call if it uses a condition.", method, code[call].Start);
            found.Add((code[first - 1].End, path, code[call - 1].End, name, null, false));
        }
        return found;

        // A number written in the call: an ldc.i4 instruction, or null.
        int? Number(int i) => code[i].Id switch
        {
            >= 0x15 and <= 0x1e => code[i].Id - 0x16,
            0x1f => (sbyte)il[code[i].Start + 1],
            0x20 => BitConverter.ToInt32(il, code[i].Start + 1),
            _ => null,
        };

        // The palette name of a LoadPoseBlock or LoadPoses call, the instruction before the call: a string constant or null.
        string PaletteName(int call, bool straight, string where)
        {
            string name = straight ? Literal(call - 1) : null;
            if (name == null && !(straight && code[call - 1].Id == 0x14))
                throw new SourceException(ProfileCodes.Other, $"{where}: write the palette name as a string constant in the call, such as sharedPalette: \"actors\", or leave it out. The compiler builds the shared palette at compile time.", method, code[call].Start);
            if (name is { Length: 0 })
                throw new SourceException(ProfileCodes.Other, $"{where}: the palette name is empty. Give the group a name, such as sharedPalette: \"actors\", or leave it out.", method, code[call].Start);
            return name;
        }

        // LoadPoses: five instructions before the call, the path, the pose width and height, the sprite size and the
        // palette name or null.
        (int, string, int, string, (int, int, int)?, bool) PosesCall(int call)
        {
            const string where = "Graphics.LoadPoses";
            bool straight = call >= 5 && Enumerable.Range(call - 4, 5).All(i => !targets.Contains(code[i].Start));
            string name = PaletteName(call, straight, where);
            int? width = straight ? Number(call - 4) : null, height = straight ? Number(call - 3) : null;
            if (width is not > 0 || height is not > 0)
                throw new SourceException(ProfileCodes.Other, $"{where}: write the pose width and height as numbers in the call, such as 48, 32. The compiler cuts the PNG at compile time.", method, code[call].Start);
            int? sprite = Number(call - 2);
            if (sprite is not (8 or 16 or 32 or 64))
                throw new SourceException(ProfileCodes.Other, $"{where}: write the sprite size as a number in the call: 8, 16, 32 or 64. The compiler cuts each pose into sprites of that size.", method, code[call].Start);
            string path = Literal(call - 5);
            if (path == null)
                throw new SourceException(ProfileCodes.Other, $"{where}: write the PNG path as a string constant in the call, such as \"Resources/hero.png\". The compiler reads the PNG at compile time.", method, code[call].Start);
            return (code[call - 5].End, path, name == null ? -1 : code[call - 1].End, name, (width.Value, height.Value, sprite.Value), true);
        }

        // LoadPoseBlock: three instructions before the call, the path, the size and the palette name or null.
        (int, string, int, string, (int, int, int)?, bool) PoseBlockCall(int call)
        {
            const string where = "Graphics.LoadPoseBlock";
            bool straight = call >= 3 && !targets.Contains(code[call].Start) && !targets.Contains(code[call - 1].Start) && !targets.Contains(code[call - 2].Start);
            string name = PaletteName(call, straight, where);
            int? frameSize = straight ? Number(call - 2) : null;
            if (frameSize is not (8 or 16 or 32 or 64))
                throw new SourceException(ProfileCodes.Other, $"{where}: write the pose size as a number in the call: 8, 16, 32 or 64. The compiler cuts the PNG at compile time.", method, code[call].Start);
            string path = Literal(call - 3);
            if (path == null)
                throw new SourceException(ProfileCodes.Other, $"{where}: write the PNG path as a string constant in the call, such as \"Resources/hero.png\". The compiler reads the PNG at compile time.", method, code[call].Start);
            return (code[call - 3].End, path, name == null ? -1 : code[call - 1].End, name, (frameSize.Value, frameSize.Value, 0), false);
        }
    }

    static int OperandSize(ushort id, byte[] il, int at) => Codes[id].OperandType switch
    {
        System.Reflection.Emit.OperandType.InlineNone => 0,
        System.Reflection.Emit.OperandType.ShortInlineBrTarget or System.Reflection.Emit.OperandType.ShortInlineI
            or System.Reflection.Emit.OperandType.ShortInlineVar => 1,
        System.Reflection.Emit.OperandType.InlineVar => 2,
        System.Reflection.Emit.OperandType.InlineI8 or System.Reflection.Emit.OperandType.InlineR => 8,
        System.Reflection.Emit.OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
        _ => 4,
    };

    /// <summary>The innermost SourceException of an error chain, if any.</summary>
    public static SourceException Of(Exception error)
    {
        SourceException found = null;
        for (var e = error; e != null; e = e.InnerException)
            if (e is SourceException source) found = source;
        return found;
    }
}
