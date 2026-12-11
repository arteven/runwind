using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

    // An event handler, so async void is allowed. Failing to open a browser is logged and ignored.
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
        catch (Exception ex)
        {
            var logger = (Avalonia.Application.Current as App)?.Services.GetService<ILogger<ExternalLink>>();
            logger?.LogWarning(ex, "Could not open {Host} in the browser", new Uri(Url).Host);
        }
    }
}
