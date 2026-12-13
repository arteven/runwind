using System.Reflection;
using System.Runtime.InteropServices;

namespace Runwind.Playback.Mpv;

/// <summary>
/// Finds and loads libmpv: for the player once, on first use, so a machine without libmpv still runs
/// everything else; and for the tool check only for a moment, to ask its version (<see cref="Inspect"/>),
/// which the app does at start-up and again as the tools are looked at.
/// </summary>
internal static class MpvLibrary
{
    // The client API major version this binding is written against (libmpv.so.2, mpv-2.dll).
    private const ulong SupportedMajorVersion = 2;

    private static readonly object Gate = new();
    private static nint _handle;
    private static string? _loaded;

    static MpvLibrary()
    {
        // Calls into libmpv name the library "mpv"; hand them whichever file was found. Set once per assembly.
        NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), (name, _, _) =>
            name == MpvNative.Library ? Volatile.Read(ref _handle) : IntPtr.Zero);
    }

    /// <summary>
    /// Loads libmpv. <paramref name="configuredPath"/> (a file the user set) is tried first, then the
    /// platform's usual names unless <paramref name="searchUsualNames"/> is off. Loading a library that
    /// is already loaded is cheap, and a failure is retried on the next call, because the user may
    /// have installed libmpv since.
    /// </summary>
    internal static unsafe MpvLoadResult Load(string? configuredPath, bool searchUsualNames)
    {
        lock (Gate)
        {
            var tried = new List<string>();
            foreach (var candidate in Candidates(configuredPath, searchUsualNames))
            {
                tried.Add(candidate);
                if (!NativeLibrary.TryLoad(candidate, out var handle))
                {
                    continue;
                }

                // A file with that name that isn't libmpv, or a version this binding can't talk to.
                if (!NativeLibrary.TryGetExport(handle, "mpv_client_api_version", out var versionExport))
                {
                    NativeLibrary.Free(handle);
                    continue;
                }

                var version = ((delegate* unmanaged<ulong>)versionExport)();
                if (version >> 16 != SupportedMajorVersion)
                {
                    NativeLibrary.Free(handle);
                    return new MpvLoadResult.Unavailable($"{candidate} has client API {version >> 16}.{version & 0xFFFF}, and Runwind needs {SupportedMajorVersion}.x.");
                }

                Volatile.Write(ref _handle, handle);
                _loaded = candidate;
                return new MpvLoadResult.Loaded();
            }

            return new MpvLoadResult.Unavailable($"libmpv was not found (tried {string.Join(", ", tried)}).");
        }
    }

    /// <summary>What was loaded: the candidate that worked. Null before libmpv has been loaded.</summary>
    internal static string? Loaded => _loaded;

    /// <summary>
    /// Looks at libmpv without using it: the first candidate that loads is asked its client API version and let go.
    /// What the player has loaded is untouched.
    /// </summary>
    internal static unsafe MpvInspection Inspect(string? configuredPath, bool searchUsualNames)
    {
        lock (Gate)
        {
            var tried = new List<string>();
            foreach (var candidate in Candidates(configuredPath, searchUsualNames))
            {
                tried.Add(candidate);
                if (!NativeLibrary.TryLoad(candidate, out var handle))
                {
                    continue;
                }

                try
                {
                    if (!NativeLibrary.TryGetExport(handle, "mpv_client_api_version", out var versionExport))
                    {
                        continue;
                    }

                    var version = ((delegate* unmanaged<ulong>)versionExport)();
                    return new MpvInspection.Found(candidate, (int)(version >> 16), (int)(version & 0xFFFF), SupportedMajorVersion: (int)SupportedMajorVersion);
                }
                finally
                {
                    // Loading counts: a copy the player holds stays loaded.
                    NativeLibrary.Free(handle);
                }
            }

            return new MpvInspection.NotFound(tried);
        }
    }

    private static IEnumerable<string> Candidates(string? configuredPath, bool searchUsualNames)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            yield return configuredPath;
        }

        if (!searchUsualNames)
        {
            yield break;
        }

        if (OperatingSystem.IsWindows())
        {
            yield return "libmpv-2.dll";
            yield return "mpv-2.dll";
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "libmpv.2.dylib";
            yield return "libmpv.dylib";
        }
        else
        {
            yield return "libmpv.so.2";
            yield return "libmpv.so";
        }
    }
}

internal abstract record MpvLoadResult
{
    private MpvLoadResult() { }

    internal sealed record Loaded : MpvLoadResult;

    internal sealed record Unavailable(string Reason) : MpvLoadResult;
}

internal abstract record MpvInspection
{
    private MpvInspection() { }

    internal sealed record Found(string Candidate, int Major, int Minor, int SupportedMajorVersion) : MpvInspection;

    internal sealed record NotFound(IReadOnlyList<string> Tried) : MpvInspection;
}
