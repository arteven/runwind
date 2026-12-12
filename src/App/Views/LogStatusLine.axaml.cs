using Avalonia;
using Avalonia.Controls;

namespace Runwind.App.Views;

public partial class LogStatusLine : UserControl
{
    /// <summary>
    /// Under a field a refusal is one red line alone; on a Library row it has the red mark in front,
    /// which is the default.
    /// </summary>
    public static readonly StyledProperty<bool> MarksFailureProperty =
        AvaloniaProperty.Register<LogStatusLine, bool>(nameof(MarksFailure), defaultValue: true);

    public LogStatusLine()
    {
        InitializeComponent();
    }

    public bool MarksFailure
    {
        get => GetValue(MarksFailureProperty);
        set => SetValue(MarksFailureProperty, value);
    }
}
