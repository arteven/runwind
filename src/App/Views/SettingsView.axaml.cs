using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Runwind.App.Views;

public partial class SettingsView : UserControl
{
    // How far below the top of the page a section's heading sits once its category is chosen.
    private const double Above = 20;

    // Where the last chosen category scrolled to: there the lit one stays, though a section near the end of the page
    // can't come all the way up.
    private double? _chosenAt;

    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ViewModels.SettingsViewModel settings)
            {
                settings.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(settings.Section) && settings.Section is { } section)
                    {
                        // After layout: the page was only just shown, so its sections have no place yet.
                        Dispatcher.UIThread.Post(() => Show(section), DispatcherPriority.Loaded);
                    }
                };
            }
        };
    }

    // The page was opened at a section by something elsewhere: "Set path" on Footage.
    private void Show(ViewModels.SettingsSection section)
    {
        var category = CategoryButtons.FirstOrDefault(button => (string?)button.Tag == $"{section}Section");
        if (category is not null)
        {
            OnCategoryChosen(category, new RoutedEventArgs());
        }
    }

    private IEnumerable<Button> CategoryButtons => Categories.Children.OfType<Button>();

    private Control SectionOf(Button category) => this.GetControl<Control>((string)category.Tag!);

    private double TopOf(Control section) => section.TranslatePoint(default, Stack)!.Value.Y + Stack.Margin.Top;

    private void OnCategoryChosen(object? sender, RoutedEventArgs e)
    {
        var category = (Button)sender!;
        var furthest = Math.Max(0, Sections.Extent.Height - Sections.Viewport.Height);
        var at = Math.Clamp(TopOf(SectionOf(category)) - Above, 0, furthest);
        _chosenAt = at;
        Sections.Offset = new Vector(0, at);
        Light(category);
    }

    private void OnSectionsScrolled(object? sender, ScrollChangedEventArgs e)
    {
        var offset = Sections.Offset.Y;
        if (_chosenAt is { } chosen && Math.Abs(offset - chosen) < 1)
        {
            return;
        }

        _chosenAt = null;
        var shown = CategoryButtons.Where(button => button.IsVisible).ToList();
        if (shown.Count == 0)
        {
            return;
        }

        // At the end of the page the last section is the one being read, however little of the page it takes.
        var atEnd = offset > 0 && offset >= Sections.Extent.Height - Sections.Viewport.Height - 1;
        Light(atEnd ? shown[^1] : shown.LastOrDefault(button => TopOf(SectionOf(button)) - Above <= offset + 1) ?? shown[0]);
    }

    private void Light(Button category)
    {
        foreach (var button in CategoryButtons)
        {
            button.Classes.Set("on", button == category);
        }
    }

    // Closing now would take the button away before its command has run.
    private void OnResetChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => ResetViewSettings.Flyout?.Hide());
}
