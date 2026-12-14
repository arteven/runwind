using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Tools;
using Runwind.Playback.Mpv;
using Shouldly;

namespace Runwind.Playback.Tests.Footage;

// Looking for libmpv: by loading it for a moment and asking its client API version.
public class MpvToolProbeTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MpvToolProbe Probe(MpvPlayerOptions? options = null, FakeLogger<MpvToolProbe>? logger = null) =>
        new(options ?? new MpvPlayerOptions(), logger ?? new FakeLogger<MpvToolProbe>());

    [Fact]
    public async Task A_path_with_no_libmpv_is_missing_and_no_other_copy_is_tried()
    {
        var state = await Probe().ProbeAsync("/no/such/place/libmpv.so.2", Cancel);

        state.ShouldBe(new ToolState.Missing("libmpv was not found at /no/such/place/libmpv.so.2."));
    }

    [Fact]
    public async Task A_file_that_is_not_libmpv_is_not_found_as_libmpv()
    {
        using var folder = new TempFolder();
        var file = Path.Combine(folder.Path, "libmpv.so.2");
        await File.WriteAllTextAsync(file, "not a library", Cancel);

        var state = await Probe().ProbeAsync(file, Cancel);

        state.ShouldBeOfType<ToolState.Missing>();
    }

    [Fact]
    public async Task Pinned_to_a_place_with_nothing_it_names_what_it_tried()
    {
        var options = new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false);
        var logger = new FakeLogger<MpvToolProbe>();

        var state = await Probe(options, logger).ProbeAsync(null, Cancel);

        state.ShouldBe(new ToolState.Missing("libmpv was not found at /no/such/place/libmpv.so.2."));
        logger.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("libmpv was not found"));
    }

    [Fact]
    [Native]
    public async Task The_usual_name_finds_libmpv_with_its_client_API_version_and_loads_nothing_for_good()
    {
        var state = await Probe().ProbeAsync(null, Cancel);

        var found = state.ShouldBeOfType<ToolState.Found>();
        found.Version.ShouldStartWith("2.");
        found.AfterRestart.ShouldBeFalse();
    }

    // Loading a library takes long enough to be felt, and the probe is asked from the UI thread.
    [Fact]
    public async Task The_library_is_looked_at_off_the_callers_thread()
    {
        var logger = new ThreadOfLastLog();
        var probe = new MpvToolProbe(new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false), logger);
        Task<ToolState>? probing = null;
        var caller = new Thread(() => probing = probe.ProbeAsync(null, Cancel));

        caller.Start();
        caller.Join();
        await probing!;

        logger.Thread.ShouldNotBeNull().ShouldNotBe(caller.ManagedThreadId);
    }

    [Fact]
    public async Task A_cancelled_look_loads_nothing()
    {
        var logger = new FakeLogger<MpvToolProbe>();

        await Should.ThrowAsync<OperationCanceledException>(() => Probe(logger: logger).ProbeAsync(null, new CancellationToken(canceled: true)));

        logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    private sealed class ThreadOfLastLog : ILogger<MpvToolProbe>
    {
        public int? Thread { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Thread = Environment.CurrentManagedThreadId;
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "runwind-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
