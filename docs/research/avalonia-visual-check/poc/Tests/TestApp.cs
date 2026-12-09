using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using VerifyTests;

[assembly: AvaloniaTestApplication(typeof(VisualCheck.Tests.TestApp))]

namespace VisualCheck.Tests;

public static class TestApp
{
    // Same App (theme, styles) as production; only the platform differs.
    public static AppBuilder BuildAvaloniaApp() => VisualCheck.Program.BuildHeadless();

    [ModuleInitializer]
    public static void Init()
    {
        VerifyImageMagick.RegisterComparers(threshold: 0.02);   // tolerate tiny AA/font differences
        VerifyAvalonia.Initialize();
    }
}
