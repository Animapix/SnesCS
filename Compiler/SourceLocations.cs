// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

/// <summary>A C# construct the SNES profile refuses, with the method and IL offset where it appears.</summary>
/// <param name="ilOffset">Offset of the refused instruction, or -1 when the whole method is concerned.</param>
sealed class SourceException(string reason, MethodBase method, int ilOffset, string opcode = null, Exception inner = null)
    : NotSupportedException(Describe(reason, method, ilOffset, opcode), inner)
{
    public MethodBase Method { get; } = method;
    public int ILOffset { get; } = ilOffset;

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

    /// <summary>The innermost SourceException of an error chain, if any.</summary>
    public static SourceException Of(Exception error)
    {
        SourceException found = null;
        for (var e = error; e != null; e = e.InnerException)
            if (e is SourceException source) found = source;
        return found;
    }
}
