namespace Runwind.ViewModels;

/// <summary>Facts about the running app that the shell shows.</summary>
/// <param name="Version">The app version, as shown at the right of the status bar.</param>
public sealed record AppInfo(string Version);
