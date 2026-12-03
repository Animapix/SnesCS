// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

static class Asar
{
    static string Executable(string sdk)
    {
        string directory = Path.GetFullPath(Path.Combine(sdk, "Outils", "Asar"));
        if (OperatingSystem.IsWindows())
            return Path.Combine(directory, "asar.exe");

        string platform = (OperatingSystem.IsMacOS(), OperatingSystem.IsLinux(), RuntimeInformation.ProcessArchitecture) switch
        {
            (true, _, Architecture.X64 or Architecture.Arm64) => "osx-universal",
            (_, true, Architecture.X64) => "linux-x64",
            (_, true, Architecture.Arm64) => "linux-arm64",
            _ => throw new PlatformNotSupportedException($"Asar indisponible sur {RuntimeInformation.RuntimeIdentifier}.")
        };
        return Path.Combine(directory, platform, "asar");
    }

    public static byte[] Assembler(string sdk,string source)
    {
        string exe = Executable(sdk);
        string output=Path.Combine(Path.GetTempPath(),$"SnesCS-{Guid.NewGuid():N}.bin");
        try
        {
            // Certains extracteurs NuGet ne préservent pas le droit d’exécution.
            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(exe) & UnixFileMode.UserExecute) == 0)
                File.SetUnixFileMode(exe, File.GetUnixFileMode(exe) | UnixFileMode.UserExecute);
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
