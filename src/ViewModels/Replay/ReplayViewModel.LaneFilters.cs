using System.Collections.Immutable;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.GameData;
using Runwind.Core.Runs;
using Runwind.Core.Settings;

namespace Runwind.ViewModels.Replay;

// What the lanes leave off, by role: the row chooser, hiding one row, and the Casts row's categories. All of it is a view
// setting, saved globally.
public sealed partial class ReplayViewModel
{
    // The roles whose last choice could not be saved: their lanes say so.
    private readonly HashSet<PartyRole> _laneFiltersUnsaved = [];

    // The popover last asked for, kept up to date with the settings and the model.
    private LaneMenu? _laneMenu;

    /// <summary>The row chooser of a lane's role: a line for each row the lane can have.</summary>
    public LaneMenu RowMenuOf(int lane)
    {
        var role = Party.Lanes[lane].Member.Role;
        var choices = ChoosableRows(lane).Select(row => new LaneMenuChoice(
            row.Label,
            () => _viewSettings.LaneFiltersOf(role).Shows(row.Key),
            shown => SaveLaneFilters(role, _viewSettings.SetRowHiddenAsync(role, row.Key, !shown, CancellationToken.None))));
        return _laneMenu = new LaneMenu(
            $"{TrackedRows.RoleName(role)} rows",
            [.. choices],
            new RelayCommand(() => SaveLaneFilters(role, _viewSettings.ResetRowsAsync(role, CancellationToken.None))));
    }

    /// <summary>The category filter of the Casts row of a lane's role.</summary>
    public LaneMenu CastMenuOf(int lane)
    {
        var role = Party.Lanes[lane].Member.Role;
        var choices = Enum.GetValues<CastCategory>().Select(category => new LaneMenuChoice(
            TrackedRows.LabelOf(category),
            () => _viewSettings.LaneFiltersOf(role).Shows(category),
            shown => SaveLaneFilters(role, _viewSettings.SetCastCategoryAsync(role, category, shown, CancellationToken.None)),
            () => TrackedRows.NeedsGameData(category) && Model?.GameData.HasFlag(GameDataKinds.CooldownCategories) != true ? "Needs game data" : null,
            TrackedRows.KindOf(category)));
        return _laneMenu = new LaneMenu(
            $"{TrackedRows.RoleName(role)} casts",
            [.. choices],
            new RelayCommand(() => SaveLaneFilters(role, _viewSettings.ResetCastCategoriesAsync(role, CancellationToken.None))));
    }

    /// <summary>The ⊘ on a row of a Tracked lane: the row is hidden on every lane of its role.</summary>
    [RelayCommand]
    private void HideRow(TimelineRowLayout row)
    {
        if (row.Key is { } key)
        {
            var role = Party.Lanes[row.Lane].Member.Role;
            SaveLaneFilters(role, _viewSettings.SetRowHiddenAsync(role, key, hidden: true, CancellationToken.None));
        }
    }

    // The rows a lane can have, hidden or not: a tank's cooldown rows each, once game data tells them apart.
    private IEnumerable<(LaneRow Key, string Label)> ChoosableRows(int lane)
    {
        foreach (var row in TrackedRows.For(Party.Lanes[lane]))
        {
            var cooldowns = row == TimelineRow.Defensives && Party.Lanes[lane].Member.Role == PartyRole.Tank ? Party.CooldownRows(lane) : [];
            if (cooldowns.IsEmpty)
            {
                yield return (TrackedRows.KeyOf(row), TrackedRows.ChooserLabelOf(row));
            }

            foreach (var cooldown in cooldowns)
            {
                yield return (TrackedRows.KeyOf(TimelineRow.Cooldown, cooldown.Ability), cooldown.Name);
            }
        }
    }

    private ImmutableDictionary<PartyRole, LaneFilters> FiltersByRole() =>
        Enum.GetValues<PartyRole>().ToImmutableDictionary(role => role, _viewSettings.LaneFiltersOf);

    // The choice has applied by now; what is left is to say when it could not be saved.
    private void SaveLaneFilters(PartyRole role, Task<bool> save) => SaveTask = SaveLaneFiltersAsync(role, save);

    private async Task SaveLaneFiltersAsync(PartyRole role, Task<bool> save)
    {
        if (await save)
        {
            // A save writes what earlier ones could not.
            _laneFiltersUnsaved.Clear();
        }
        else
        {
            _laneFiltersUnsaved.Add(role);
        }

        if (!_disposed)
        {
            RefreshLayout();
        }
    }
}
