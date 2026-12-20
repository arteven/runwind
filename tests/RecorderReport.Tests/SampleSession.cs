namespace Runwind.RecorderReport.Tests;

/// <summary>The committed sample session (<c>tests/fixtures/recorder-report</c>): two keys, their diagnostic log, their Runs and a 2 s clip.</summary>
internal static class SampleSession
{
    public static string Root => Path.Combine(AppContext.BaseDirectory, "fixtures", "recorder-report");

    public static string Log => Path.Combine(Root, "recorder-20261220.log");

    public static string Library => Path.Combine(Root, "library");

    /// <summary>Where the Runs' Footage file is: the committed clips.</summary>
    public static string Recordings => Path.Combine(AppContext.BaseDirectory, "fixtures", "footage");

    /// <summary>A new empty folder outside any git repository.</summary>
    public static string TempFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "runwind-report-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
