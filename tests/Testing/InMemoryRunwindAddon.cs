using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>
/// The Runwind addon in a made-up game folder: one <see cref="State"/> for every Logs folder, changed by what a test or a scene
/// sets and by <see cref="InstallAsync"/>, which behaves as the file adapter does.
/// </summary>
public sealed class InMemoryRunwindAddon : IRunwindAddon
{
    /// <summary>The copy Runwind carries: version 1.0.0 for game build 12.1.7, until a test says otherwise.</summary>
    public AddonToc Shipped { get; set; } = new(new Version(1, 0, 0), 120107);

    /// <summary>What the folder holds: nothing and no other addon, until a test or scene says otherwise.</summary>
    public AddonState State { get; set; } = new(AddonInstall.NotInstalled, []);

    /// <summary>When set, an install fails with it as the reason.</summary>
    public string? FailWith { get; set; }

    /// <summary>How many times the addon was copied in.</summary>
    public int Copies { get; private set; }

    public Task<AddonState> CheckAsync(string logsFolder, CancellationToken cancellationToken) => Task.FromResult(State);

    public Task<AddonInstallResult> InstallAsync(string logsFolder, CancellationToken cancellationToken)
    {
        if (State.Install == AddonInstall.NotInstalled && State.HasConflict)
        {
            return Task.FromResult<AddonInstallResult>(new AddonInstallResult.Refused(State.Conflicts));
        }

        if (FailWith is { } reason)
        {
            return Task.FromResult<AddonInstallResult>(new AddonInstallResult.Failed(reason));
        }

        var updated = State.Install != AddonInstall.NotInstalled;
        State = State with { Install = AddonInstall.Current };
        Copies++;
        return Task.FromResult<AddonInstallResult>(new AddonInstallResult.Installed(updated));
    }
}
