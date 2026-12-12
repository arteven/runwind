using Avalonia;
using Avalonia.Headless;
using Runwind.App.Snapshots;

namespace Runwind.App.Tests;

/// <summary>
/// The headless Avalonia app the UI tests run in: the same one <c>--snapshot</c> renders with, on one
/// UI thread for the whole test run. Avalonia.Headless.XUnit is not used: its 12.x build is
/// compiled against xunit.v3 3.x and fails to discover tests under the 4.x this repo uses.
/// </summary>
public static class TestApp
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(TestApp)));

    // Found by name by HeadlessUnitTestSession.
    public static AppBuilder BuildAvaloniaApp() => SnapshotRenderer.BuildAvaloniaApp();

    /// <summary>Runs <paramref name="work"/> on the Avalonia UI thread.</summary>
    public static Task<T> OnUiThread<T>(Func<Task<T>> work) => Session.Value.Dispatch(work, CancellationToken.None);
}
