using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.GameData;

namespace Runwind.ViewModels.Status;

/// <summary>
/// Game data as the status list and Settings → Game data show it: a line per source, then one for the spell icons,
/// and "Update game data".
/// </summary>
public sealed partial class GameDataViewModel : ObservableObject
{
    private readonly GameDataSession _session;
    private readonly SpellIcons _icons;
    private readonly TimeProvider _timeProvider;
    private readonly GameDataSourceViewModel _iconLine;

    public GameDataViewModel(GameDataSession session, SpellIcons icons, TimeProvider timeProvider)
    {
        _session = session;
        _icons = icons;
        _timeProvider = timeProvider;
        _iconLine = new($"Spell icons ({icons.SourceName})", "Spell icons");
        Sources = [.. session.Statuses.Select(status => new GameDataSourceViewModel(status.Source.Name, status.Source.SettingsName)), _iconLine];
        session.Changed += (_, _) => Refresh();
        icons.StatusChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised after the lines were brought up to date.</summary>
    public event EventHandler? Refreshed;

    public IReadOnlyList<GameDataSourceViewModel> Sources { get; }

    /// <summary>Whether there is any source to list.</summary>
    public bool HasSources => Sources.Count > 0;

    /// <summary>Brings the lines up to date: "checked 2 days ago" moves with the days.</summary>
    public void Refresh()
    {
        foreach (var (line, status) in Sources.Zip(_session.Statuses))
        {
            line.Show(status, _timeProvider);
        }

        _iconLine.Show(_icons.Status, _icons.SourceName, _icons.Host);

        UpdateCommand.NotifyCanExecuteChanged();
        Refreshed?.Invoke(this, EventArgs.Empty);
    }

    private bool CanUpdate => !_session.IsUpdating;

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private Task UpdateAsync() => _session.UpdateAsync(CancellationToken.None);
}
