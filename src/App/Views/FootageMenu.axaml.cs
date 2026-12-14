using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Runwind.App.Views;

/// <summary>The list of a Run's Footage that a picker opens. Choosing a line raises <see cref="Chosen"/>, for the picker to close.</summary>
public partial class FootageMenu : UserControl
{
    public FootageMenu() => InitializeComponent();

    /// <summary>Raised when a line is chosen. Before its command runs: the picker closes after it, not with it.</summary>
    public event EventHandler? Chosen;

    private void OnChosen(object? sender, RoutedEventArgs e) => Chosen?.Invoke(this, EventArgs.Empty);
}
