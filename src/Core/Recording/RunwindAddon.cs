using System.Collections.Immutable;
using System.Globalization;

namespace Runwind.Core.Recording;

/// <summary>The facts about the Runwind addon that don't depend on the machine. Pure.</summary>
public static class RunwindAddonFacts
{
    /// <summary>The addon's folder in <c>Interface/AddOns</c>.</summary>
    public const string Folder = "Runwind";

    /// <summary>
    /// The folders of the addons that turn combat logging on and off too, so that two of them would fight. Matched by folder name
    /// alone, whether the addon is enabled or not: the game's <c>WTF</c> folder is never read.
    /// </summary>
    public static ImmutableArray<string> ConflictingFolders { get; } = ["SimpleCombatLogger", "AutoCombatLogger", "AutoInstanceLog"];

    /// <summary>
    /// The game's <c>Interface/AddOns</c> folder, next to the <c>Logs</c> folder in <c>_retail_</c>. Null when
    /// <paramref name="logsFolder"/> has no parent.
    /// </summary>
    public static string? AddonsFolderOf(string logsFolder) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(logsFolder)) is { Length: > 0 } retail ? Path.Combine(retail, "Interface", "AddOns") : null;
}

/// <summary>
/// What an addon's TOC file says of it: its <c>## Version</c> and the highest game interface number it names in <c>## Interface</c>
/// (12.1.7 is 120107). One TOC format, read the same for the copy Runwind ships and the copy in the game's folder.
/// </summary>
public sealed record AddonToc(Version Version, int Interface)
{
    /// <summary>Reads a TOC's text; null when it has no readable version or interface line.</summary>
    public static AddonToc? TryRead(string text)
    {
        Version? version = null;
        int? gameInterface = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("## Version:", StringComparison.OrdinalIgnoreCase) && Version.TryParse(line["## Version:".Length..].Trim(), out var read))
            {
                version = read;
            }
            else if (line.StartsWith("## Interface:", StringComparison.OrdinalIgnoreCase))
            {
                var numbers = line["## Interface:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0)
                    .Where(n => n > 0)
                    .ToList();
                if (numbers.Count > 0)
                {
                    gameInterface = numbers.Max();
                }
            }
        }

        return version is not null && gameInterface is { } found ? new AddonToc(version, found) : null;
    }
}

/// <summary>A game build as the logs name it (<c>12.1.7</c>) and as the TOC does (<c>120107</c>).</summary>
public static class GameBuild
{
    /// <summary>The interface number of a build such as <c>12.1.7</c> (major × 10000 + minor × 100 + patch); null when it doesn't read.</summary>
    public static int? InterfaceOf(string build)
    {
        var parts = build.Split('.');
        if (parts.Length < 3
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
        {
            return null;
        }

        return major * 10000 + minor * 100 + patch;
    }
}

/// <summary>Whether the addon is in the game's folder, and whether it is the copy Runwind ships.</summary>
public enum AddonInstall
{
    NotInstalled,

    /// <summary>Installed, and not older than the copy Runwind ships.</summary>
    Current,

    /// <summary>Installed, and Runwind's own copy is newer (or the installed one has no readable version).</summary>
    Older,
}

/// <summary>What is in the game's <c>Interface/AddOns</c>: Runwind's addon, and the other combat logging addons found by folder.</summary>
public sealed record AddonState(AddonInstall Install, ImmutableArray<string> Conflicts)
{
    /// <summary>Whether another combat logging addon is there.</summary>
    public bool HasConflict => !Conflicts.IsDefaultOrEmpty;

    // A record compares an array by reference: two states are equal when they name the same folders.
    public bool Equals(AddonState? other) =>
        other is not null && Install == other.Install && (Conflicts.IsDefault ? [] : Conflicts).SequenceEqual(other.Conflicts.IsDefault ? [] : other.Conflicts);

    public override int GetHashCode() => HashCode.Combine(Install, Conflicts.IsDefault ? 0 : Conflicts.Length);
}

/// <summary>What installing the addon did. A closed type.</summary>
public abstract record AddonInstallResult
{
    private AddonInstallResult() { }

    /// <summary>The addon was copied in, as a first install or an update.</summary>
    public sealed record Installed(bool Updated) : AddonInstallResult;

    /// <summary>Not installed: another combat logging addon is there, and the user removes it first.</summary>
    public sealed record Refused(ImmutableArray<string> Conflicts) : AddonInstallResult;

    /// <summary>The copy failed, with a reason for the user.</summary>
    public sealed record Failed(string Reason) : AddonInstallResult;
}

/// <summary>
/// The Runwind addon in the game's folder: looking at it and copying Runwind's own copy in. An extension point with one production
/// adapter (files, with the addon embedded in Runwind), and an in-memory fake for tests.
/// </summary>
public interface IRunwindAddon
{
    /// <summary>The copy of the addon Runwind carries.</summary>
    AddonToc Shipped { get; }

    /// <summary>What is in <c>Interface/AddOns</c> next to <paramref name="logsFolder"/>. Reads nothing but folder names and the addon's own TOC.</summary>
    Task<AddonState> CheckAsync(string logsFolder, CancellationToken cancellationToken);

    /// <summary>
    /// Copies the addon to <c>Interface/AddOns/Runwind</c> and touches nothing else. Refused while another combat logging addon is
    /// there, unless Runwind's own is already installed (then it is only updated).
    /// </summary>
    Task<AddonInstallResult> InstallAsync(string logsFolder, CancellationToken cancellationToken);
}

/// <summary>Whether the game is running. An extension point with one production adapter (the process list).</summary>
public interface IWowProcess
{
    Task<bool> IsRunningAsync(CancellationToken cancellationToken);
}
