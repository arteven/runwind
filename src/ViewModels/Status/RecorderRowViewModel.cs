using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Runwind.ViewModels.Status;

/// <summary>
/// One check of the Recorder group: its name, how it stands, what is wrong and the fix on its own row. The rows are listed in
/// the order they are fixed, so that fixing one unblocks the next.
/// </summary>
public sealed partial class RecorderRowViewModel(string name) : ObservableObject
{
    public string Name { get; } = name;

    /// <summary>The row's icon. Red states (<see cref="StatusState.Error"/> and <see cref="StatusState.Missing"/>) drive the status icon red, amber ones amber.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWarning))]
    [NotifyPropertyChangedFor(nameof(IsError))]
    public partial StatusState State { get; private set; } = StatusState.Ok;

    /// <summary>What the row holds when all is well: a version, "Found". Muted, at the right.</summary>
    [ObservableProperty]
    public partial string Value { get; private set; } = string.Empty;

    /// <summary>What is wrong, one line under the name, in the colour of the row's state; null when nothing is.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    /// <summary>More on the problem or how to fix it, muted; null when there is nothing to add.</summary>
    [ObservableProperty]
    public partial string? Hint { get; private set; }

    /// <summary>What the row's hover says (a path); null for none.</summary>
    [ObservableProperty]
    public partial string? Tooltip { get; private set; }

    /// <summary>The fix button's label, "Install addon"; null when there is nothing to fix here.</summary>
    [ObservableProperty]
    public partial string? FixLabel { get; private set; }

    [ObservableProperty]
    public partial ICommand? Fix { get; private set; }

    public bool IsWarning => State == StatusState.Warning;

    public bool IsError => State is StatusState.Error or StatusState.Missing;

    internal void Show(StatusState state, string value = "", string? message = null, string? hint = null, string? tooltip = null, string? fixLabel = null, ICommand? fix = null)
    {
        State = state;
        Value = value;
        Message = message;
        Hint = hint;
        Tooltip = tooltip;
        FixLabel = fix is null ? null : fixLabel;
        Fix = fix;
    }
}
