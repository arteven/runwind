using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Runwind.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    // Choosing from a row's menu closes it. Posted: a button raises Click before it runs its command, and a menu closed
    // here would take the command away with it.
    private void OnMenuChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        if (sender is Visual item && item.FindAncestorOfType<PopupRoot>()?.Parent is Popup popup)
        {
            popup.Close();
        }
    });
}
