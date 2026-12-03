// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;

static class Asar
{
    // Processus autonome Windows. Asar ne reçoit qu'une image de sortie temporaire.
    public static byte[] Assembler(string sdk,string source)
    {
        string exe=Path.GetFullPath(Path.Combine(sdk,"Outils","Asar","asar.exe"));
        string output=Path.Combine(Path.GetTempPath(),$"SnesCS-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(output,[]);
            var start=new ProcessStartInfo(exe) { UseShellExecute=false, CreateNoWindow=true };
            foreach(string argument in new[]{"--no-title-check","--fix-checksum=off","--pause-mode=never",Path.GetFullPath(source),output})
                start.ArgumentList.Add(argument);
            using var process=Process.Start(start)!;
            process.WaitForExit();
            if(process.ExitCode!=0) throw new InvalidDataException($"Assemblage impossible : {source}");
            return File.ReadAllBytes(output);
        }
        finally { File.Delete(output); }
    }
}
