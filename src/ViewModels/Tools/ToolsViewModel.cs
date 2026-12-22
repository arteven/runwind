using Runwind.Core.Locations;
using Runwind.Core.Tools;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels.Tools;

/// <summary>The tools, a line each: shared by the status list and Settings → Tools.</summary>
public sealed class ToolsViewModel
{
    private readonly ToolsSession _session;

    public ToolsViewModel(ToolsSession session, AppLocations locations, IFilePicker files)
    {
        _session = session;
        Items = [.. session.Tools.Select(tool => new ToolViewModel(tool, session, locations, files))];
        session.Changed += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Every tool, for Settings → Tools.</summary>
    public IReadOnlyList<ToolViewModel> Items { get; }

    public bool HasItems => Items.Count > 0;

    /// <summary>The tools of the status list: those Footage needs. The recorder's are left out until Auto-record is on.</summary>
    public IReadOnlyList<ToolViewModel> StatusItems => [.. Items.Where(item => !item.Tool.IsForRecording())];

    public bool HasStatusItems => StatusItems.Count > 0;

    /// <summary>Raised when a line has changed.</summary>
    public event EventHandler? Refreshed;

    /// <summary>What the tools put on the status bar's icon: an error when one of <see cref="StatusItems"/> can't be used.</summary>
    public StatusState Overall => StatusItems.Any(item => item.State == StatusState.Missing) ? StatusState.Error : StatusState.Ok;

    /// <summary>Looks for every tool again, so that what the user looks at is current.</summary>
    public void Recheck() => _ = _session.CheckAllAsync(CancellationToken.None);

    private void Refresh()
    {
        foreach (var item in Items)
        {
            item.Show(_session.StateOf(item.Tool), _session.UserPathOf(item.Tool));
        }

        Refreshed?.Invoke(this, EventArgs.Empty);
    }
}
