using Serilog;
using Serilog.Filters;
using Serilog.Events;

namespace Runwind.App.Logging;

/// <summary>Serilog, which is configured here and nowhere else.</summary>
public static class LoggingSetup
{
    public const string LevelVariable = "RUNWIND_LOG_LEVEL";

    private const int DaysKept = 14;

    /// <summary>The namespace the Recorder's loggers are named by.</summary>
    public const string RecorderSource = "Runwind.Recorder";

    /// <summary>
    /// The minimum level: <c>RUNWIND_LOG_LEVEL</c> wins over the view settings value, and
    /// anything missing or unrecognised falls back to Information.
    /// </summary>
    public static LogEventLevel ResolveLevel(string? fromEnvironment, string? fromSettings)
    {
        foreach (var name in new[] { fromEnvironment, fromSettings })
        {
            if (Enum.TryParse<LogEventLevel>(name?.Trim(), ignoreCase: true, out var level) && Enum.IsDefined(level))
            {
                return level;
            }
        }

        return LogEventLevel.Information;
    }

    /// <summary>A daily rolling file in <paramref name="logDirectory"/> kept 14 days, the Recorder's lines also in a file of their own, plus the console in debug builds.</summary>
    public static Serilog.ILogger CreateLogger(string logDirectory, LogEventLevel level)
    {
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Is(level)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(logDirectory, "runwind-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: DaysKept,
                shared: false)
            // The Recorder's own log, as well: what it saw in the combat log and what it did, for reading on its own.
            .WriteTo.Logger(recorder => recorder
                .Filter.ByIncludingOnly(Matching.FromSource(RecorderSource))
                .WriteTo.File(
                    Path.Combine(logDirectory, "recorder-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: DaysKept,
                    shared: false));
#if DEBUG
        configuration.WriteTo.Console();
#endif
        return configuration.CreateLogger();
    }

    /// <summary>
    /// Logs every exception nothing else handled, on any thread or in a task nobody awaited.
    /// They are logged and left to the runtime's default.
    /// </summary>
    public static void LogUnhandledExceptions(Serilog.ILogger logger)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            logger.Fatal(args.ExceptionObject as Exception, "Unhandled exception (terminating: {IsTerminating})", args.IsTerminating);
            if (args.IsTerminating)
            {
                (logger as IDisposable)?.Dispose();
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
            logger.Error(args.Exception, "Unobserved task exception");
    }

    /// <summary>Logs every exception nothing handled on the UI thread. Call once Avalonia is up.</summary>
    public static void LogUnhandledUiExceptions(Serilog.ILogger logger) =>
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, args) =>
            logger.Fatal(args.Exception, "Unhandled exception on the UI thread");
}
