namespace Runwind.Sources.Tools;

/// <summary>Finds a program the way the system does: in each folder of <c>PATH</c>, in order.</summary>
public static class ExecutableFinder
{
    /// <param name="name">The program's name, without an extension: "yt-dlp".</param>
    /// <param name="path">The <c>PATH</c> variable.</param>
    /// <param name="windowsExtensions">The <c>PATHEXT</c> variable on Windows; null elsewhere, where a name is used as it is.</param>
    /// <param name="fileExists">Whether a file is there. Taken so that a test needs no disk.</param>
    /// <returns>The full path of the first match, or null.</returns>
    public static string? Find(string name, string? path, string? windowsExtensions, Func<string, bool> fileExists)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        // Windows runs a file by its extension: a bare name there is some other system's script.
        var names = windowsExtensions is null
            ? [name]
            : windowsExtensions.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(extension => name + extension.ToLowerInvariant()).ToArray();
        foreach (var folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // A relative folder in PATH is the working folder's, which is not where a tool is installed.
            if (!Path.IsPathRooted(folder))
            {
                continue;
            }

            foreach (var candidate in names)
            {
                var full = Path.Combine(folder, candidate);
                if (fileExists(full))
                {
                    return full;
                }
            }
        }

        return null;
    }
}
