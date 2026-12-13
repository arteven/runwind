using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Locations;

namespace Runwind.ViewModels;

/// <summary>A line of Settings → Storage: a folder Runwind keeps files in, with "Open folder".</summary>
public sealed partial class StorageFolder(string label, string path, string shownPath, IFolderOpener opener) : ObservableObject
{
    public string Label { get; } = label;

    public string Path { get; } = path;

    /// <summary>The path as written on the line.</summary>
    public string ShownPath { get; } = shownPath;

    /// <summary>Why the folder could not be opened, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsOpenError))]
    public partial string? OpenError { get; private set; }

    public bool ShowsOpenError => OpenError is not null;

    public void ClearError() => OpenError = null;

    [RelayCommand]
    private async Task OpenAsync()
    {
        OpenError = null;
        if (!await opener.OpenAsync(Path, CancellationToken.None))
        {
            OpenError = "Couldn't open this folder.";
        }
    }
}
