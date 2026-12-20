using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Recording;

namespace Runwind.ViewModels.Status;

/// <summary>
/// The Combat logging row of the Recorder group: whether the Runwind addon is there to turn logging on for every key, and the
/// warnings about the combat log it reads (the addon out of date for the game, no advanced lines, another logging addon in the way).
/// "Install addon" is the row's fix. The row has nothing to say until the game's folder is known.
/// </summary>
public sealed partial class CombatLoggingViewModel : ObservableObject
{
    private readonly RunwindAddonSession _addon;
    private readonly IRecorderStatusSource _status;
    private SynchronizationContext? _context;

    public CombatLoggingViewModel(RunwindAddonSession addon, IRecorderStatusSource status)
    {
        _addon = addon;
        _status = status;
        _context = SynchronizationContext.Current;
        addon.Changed += (_, _) => RefreshOnItsContext();
        status.Changed += (_, _) => RefreshOnItsContext();
        Refresh();
    }

    /// <summary>Raised when the row changed, so the group's state and the status icon can follow.</summary>
    public event EventHandler? Refreshed;

    /// <summary>Whether the row is listed: the game's folder is known, so the addon's folder was looked at.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    [ObservableProperty]
    public partial StatusState State { get; private set; } = StatusState.Ok;

    /// <summary>Whether the row is a warning: its value is then shown in amber.</summary>
    [ObservableProperty]
    public partial bool IsWarning { get; private set; }

    /// <summary>The row's value, one line.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>The fix, and what else is wrong, or null.</summary>
    [ObservableProperty]
    public partial string? Detail { get; private set; }

    /// <summary>Whether "Install addon" is offered: the addon isn't installed and no other combat logging addon is in the way.</summary>
    [ObservableProperty]
    public partial bool CanInstall { get; private set; }

    [RelayCommand]
    private Task InstallAsync() => _addon.InstallAsync(CancellationToken.None);

    // The Recorder works on its own thread; what it reports is shown on the one the screen was made on.
    private void RefreshOnItsContext()
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            Refresh();
        }
        else
        {
            _context.Post(_ => Refresh(), null);
        }
    }

    private void Refresh()
    {
        _context ??= SynchronizationContext.Current;
        var report = CombatLoggingCheck.Evaluate(_addon.State, _addon.Shipped, _status.Log, _addon.RestartNeeded, _addon.Failure);
        IsVisible = report is not null;
        State = report?.Severity == CheckSeverity.Warning ? StatusState.Warning : StatusState.Ok;
        IsWarning = State == StatusState.Warning;
        Summary = report?.Summary ?? string.Empty;
        Detail = report?.Detail;
        CanInstall = report?.CanInstall ?? false;
        Refreshed?.Invoke(this, EventArgs.Empty);
    }
}
