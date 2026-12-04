// SPDX-License-Identifier: MPL-2.0
static class ProjectFiles
{
    // Older projects use the French names for these directories and optional files.
    public static IEnumerable<string> FilesIn(string project, string pattern, params string[] directories) =>
        directories.Select(directory => Path.Combine(project, directory))
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, pattern))
            .Order(StringComparer.Ordinal);

    public static string FirstFile(string project, params string[] paths) =>
        paths.Select(path => Path.Combine(project, path)).FirstOrDefault(File.Exists);

    public static string CustomAudioDriver(string project) =>
        FirstFile(project, "AudioDriver.spc", "ProgrammeAudio.spc");
}
