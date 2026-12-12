using Avalonia;
using Avalonia.Controls;
using Serilog;

namespace Runwind.App.Controls;

/// <summary>A teal text link that opens <see cref="Url"/> in the user's browser.</summary>
public sealed class ExternalLink : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    public static readonly StyledProperty<string?> UrlProperty = AvaloniaProperty.Register<ExternalLink, string?>(nameof(Url));

    public string? Url
    {
        get => GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    public ExternalLink()
    {
        Classes.Add("link");
    }

    // An event handler, so async void is allowed. When the browser can't be opened the link says so in its tooltip and shows the address to copy.
    protected override async void OnClick()
    {
        base.OnClick();
        if (Url is null || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        var url = Url;
        try
        {
            if (!await top.Launcher.LaunchUriAsync(new Uri(url)))
            {
                Log.ForContext<ExternalLink>().Warning("The system would not open a browser for {Url}", url);
                ShowNotOpened(url);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.ForContext<ExternalLink>().Warning(ex, "Opening the browser for {Url} failed", url);
            ShowNotOpened(url);
        }
    }

    private void ShowNotOpened(string url)
    {
        ToolTip.SetTip(this, $"Couldn't open the browser. Address: {url}");
        ToolTip.SetIsOpen(this, true);
    }
}
