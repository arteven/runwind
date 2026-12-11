using Avalonia;
using Avalonia.Controls;

namespace Runwind.App.Views;

/// <summary>The Warcraft Logs client id and secret form, shared by the first-run Library and Settings.</summary>
public partial class ClientFormView : UserControl
{
    public static readonly StyledProperty<string> ButtonTextProperty =
        AvaloniaProperty.Register<ClientFormView, string>(nameof(ButtonText), "Connect");

    public static readonly StyledProperty<string> ClientIdHintProperty =
        AvaloniaProperty.Register<ClientFormView, string>(nameof(ClientIdHint), "9d1c0f2a-…");

    public ClientFormView() => InitializeComponent();

    public string ButtonText
    {
        get => GetValue(ButtonTextProperty);
        set => SetValue(ButtonTextProperty, value);
    }

    public string ClientIdHint
    {
        get => GetValue(ClientIdHintProperty);
        set => SetValue(ClientIdHintProperty, value);
    }
}
