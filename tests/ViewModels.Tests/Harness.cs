using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.CombatLog;
using Runwind.Core.Footage;
using Runwind.Core.GameData;
using Runwind.Core.GameData.BossMods;
using Runwind.Core.GameData.Db2;
using Runwind.Core.GameData.Mdt;
using Runwind.Core.GameData.OmniCd;
using Runwind.Core.Library;
using Runwind.Core.Locations;
using Runwind.Core.Logs;
using Runwind.Core.Recording;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Playback.Clock;
using Runwind.Testing;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Runwind.ViewModels.Tools;

namespace Runwind.ViewModels.Tests;

/// <summary>
/// The Library screen's ViewModel over the real Core, with the in-memory Run origin and Library
/// store. Time is a fake clock in UTC, so dates never depend on the machine.
/// </summary>
internal sealed class Harness
{
    /// <param name="parser">The Log parser the Replay uses. The real Warcraft Logs one when none.</param>
    /// <param name="clocks">The playhead clock adapter the Replay uses. The internal clock on the fake time when none.</param>
    /// <param name="gameData">Whether there is a game-data source at all: without one there is never a catalog.</param>
    public Harness(WarcraftLogsSession session, ILogParser? parser = null, IPlayheadClockFactory? clocks = null, bool gameData = false)
    {
        _hasGameData = gameData;
        GameDataSource = new InMemoryGameDataSource();
        OmniCdSource = new InMemoryGameDataSource(GameDataSourceId.OmniCd) { Files = FixtureGameData.OmniCd() };
        BossModsSource = new InMemoryGameDataSource(GameDataSourceId.BossMods) { Files = SampleBossMods.Files() };
        MdtSource = new InMemoryGameDataSource(GameDataSourceId.Mdt) { Files = SampleMdt.Files() };
        GameDataStore = new InMemoryGameDataStore();
        GameDataLogger = new FakeLogger<GameDataSession>();
        IconSource = new InMemoryIconSource();
        IconLogger = new FakeLogger<SpellIcons>();
        Session = session;
        _parser = parser ?? new WarcraftLogsLogParser();
        _clocks = clocks;
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        Budget = new WarcraftLogsBudget(Time, NullLogger<WarcraftLogsBudget>.Instance);
        Origin = new InMemoryRunOriginSource();
        Store = new InMemoryLibraryStore();
        LogSource = new InMemoryWarcraftLogsLogSource();
        ViewSettingsStore = new InMemoryViewSettingsStore();
        DangerRule = new InMemoryDangerRule();
        Player = new ScriptedFootagePlayer();
        Resolver = new ScriptedFootageResolver();
        FootageLogger = new FakeLogger<OpenFootageWorkflow>();
        CheckLogger = new FakeLogger<CheckFootageWorkflow>();
        AttachLogger = new FakeLogger<AttachLogWorkflow>();
        OpenLogger = new FakeLogger<OpenRunWorkflow>();
        ReplayLogger = new FakeLogger<ReplayViewModel>();
        LibraryLogger = new FakeLogger<RunLibrary>();
        RefreshLogger = new FakeLogger<RefreshRunWorkflow>();
        Library = Build();
    }

    private readonly ILogParser _parser;
    private readonly bool _hasGameData;
    private readonly IPlayheadClockFactory? _clocks;

    public WarcraftLogsSession Session { get; }

    public InMemoryGameDataSource GameDataSource { get; }

    /// <summary>The tools, all installed until a test says otherwise. They outlive a <see cref="Restart"/>.</summary>
    public InMemoryToolProbe YtDlp { get; } = new(Tool.YtDlp);

    public InMemoryToolProbe Deno { get; } = new(Tool.Deno);

    public InMemoryToolProbe Libmpv { get; } = new(Tool.Libmpv);

    public InMemoryToolProbe GpuScreenRecorder { get; } = new(Tool.GpuScreenRecorder);

    public InMemoryToolProbe Ffmpeg { get; } = new(Tool.Ffmpeg);

    /// <summary>The tools the running app goes by. A new one after a <see cref="Restart"/>.</summary>
    public ToolsSession ToolSession { get; private set; } = null!;

    public ToolsViewModel ToolsView { get; private set; } = null!;

    /// <summary>The Recorder group of the status popover, over <see cref="RecorderSource"/> and <see cref="WowLogs"/>.</summary>
    public RecorderGroupViewModel RecorderView { get; private set; } = null!;

    /// <summary>What shows while a key records, over <see cref="RecorderSource"/> and the fake clock.</summary>
    public RecordingNowViewModel RecordingNow { get; private set; } = null!;

    public InMemoryRecorderStatusSource RecorderSource { get; } = new();

    public InMemoryWowLogsLocator WowLogs { get; } = new();

    /// <summary>The capture engine the Screen capture row follows, and what its buttons ask.</summary>
    public ScriptedCaptureEngine Capture { get; private set; } = null!;

    public InMemoryCaptureControl CaptureControl { get; } = new();

    /// <summary>The Runwind addon in a made-up game folder, and the game's process.</summary>
    public InMemoryRunwindAddon Addon { get; } = new();

    public InMemoryWowProcess Game { get; } = new();

    /// <summary>The addon as the running app sees it, over <see cref="Addon"/> and <see cref="Game"/>.</summary>
    public RunwindAddonSession AddonSession { get; private set; } = null!;

    /// <summary>The recorder settings as last written to their store; null before any write.</summary>
    public RecorderSettings? RecorderStatusSaved() => RecorderSettingsStore.Writes.LastOrDefault();

    /// <summary>The availability checks the running app goes by.</summary>
    public FootageStatuses Footage { get; private set; } = null!;

    /// <summary>The file dialog, which shows nothing.</summary>
    public InMemoryFilePicker Files { get; } = new();

    /// <summary>The OmniCD spell list, which serves the committed excerpt until a test says otherwise.</summary>
    public InMemoryGameDataSource OmniCdSource { get; }

    /// <summary>The BigWigs and LittleWigs modules, which warn of nothing until a test says so.</summary>
    public InMemoryGameDataSource BossModsSource { get; }

    public InMemoryGameDataSource MdtSource { get; }

    /// <summary>The game-data cache, which outlives a <see cref="Restart"/>.</summary>
    public InMemoryGameDataStore GameDataStore { get; }

    public FakeLogger<GameDataSession> GameDataLogger { get; }

    /// <summary>The icon host, which has every icon until a test says otherwise.</summary>
    public InMemoryIconSource IconSource { get; }

    public FakeLogger<SpellIcons> IconLogger { get; }

    /// <summary>The icons the running app goes by. A new one after a <see cref="Restart"/>.</summary>
    public SpellIcons SpellIcons { get; private set; } = null!;

    /// <summary>The game data the running app goes by. A new one after a <see cref="Restart"/>.</summary>
    public GameDataSession GameData { get; private set; } = null!;

    public GameDataViewModel GameDataView { get; private set; } = null!;

    public FakeTimeProvider Time { get; }

    public WarcraftLogsBudget Budget { get; }

    public InMemoryRunOriginSource Origin { get; }

    public InMemoryLibraryStore Store { get; }

    public InMemoryWarcraftLogsLogSource LogSource { get; }

    /// <summary>A danger rule beside the Log's own promotion, flagging nothing until a test says so.</summary>
    public InMemoryDangerRule DangerRule { get; }

    /// <summary>The video player the Replay drives: the real Footage clock runs over it.</summary>
    public ScriptedFootagePlayer Player { get; }

    public ScriptedFootageResolver Resolver { get; }

    public FakeLogger<OpenFootageWorkflow> FootageLogger { get; }

    public FakeLogger<CheckFootageWorkflow> CheckLogger { get; }

    /// <summary>The view settings file, which outlives a <see cref="Restart"/>.</summary>
    public InMemoryViewSettingsStore ViewSettingsStore { get; }

    /// <summary>The settings the running app goes by. A new one after a <see cref="Restart"/>.</summary>
    public ViewSettingsSession ViewSettings { get; private set; } = null!;

    public FakeLogger<OpenRunWorkflow> OpenLogger { get; }

    public FakeLogger<ReplayViewModel> ReplayLogger { get; }

    public FakeLogger<RunLibrary> LibraryLogger { get; }

    public FakeLogger<RefreshRunWorkflow> RefreshLogger { get; }

    /// <summary>The Library the running app goes by. A new one after a <see cref="Restart"/>.</summary>
    public RunLibrary RunLibrary { get; private set; } = null!;

    /// <summary>Where the app's files are, under a home folder that needn't exist.</summary>
    public AppLocations Locations { get; } = AppLocations.Resolve(isWindows: false, _ => null, Path.Combine(Path.DirectorySeparatorChar.ToString(), "home", "nobody"));

    /// <summary>The desktop's file manager, which opens nothing.</summary>
    public InMemoryFolderOpener Folders { get; } = new();

    /// <summary>The Settings page over the settings the running app goes by.</summary>
    public SettingsViewModel NewSettings(WarcraftLogsSession session) => new(session, ViewSettings, GameDataView, ToolsView, Recording, new VideoAudioSettingsViewModel(RecorderSettings, ToolSession), Locations, Folders);

    /// <summary>Where the recorder settings are kept.</summary>
    public InMemoryRecorderSettingsStore RecorderSettingsStore { get; } = new();

    /// <summary>The recordings folder, in memory.</summary>
    public InMemoryRecordingsFolder RecordingsFolder { get; } = new();

    /// <summary>The desktop's folder dialog, which shows nothing.</summary>
    public InMemoryFolderPicker FolderPicker { get; } = new();

    /// <summary>The recorder settings the running app goes by. New ones after a <see cref="Restart"/>.</summary>
    public RecorderSettingsSession RecorderSettings { get; private set; } = null!;

    /// <summary>Your characters, over the Library and the recorder settings the running app goes by.</summary>
    public YourCharacters YourCharacters { get; private set; } = null!;

    /// <summary>The Auto-record switch and the Recording settings.</summary>
    public RecordingSettingsViewModel Recording { get; private set; } = null!;

    public FakeLogger<AttachLogWorkflow> AttachLogger { get; }

    public LibraryViewModel Library { get; private set; }

    /// <summary>Makes Replay screens over the same store, with the real Log parser.</summary>
    public ReplayViewModelFactory Replays { get; private set; } = null!;

    /// <summary>A new Library screen over the same store, as after a restart.</summary>
    public LibraryViewModel Restart() => Library = Build();

    private LibraryViewModel Build()
    {
        var library = RunLibrary = new RunLibrary(Store, LibraryLogger);
        var workflow = new OpenRunWorkflow(new RunOriginRegistry([Origin]), new RunFactsReaderRegistry([new RaiderIoRunFactsReader(), new RecordedRunFactsReader()]), library, Time, OpenLogger);
        var logs = new LogRegistry([new PastedLinkLogFinder()], [LogSource], Budget, Time, NullLoggerFactory.Instance);
        var origins = new RunOriginRegistry([Origin]);
        var load = new LoadReplayWorkflow(Store, new RunFactsReaderRegistry([new RaiderIoRunFactsReader(), new RecordedRunFactsReader()]), new LogParserRegistry([_parser, new LocalLogSliceParser()]), [new LogPromotionRule(), new BossModDangerRule(), new EncounterJournalDangerRule(), new BossTimelineDangerRule(), new MdtDangerRule(), DangerRule], Time, NullLogger<LoadReplayWorkflow>.Instance);
        var attach = new AttachLogWorkflow(library, logs, load, AttachLogger);
        ViewSettings = new ViewSettingsSession(ViewSettingsStore, NullLogger<ViewSettingsSession>.Instance);
        RecorderSettings = new RecorderSettingsSession(RecorderSettingsStore, Locations, NullLogger<RecorderSettingsSession>.Instance);
        YourCharacters = new YourCharacters(library, RecorderSettings);
        Recording = new RecordingSettingsViewModel(RecorderSettings, RecordingsFolder, Folders, FolderPicker, Locations, YourCharacters, RecorderSource);
        ToolSession = new ToolsSession([YtDlp, Deno, Libmpv, GpuScreenRecorder, Ffmpeg], ViewSettings, NullLogger<ToolsSession>.Instance);
        ToolsView = new ToolsViewModel(ToolSession, Locations, Files);
        AddonSession = new RunwindAddonSession(RecorderSettings, Addon, Game, RecorderSource, NullLogger<RunwindAddonSession>.Instance);
        RecordingNow = new RecordingNowViewModel(RecorderSource, Time);
        Capture = new ScriptedCaptureEngine(Time);
        RecorderView = new RecorderGroupViewModel(RecorderSettings, RecorderSource, Capture, CaptureControl, ToolSession, FolderPicker, WowLogs, new CombatLoggingViewModel(AddonSession, RecorderSource), ToolsView, Recording, RecordingNow, NullLogger<RecorderGroupViewModel>.Instance);
        GameData = new GameDataSession(
            _hasGameData ? [GameDataSource, OmniCdSource, BossModsSource, MdtSource] : [],
            new GameDataReaderRegistry([
                new Db2GameDataReader(Db2Expectations.None),
                new OmniCdGameDataReader(OmniCdExpectations.None),
                // A download must declare a module to be believed, so that a test can make one fail its check.
                new BossModGameDataReader(new BossModExpectations(1, 0, 0), NullLogger<BossModGameDataReader>.Instance),
                // Den of Nalorakk is the one current dungeon, so that a test can leave it out and fail the check.
                new MdtGameDataReader(new MdtExpectations([SampleMdt.DenOfNalorakk], 0), NullLogger<MdtGameDataReader>.Instance),
            ]),
            GameDataStore,
            Time,
            GameDataLogger);
        SpellIcons = new SpellIcons(IconSource, GameDataStore, IconLogger);
        GameDataView = new GameDataViewModel(GameData, SpellIcons, Time);
        var resolvers = new FootageResolverRegistry([Resolver], ToolSession);
        var footage = new OpenFootageWorkflow(resolvers, ToolSession, Player, FootageLogger);
        var footageStatuses = Footage = new FootageStatuses(new CheckFootageWorkflow(resolvers, ToolSession, library, Time, CheckLogger), ToolSession);
        var playheads = new PlayheadClockRegistry([_clocks ?? new InternalPlayheadClockFactory(Time), new FootagePlayheadClockFactory(Player, Time, NullLoggerFactory.Instance)]);
        var logStatuses = new LogStatuses(Time);
        var logActions = new LogActions(logStatuses, attach, new RedownloadLogWorkflow(attach, NullLogger<RedownloadLogWorkflow>.Instance), NullLogger<LogActions>.Instance);
        var refreshStatuses = new RefreshStatuses(Time);
        var refreshActions = new RefreshActions(refreshStatuses, new RefreshRunWorkflow(origins, new RunFactsReaderRegistry([new RaiderIoRunFactsReader(), new RecordedRunFactsReader()]), library, Store, load, Time, RefreshLogger), footageStatuses, NullLogger<RefreshActions>.Instance);
        Replays = new ReplayViewModelFactory(load, footage, footageStatuses, logActions, library, logStatuses, refreshActions, refreshStatuses, Session, playheads, ViewSettings, GameData, SpellIcons, Time, ReplayLogger);
        return new LibraryViewModel(Session, library, new OpenRunWithLogWorkflow(workflow, attach), logStatuses, logActions, footageStatuses, refreshStatuses, refreshActions, YourCharacters, Recording, RecordingNow, Time, NullLogger<LibraryViewModel>.Instance);
    }

    /// <summary>Makes Warcraft Logs know Run A's report, and returns the link to it, the Log of <paramref name="run"/>.</summary>
    public string KnowLogOf(RaiderIoRunJson run, bool playerNames = true)
    {
        LogSource.Add(SampleLogs.RunA(run.Dungeon, run.Level, (long)run.ClearTime.TotalMilliseconds, playerNames));
        return $"https://www.warcraftlogs.com/reports/{SampleLogs.RunACode}#fight={SampleLogs.RunAFight}";
    }

    /// <summary>Makes Raider.IO know a Run.</summary>
    public void Know(RaiderIoRunJson run) => Origin.Add(run.Origin, run.ToBytes());
}
