using CommunityToolkit.Mvvm.ComponentModel;

namespace Runwind.ViewModels.Status;

/// <summary>One line of the status list: a component, its state icon and the detail behind it.</summary>
public sealed partial class StatusComponentViewModel(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    public partial StatusState State { get; private set; } = StatusState.Busy;

    /// <summary>The state in words, one line.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>More on the state (the reason for an error), or null.</summary>
    [ObservableProperty]
    public partial string? Detail { get; private set; }

    public void Show(StatusDescription description)
    {
        State = description.State;
        Summary = description.Summary;
        Detail = description.Detail;
    }
}
