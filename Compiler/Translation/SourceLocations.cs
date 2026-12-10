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
