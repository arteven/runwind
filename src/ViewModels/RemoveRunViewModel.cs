using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.ViewModels;

/// <summary>
/// The question asked before a Run is removed from the Library: Cancel leaves everything as it was, Remove
/// deletes the Run for good. A Run that can't be deleted keeps the question up, with the reason in it.
/// </summary>
public sealed partial class RemoveRunViewModel(RunRecord run, RunLibrary library) : ObservableObject
{
    public const string FailedText = "Couldn't delete the Run’s folder. Details are in the log.";

    /// <summary>The user chose to keep the Run.</summary>
    public event EventHandler? Cancelled;

    /// <summary>The Run is gone from the Library.</summary>
    public event EventHandler? Removed;

    // A recorded Run's video is deleted with it, Saved or not.
    public string Question { get; } =
        $"Remove {run.Summary.Dungeon} +{run.Summary.Level} from the Library? The Run’s folder{(run.RecordingFiles.Any() ? " and its recording are" : " is")} deleted. This can’t be undone.";

    /// <summary>The one red line under the question, or null.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>True while the Run is being deleted: it is too late to cancel.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool IsRemoving { get; private set; }

    [RelayCommand]
    private async Task RemoveAsync(CancellationToken cancellationToken)
    {
        ErrorMessage = null;
        IsRemoving = true;
        try
        {
            if (await library.RemoveAsync(run.Id, cancellationToken))
            {
                Removed?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                ErrorMessage = FailedText;
            }
        }
        finally
        {
            IsRemoving = false;
        }
    }

    private bool CanCancel() => !IsRemoving;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);
}
