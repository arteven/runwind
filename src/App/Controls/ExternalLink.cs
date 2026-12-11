using Avalonia.Controls;

namespace Runwind.App.Controls;

/// <summary>A teal text link that opens <see cref="Url"/> in the user's browser.</summary>
public sealed class ExternalLink : Button
{
    protected override Type StyleKeyOverride => typeof(Button);

    public string? Url { get; set; }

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

        try
        {
            await top.Launcher.LaunchUriAsync(new Uri(Url));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ToolTip.SetTip(this, $"Couldn't open the browser. Address: {Url}");
        }
    }
}
