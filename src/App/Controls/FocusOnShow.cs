using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Runwind.App.Controls;

/// <summary>
/// <c>FocusOnShow.Enabled="True"</c> on a control: it takes the keyboard focus whenever it becomes visible on screen, so
/// a field that has just been put up is ready to paste into.
/// </summary>
public static class FocusOnShow
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Enabled", typeof(FocusOnShow));

    static FocusOnShow() => EnabledProperty.Changed.AddClassHandler<Control>((control, args) =>
    {
        if (args.NewValue is true)
        {
            control.PropertyChanged += OnPropertyChanged;
        }
        else
        {
            control.PropertyChanged -= OnPropertyChanged;
        }
    });

    public static bool GetEnabled(Control control) => control.GetValue(EnabledProperty);

    public static void SetEnabled(Control control, bool value) => control.SetValue(EnabledProperty, value);

    private static void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(Visual.IsEffectivelyVisible) && e.NewValue is true && sender is Control control)
        {
            Dispatcher.UIThread.Post(() => control.Focus(), DispatcherPriority.Loaded);
        }
    }
}
