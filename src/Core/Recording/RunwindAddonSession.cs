using Microsoft.Extensions.Logging;
using Runwind.Core.Settings;

namespace Runwind.Core.Recording;

/// <summary>
/// The Runwind addon as the running app sees it: what is in the game's <c>Interface/AddOns</c>, kept up to date. It looks again
/// when the WoW folder changes and when the Recorder's status changes (a key starting or ending), so a combat logging addon
/// that turns up later is noticed. Installed and older than Runwind's own copy, it is updated with no question asked; if
/// the game is running then, it is said to need a restart, which the game only does at startup.
/// </summary>
public sealed class RunwindAddonSession
{
    private readonly RecorderSettingsSession _settings;
    private readonly IRunwindAddon _addon;
    private readonly IWowProcess _game;
    private readonly ILogger<RunwindAddonSession> _logger;

    // One look or install at a time: both touch the same folder.
    private readonly SemaphoreSlim _busy = new(1, 1);

    // The Logs folder the last install failed for: another folder, or the addon turning up there anyway, ends the failure.
    private string? _failedFor;

    public RunwindAddonSession(RecorderSettingsSession settings, IRunwindAddon addon, IWowProcess game, IRecorderStatusSource status, ILogger<RunwindAddonSession> logger)
    {
        _settings = settings;
        _addon = addon;
        _game = game;
        _logger = logger;
        settings.Changed += OnSomethingChanged;
        status.Changed += OnSomethingChanged;
    }

    /// <summary>The copy of the addon Runwind carries.</summary>
    public AddonToc Shipped => _addon.Shipped;

    /// <summary>What the game's folder holds; null until it has been looked at, or while the WoW folder isn't known.</summary>
    public AddonState? State { get; private set; }

    /// <summary>Why the last install or update didn't work, or null.</summary>
    public string? Failure { get; private set; }

    /// <summary>Whether the addon was installed or updated while the game was running, so the game must restart to load it.</summary>
    public bool RestartNeeded { get; private set; }

    /// <summary>Raised, on whatever thread did the work, when <see cref="State"/>, <see cref="Failure"/> or <see cref="RestartNeeded"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Looks at the game's folder, and updates the addon when it is installed and older than Runwind's.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _busy.WaitAsync(cancellationToken);
        try
        {
            if (_settings.WowLogsFolder is not { } logs)
            {
                Set(null, null, false);
                return;
            }

            var state = await _addon.CheckAsync(logs, cancellationToken);
            var restart = RestartNeeded;
            var failure = logs == _failedFor && state.Install != AddonInstall.Current ? Failure : null;
            if (state.Install == AddonInstall.Older)
            {
                (state, restart, failure) = await InstallLockedAsync(logs, userAsked: false, cancellationToken);
            }
            else if (restart && !await _game.IsRunningAsync(cancellationToken))
            {
                restart = false; // the game was closed since: it loads the addon at its next start
            }

            Set(state, failure, restart);
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>"Install addon": copies the addon in. Refused while another combat logging addon is there.</summary>
    public async Task InstallAsync(CancellationToken cancellationToken)
    {
        await _busy.WaitAsync(cancellationToken);
        try
        {
            if (_settings.WowLogsFolder is not { } logs)
            {
                return;
            }

            var (state, restart, failure) = await InstallLockedAsync(logs, userAsked: true, cancellationToken);
            Set(state, failure, restart);
        }
        finally
        {
            _busy.Release();
        }
    }

    private async Task<(AddonState State, bool Restart, string? Failure)> InstallLockedAsync(string logs, bool userAsked, CancellationToken cancellationToken)
    {
        var result = await _addon.InstallAsync(logs, cancellationToken);
        var state = await _addon.CheckAsync(logs, cancellationToken);
        switch (result)
        {
            case AddonInstallResult.Installed installed:
                var running = await _game.IsRunningAsync(cancellationToken);
                _logger.LogInformation("The Runwind addon {What} (version {Version}); the game is {Game}", installed.Updated ? "was updated" : "was installed", _addon.Shipped.Version, running ? "running, so it needs a restart" : "not running");
                return (state, running, null);
            case AddonInstallResult.Refused refused:
                _logger.LogInformation("The Runwind addon was not installed: {Conflicts} is there", string.Join(", ", refused.Conflicts));
                return (state, RestartNeeded, null);
            case AddonInstallResult.Failed failed:
                // A failed "Install addon" is a failed user action; a failed automatic update is only a degraded one.
                _logger.Log(userAsked ? LogLevel.Error : LogLevel.Warning, "The Runwind addon could not be installed: {Reason}", failed.Reason);
                _failedFor = logs;
                return (state, RestartNeeded, failed.Reason);
            default:
                throw new ArgumentOutOfRangeException(nameof(result), result, "No outcome for this.");
        }
    }

    private void Set(AddonState? state, string? failure, bool restart)
    {
        var same = Equals(State, state) && Failure == failure && RestartNeeded == restart;
        (State, Failure, RestartNeeded) = (state, failure, restart);
        if (!same)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Raised by the settings and the Recorder, and the work is async: handled here, at the edge, so a failure is logged and never unobserved.
    private async void OnSomethingChanged(object? sender, EventArgs e)
    {
        try
        {
            await RefreshAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The Runwind addon could not be looked at");
        }
    }
}
