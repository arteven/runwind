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

    // The menu that is open: the rows' menus share this view, and only one is open at a time.
    private FlyoutBase? _openMenu;

    private void OnMenuOpened(object? sender, EventArgs e) => _openMenu = sender as FlyoutBase;

    // Remove from Library closes the menu and leaves the focus to the question it asks.
    private void OnRemoveChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        _openMenu?.Hide();
        _openMenu = null;
    });

    // Choosing from a row's menu closes it. Posted: a button raises Click before it runs its command, and a menu closed
    // here would take the command away with it.
    private void OnMenuChosen(object? sender, RoutedEventArgs e)
    {
        var row = (sender as Control)?.DataContext;
        Dispatcher.UIThread.Post(() =>
        {
            _openMenu?.Hide();
            _openMenu = null;

            // Closing the menu gives the focus back to its button: the field this row's choice put up takes it from there.
            // Other rows may have their fields up too.
            this.GetVisualDescendants().OfType<TextBox>()
                .FirstOrDefault(field => field.Name == "ReplaceField" && field.IsEffectivelyVisible && field.DataContext == row)?.Focus();
        });
    }
}
