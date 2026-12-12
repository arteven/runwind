using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;

namespace Runwind.ViewModels.Tests;

/// <summary>
/// The Library screen's ViewModel over the real Core, with the in-memory Run origin and Library
/// store. Time is a fake clock in UTC, so dates never depend on the machine.
/// </summary>
internal sealed class Harness
{
    public Harness(WarcraftLogsSession session)
    {
        Session = session;
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        Origin = new InMemoryRunOriginSource();
        Store = new InMemoryLibraryStore();
        OpenLogger = new FakeLogger<OpenRunWorkflow>();
        Library = Build();
    }

    public WarcraftLogsSession Session { get; }

    public FakeTimeProvider Time { get; }

    public InMemoryRunOriginSource Origin { get; }

    public InMemoryLibraryStore Store { get; }

    public FakeLogger<OpenRunWorkflow> OpenLogger { get; }

    public LibraryViewModel Library { get; private set; }

    /// <summary>A new Library screen over the same store, as after a restart.</summary>
    public LibraryViewModel Restart() => Library = Build();

    private LibraryViewModel Build()
    {
        var library = new RunLibrary(Store, NullLogger<RunLibrary>.Instance);
        var workflow = new OpenRunWorkflow(new RunOriginRegistry([Origin]), library, Time, OpenLogger);
        return new LibraryViewModel(Session, library, workflow, Time);
    }

    /// <summary>Makes Raider.IO know a Run.</summary>
    public void Know(RaiderIoRunJson run) => Origin.Add(run.Origin, run.ToBytes());
}
