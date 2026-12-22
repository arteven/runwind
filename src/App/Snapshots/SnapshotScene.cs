using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Playback;
using Runwind.Testing;
using Runwind.ViewModels;

namespace Runwind.App.Snapshots;

/// <summary>
/// One design-data scene: the real ViewModels and window over the in-memory adapters, with no
/// network and no files. Each scene has its own container, so states never leak into one another.
/// </summary>
public sealed class SnapshotScene : IDisposable
{
    /// <summary>A client the in-memory Warcraft Logs accepts, for states that start connected.</summary>
    public static readonly WarcraftLogsCredentials ValidClient = new("9d2e41c7-5b1a-4f3e-8a60-c7d2f1e0b3a4", "design-data-secret");

    /// <summary>A client the in-memory Warcraft Logs refuses.</summary>
    public static readonly WarcraftLogsCredentials RejectedClient = new("3f8a6b20-91c4-4d7e-b5a2-0e6c4d8f1a79", "wrong-secret");

    /// <summary>The first design Run's Twitch Footage: the healer's, a damage dealer's, and one more to fail with.</summary>
    public const string HealerVideo = "2000000010";

    public const string DpsVideo = "2000000011";

    public const string RemovedVideo = "2000000012";

    /// <summary>The first design Run's YouTube Footage, the tank's, which has no Sync yet.</summary>
    public const string YouTubeVideo = "abcDEF12345";

    /// <summary>The Runs the design boards show in the Library, as Raider.IO would describe them.</summary>
    public static readonly IReadOnlyList<RaiderIoRunJson> DesignRuns =
    [
        new()
        {
            Season = "season-design-1", Id = 1001, Dungeon = "Den of Nalorakk", Level = 24, Region = "US",
            CompletedAt = new DateTimeOffset(2026, 12, 5, 20, 30, 0, TimeSpan.Zero),
            ClearTime = new TimeSpan(0, 28, 27), Timer = new TimeSpan(0, 33, 0), Chests = 1,
            Roster =
            [
                new("Tank1", "tank", "Protection", "Paladin"),
                new("Healer1", "healer", "Restoration", "Shaman"),
                new("Dps1", "dps", "Havoc", "Demon Hunter"),
                new("Dps2", "dps", "Frost", "Mage"),
                new("Dps3", "dps", "Marksmanship", "Hunter"),
            ],
            Videos =
            [
                new("twitch", HealerVideo, "Healer1", 95), new("youtube", YouTubeVideo, "Tank1"),
                new("twitch", DpsVideo, "Dps1", 40), new("twitch", RemovedVideo, "Dps2", 50),
            ],
        },
        new()
        {
            Season = "season-design-1", Id = 1002, Dungeon = "Blinding Vale", Level = 18, Region = "EU",
            CompletedAt = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero),
            ClearTime = new TimeSpan(0, 36, 2), Timer = new TimeSpan(0, 33, 0), Chests = 0,
            Roster =
            [
                new("Tank1", "tank", "Blood", "Death Knight"),
                new("Healer1", "healer", "Mistweaver", "Monk"),
                new("Dps1", "dps", "Fury", "Warrior"),
                new("Dps2", "dps", "Arcane", "Mage"),
                new("Dps3", "dps", "Affliction", "Warlock"),
            ],
        },
        new()
        {
            Season = "season-design-1", Id = 1003, Dungeon = "Cinderbrew Meadery", Level = 20, Region = "US",
            CompletedAt = new DateTimeOffset(2026, 11, 28, 2, 15, 0, TimeSpan.Zero),
            ClearTime = new TimeSpan(0, 24, 41), Timer = new TimeSpan(0, 30, 0), Chests = 2,
            Roster =
            [
                new("Tank1", "tank", "Guardian", "Druid"),
                new("Healer1", "healer", "Discipline", "Priest"),
                new("Dps1", "dps", "Outlaw", "Rogue"),
                new("Dps2", "dps", "Devastation", "Evoker"),
                new("Dps3", "dps", "Retribution", "Paladin"),
            ],
            Videos = [new("youtube", "ghiJKL67890", "Healer1")],
        },
    ];

    /// <summary>The build of the design game data.</summary>
    public const string GameDataVersion = "12.1.7.71423";

    /// <summary>The version of OmniCD's list the design states have.</summary>
    public const string OmniCdVersion = "2.8.35.1";

    /// <summary>The versions of BigWigs and LittleWigs the design states have.</summary>
    public const string BossModsVersion = "v430.1 / v12.1.31";

    /// <summary>The version of Mythic Dungeon Tools the design states have.</summary>
    public const string MdtVersion = "6.3.35";

    /// <summary>The report the design Runs' Log links name: its fight is the first design Run.</summary>
    public const string DesignReportCode = SampleLogs.RunACode;

    /// <summary>A report whose fight is a different key from the design Runs, for the mismatch state.</summary>
    public const string OtherKeyReportCode = "DesignOtherKey001";

    /// <summary>The link to <see cref="DesignReportCode"/>.</summary>
    public static readonly string DesignLogLink = $"https://www.warcraftlogs.com/reports/{DesignReportCode}#fight=7";

    // A made-up user's folders, so Settings → Storage reads the same on every machine.
    private static readonly AppLocations DesignLocations = AppLocations.Resolve(isWindows: false, _ => null, "/home/you");

    private readonly ServiceProvider _services;

    private SnapshotScene()
    {
        Auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        Credentials = new InMemoryCredentialsStore();
        RunOrigin = new InMemoryRunOriginSource();
        LibraryStore = new InMemoryLibraryStore();
        LogSource = new InMemoryWarcraftLogsLogSource();
        ViewSettingsStore = new InMemoryViewSettingsStore();
        Folders = new InMemoryFolderOpener();
        Files = new InMemoryFilePicker();
        RecorderSettingsStore = new InMemoryRecorderSettingsStore();
        RecordingsFolder = new InMemoryRecordingsFolder();
        RecorderStatus = new InMemoryRecorderStatusSource();
        Capture = new ScriptedCaptureEngine(TimeProvider.System);
        CaptureControl = new InMemoryCaptureControl();
        WowLogs = new InMemoryWowLogsLocator();
        // Installed and current with no other addon, so that the recorder states are calm unless one says otherwise.
        Addon = new InMemoryRunwindAddon { State = new AddonState(AddonInstall.Current, []) };
        Game = new InMemoryWowProcess();
        FolderPicker = new InMemoryFolderPicker();
        YtDlp = new InMemoryToolProbe(Tool.YtDlp);
        Deno = new InMemoryToolProbe(Tool.Deno);
        Libmpv = new InMemoryToolProbe(Tool.Libmpv);
        GpuScreenRecorder = new InMemoryToolProbe(Tool.GpuScreenRecorder);
        Ffmpeg = new InMemoryToolProbe(Tool.Ffmpeg);
        GameDataSource = new InMemoryGameDataSource();
        OmniCdSource = new InMemoryGameDataSource(GameDataSourceId.OmniCd) { Files = FixtureGameData.EmptyOmniCd };
        BossModsSource = new InMemoryGameDataSource(GameDataSourceId.BossMods) { Files = SampleBossMods.Files() };
        MdtSource = new InMemoryGameDataSource(GameDataSourceId.Mdt) { Files = SampleMdt.Files() };
        // Every icon is in at once, unless a state says otherwise.
        IconSource = new InMemoryIconSource { Body = SampleIcons.Jpeg };
        GameDataStore = new InMemoryGameDataStore();
        // Nothing to download and nothing to say of any spell, so a state looks as with the Log alone and the status
        // icon is calm: a state about game data says which it has.
        HaveGameData(SampleGameData.Empty(), bossMods: SampleBossMods.Files());
        Player = new ScriptedFootagePlayer();
        // Most Replay states are the boards' timeline alone: a state with video calls EnableFootage.
        Resolver = new ScriptedFootageResolver { HandlesTwitch = false, HandlesYouTube = false };
        LogSource.Add(SampleLogs.RunA(DesignRuns[0].Dungeon, DesignRuns[0].Level, (long)DesignRuns[0].ClearTime.TotalMilliseconds));
        foreach (var run in DesignRuns)
        {
            RunOrigin.Add(run.Origin, run.ToBytes());
        }

        // The same registrations as Program, with the in-memory adapters standing in for the real ones.
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Serilog.Core.Logger.None)
            .AddSingleton<IWarcraftLogsAuthSource>(Auth)
            .AddSingleton<ICredentialsStore>(Credentials)
            .AddSingleton<IRunOriginSource>(RunOrigin)
            .AddSingleton<ILibraryStore>(LibraryStore)
            .AddSingleton<IWarcraftLogsLogSource>(LogSource)
            .AddSingleton<IViewSettingsStore>(ViewSettingsStore)
            .AddSingleton<IGameDataSource>(GameDataSource)
            .AddSingleton<IGameDataSource>(OmniCdSource)
            .AddSingleton<IGameDataSource>(BossModsSource)
            .AddSingleton<IGameDataSource>(MdtSource)
            .AddSingleton<IIconSource>(IconSource)
            .AddSingleton<IGameDataStore>(GameDataStore)
            .AddSingleton(Db2Expectations.None)
            .AddSingleton(OmniCdExpectations.None)
            // Only the debuffs are asked for, so that a state can show a copy that fails its check for having none.
            .AddSingleton(new BossModExpectations(0, 0, 1))
            .AddSingleton(MdtExpectations.None)
            .AddSingleton<TimeProvider>(new DesignTimeProvider())
            .AddSingleton(new AppInfo(DesignVersion))
            .AddSingleton(DesignLocations)
            .AddSingleton<IFolderOpener>(Folders)
            // The player and resolver stand in for the mpv and yt-dlp ones: the later registration wins.
            .AddRunwindPlayback()
            // No probe looks at the machine: the later registration of a tool wins.
            .AddSingleton<IToolProbe>(YtDlp)
            .AddSingleton<IToolProbe>(Deno)
            .AddSingleton<IToolProbe>(Libmpv)
            .AddSingleton<IToolProbe>(GpuScreenRecorder)
            .AddSingleton<IToolProbe>(Ffmpeg)
            .AddSingleton<IFilePicker>(Files)
            .AddSingleton<IFolderPicker>(FolderPicker)
            .AddSingleton<IRecorderSettingsStore>(RecorderSettingsStore)
            .AddSingleton<IRecordingsFolder>(RecordingsFolder)
            .AddSingleton<IRecorderStatusSource>(RecorderStatus)
            .AddSingleton<ICaptureEngine>(Capture)
            .AddSingleton<ICaptureControl>(CaptureControl)
            .AddSingleton<IWowLogsLocator>(WowLogs)
            .AddSingleton<IRunwindAddon>(Addon)
            .AddSingleton<IWowProcess>(Game)
            .AddSingleton<IFootagePlayer>(Player)
            .AddSingleton<IFootageResolver>(Resolver)
            .AddRunwindViewModels()
            .AddRunwindApp()
            .BuildServiceProvider();

        Shell = _services.GetRequiredService<ShellViewModel>();
        Window = _services.GetRequiredService<MainWindow>();
        Window.DataContext = Shell;
    }

    /// <summary>Fixed, so the version at the right of the status bar never changes a golden image.</summary>
    public const string DesignVersion = "0.1.0";

    public InMemoryWarcraftLogsAuthSource Auth { get; }

    public InMemoryCredentialsStore Credentials { get; }

    public InMemoryRunOriginSource RunOrigin { get; }

    public InMemoryLibraryStore LibraryStore { get; }

    public InMemoryWarcraftLogsLogSource LogSource { get; }

    public InMemoryViewSettingsStore ViewSettingsStore { get; }

    public InMemoryFolderOpener Folders { get; }

    public InMemoryFilePicker Files { get; }

    public InMemoryFolderPicker FolderPicker { get; }

    /// <summary>Where the recorder settings are kept: off, with the default folder, until a state says otherwise.</summary>
    public InMemoryRecorderSettingsStore RecorderSettingsStore { get; }

    /// <summary>The recordings folder; every folder can be written to until a state says otherwise.</summary>
    public InMemoryRecordingsFolder RecordingsFolder { get; }

    /// <summary>What the Recorder is doing: nothing, until a state says otherwise.</summary>
    public InMemoryRecorderStatusSource RecorderStatus { get; }

    /// <summary>The capture engine's side of KDE's picker: idle until a state says otherwise.</summary>
    public ScriptedCaptureEngine Capture { get; }

    /// <summary>What the Screen capture row's buttons ask: nothing happens.</summary>
    public InMemoryCaptureControl CaptureControl { get; }

    /// <summary>What the WoW folder finder knows: no folder, until a state says otherwise.</summary>
    public InMemoryWowLogsLocator WowLogs { get; }

    /// <summary>The Runwind addon in a made-up game folder: installed and current, with no other combat logging addon, until a state says otherwise.</summary>
    public InMemoryRunwindAddon Addon { get; }

    /// <summary>The game's process: not running until a state says otherwise.</summary>
    public InMemoryWowProcess Game { get; }

    /// <summary>The default recordings folder of the made-up user.</summary>
    public static string DefaultRecordingsFolder => DesignLocations.DefaultRecordingsDir;

    /// <summary>The tools, all installed and new enough until a state says otherwise.</summary>
    public InMemoryToolProbe YtDlp { get; }

    public InMemoryToolProbe Deno { get; }

    public InMemoryToolProbe Libmpv { get; }

    public InMemoryToolProbe GpuScreenRecorder { get; }

    public InMemoryToolProbe Ffmpeg { get; }

    public InMemoryGameDataSource GameDataSource { get; }

    /// <summary>OmniCD's spell list: it holds no spell until a state says so, as the DB2 tables hold nothing.</summary>
    public InMemoryGameDataSource OmniCdSource { get; }

    /// <summary>The BigWigs and LittleWigs modules: they warn of nothing until a state says so.</summary>
    public InMemoryGameDataSource BossModsSource { get; }

    /// <summary>Mythic Dungeon Tools: its one enemy casts nothing a Run has until a state says so.</summary>
    public InMemoryGameDataSource MdtSource { get; }

    public InMemoryIconSource IconSource { get; }

    public RunLibrary RunLibrary => _services.GetRequiredService<RunLibrary>();

    /// <summary>The game data the scene's app goes by.</summary>
    public GameDataSession GameData => _services.GetRequiredService<GameDataSession>();

    public InMemoryGameDataStore GameDataStore { get; }

    public ScriptedFootagePlayer Player { get; }

    public ScriptedFootageResolver Resolver { get; }

    public RunwindAddonSession AddonSession => _services.GetRequiredService<RunwindAddonSession>();

    public ShellViewModel Shell { get; }

    public MainWindow Window { get; }

    /// <summary>The cache holds <paramref name="tables"/>, downloaded and checked <paramref name="daysOld"/> days ago.</summary>
    /// <param name="omniCd">The files of OmniCD's list the cache holds with them; a list with no spell in it for none.</param>
    /// <param name="bossMods">The modules of BigWigs and LittleWigs; for none, one that warns of a debuff no Run has.</param>
    /// <param name="mdt">The dungeons of Mythic Dungeon Tools; for none, one whose enemy casts nothing a Run has.</param>
    public void HaveGameData(
        IReadOnlyDictionary<string, string> tables,
        int daysOld = 2,
        IReadOnlyDictionary<string, string>? omniCd = null,
        IReadOnlyDictionary<string, string>? bossMods = null,
        IReadOnlyDictionary<string, string>? mdt = null)
    {
        var at = DesignTimeProvider.Now.AddDays(-daysOld);
        GameDataStore.Copies[GameDataSourceId.Db2] = SampleGameData.Copy(tables, GameDataVersion, at);
        GameDataStore.Copies[GameDataSourceId.OmniCd] = FixtureGameData.OmniCdCopy(omniCd, OmniCdVersion, at);
        GameDataStore.Copies[GameDataSourceId.BossMods] = BossModsCopy(
            bossMods ?? SampleBossMods.Files(SampleBossMods.Trash(SampleBossMods.DenOfNalorakk, 999_999)), at);
        GameDataStore.Copies[GameDataSourceId.Mdt] = MdtCopy(mdt ?? SampleMdt.Files(), at);
    }

    // The copy the cache would keep of these dungeons, whatever they hold.
    private static GameDataCopy MdtCopy(IReadOnlyDictionary<string, string> dungeons, DateTimeOffset at)
    {
        var reader = new MdtGameDataReader(MdtExpectations.None, NullLogger<MdtGameDataReader>.Instance);
        var read = reader.Read(new InMemoryGameDataFiles(dungeons)) as GameDataRead.Copy
            ?? throw new InvalidOperationException("The sample dungeons fail their own check.");
        return new GameDataCopy(new GameDataCopyInfo(MdtVersion, reader.Format, at, at), read.Content);
    }

    // The copy the cache would keep of these modules, whatever they hold.
    private static GameDataCopy BossModsCopy(IReadOnlyDictionary<string, string> modules, DateTimeOffset at)
    {
        var reader = new BossModGameDataReader(BossModExpectations.None, NullLogger<BossModGameDataReader>.Instance);
        var read = reader.Read(new InMemoryGameDataFiles(modules)) as GameDataRead.Copy
            ?? throw new InvalidOperationException("The sample modules fail their own check.");
        return new GameDataCopy(new GameDataCopyInfo(BossModsVersion, reader.Format, at, at), read.Content);
    }

    /// <summary>A first run: the cache is empty, and the download stops part of the way and stays there.</summary>
    public void HoldFirstDownload()
    {
        GameDataStore.Copies.Clear();
        GameDataSource.Gate = new TaskCompletionSource();
        GameDataSource.ProgressAtGate = 0.62;
    }

    /// <summary>The Warcraft Logs client is saved and valid, as after a first connect.</summary>
    public void SaveValidClient()
    {
        Auth.AddClient(ValidClient.ClientId, ValidClient.ClientSecret);
        Credentials.Saved = ValidClient;
    }

    /// <summary>The design Run's Footage plays, through the scripted resolver and player.</summary>
    public void EnableFootage()
    {
        Resolver.HandlesTwitch = true;
        Resolver.HandlesYouTube = true;
        Player.AddFootage(ScriptedFootageResolver.YouTubeStreamOf(YouTubeVideo), FootageTime.FromSeconds(3600), framesPerSecond: 60);
        foreach (var video in new[] { HealerVideo, DpsVideo, RemovedVideo })
        {
            Player.AddFootage(ScriptedFootageResolver.StreamOf(video), FootageTime.FromSeconds(3600), framesPerSecond: 60);
        }
    }

    /// <summary>A client is saved that Warcraft Logs no longer accepts.</summary>
    public void SaveRejectedClient() => Credentials.Saved = RejectedClient;

    /// <summary>The user opens the design Runs, oldest first, so the last is the top row.</summary>
    public async Task OpenDesignRunsAsync()
    {
        foreach (var run in DesignRuns.Reverse())
        {
            Shell.Library.Link = run.Link;
            await Shell.Library.OpenCommand.ExecuteAsync(null);
        }
    }

    /// <summary>The user opens one design Run, with a Warcraft Logs link when given.</summary>
    public async Task OpenDesignRunAsync(int index, string? logLink = null)
    {
        Shell.Library.Link = DesignRuns[index].Link;
        Shell.Library.LogLink = logLink ?? string.Empty;
        await Shell.Library.OpenCommand.ExecuteAsync(null);
    }

    /// <summary>
    /// The user opens the design Runs with the first one's Log, then its Replay from its row, and the
    /// Replay is built. Returns it. With <paramref name="logGate"/> set, the Log is not read until it
    /// completes, so the Replay is left loading. <paramref name="beforeReplay"/> runs once the Runs are kept, before the Replay opens.
    /// </summary>
    public async Task<Runwind.ViewModels.Replay.ReplayViewModel> OpenDesignReplayAsync(Task? logGate = null, Func<Task>? beforeReplay = null)
    {
        await OpenDesignRunAsync(2);
        await OpenDesignRunAsync(1);
        await OpenDesignRunAsync(0, DesignLogLink);
        if (beforeReplay is not null)
        {
            await beforeReplay();
        }

        LibraryStore.ReadLogGate = logGate;
        Shell.Library.Runs[0].OpenCommand.Execute(null);
        var replay = (Runwind.ViewModels.Replay.ReplayViewModel)Shell.CurrentScreen;
        if (logGate is null)
        {
            await replay.LoadTask;

            // A state that holds the icons is left with the glyphs.
            if (IconSource.Gate is null)
            {
                await replay.IconsTask;
            }
        }

        return replay;
    }

    /// <summary>
    /// The Recorder keeps a sample recorded Run, and the user opens its Replay from its row. Returns it, built, with its icons in.
    /// </summary>
    public async Task<Runwind.ViewModels.Replay.ReplayViewModel> OpenRecordedReplayAsync(RecordedFixtureRun fixture)
    {
        var added = await _services.GetRequiredService<AddRecordedRunWorkflow>().AddAsync(
            new RecordedRun(fixture.Id, FixtureRuns.ReadSlice(fixture), fixture.FootageFile, new VideoState.Recorded(), null, null),
            CancellationToken.None);
        _ = added as AddRecordedRunOutcome.Created ?? throw new InvalidOperationException("The sample recorded Run was not kept.");
        Shell.Library.Runs.Single().OpenCommand.Execute(null);
        var replay = (Runwind.ViewModels.Replay.ReplayViewModel)Shell.CurrentScreen;
        await replay.LoadTask;
        await replay.IconsTask;
        return replay;
    }

    /// <summary>
    /// The user opens the design Runs without a Log, then the first one's Replay from its row, with its
    /// Twitch Footage on. Returns it, on its attach block.
    /// </summary>
    public async Task<Runwind.ViewModels.Replay.ReplayViewModel> OpenDesignReplayWithoutLogAsync()
    {
        EnableFootage();
        await OpenDesignRunsAsync();
        Shell.Library.Runs[0].OpenCommand.Execute(null);
        var replay = (Runwind.ViewModels.Replay.ReplayViewModel)Shell.CurrentScreen;
        await replay.LoadTask;
        await replay.FootageTask;
        return replay;
    }

    public static SnapshotScene Create() => new();

    public void Dispose()
    {
        Window.Close();
        _services.Dispose();
    }
}

/// <summary>The system clock, with the time zone fixed to UTC so a date on screen is the same on every machine.</summary>
internal sealed class DesignTimeProvider : TimeProvider
{
    /// <summary>Fixed, so a time of day computed from "now" (when the Warcraft Logs points come back) never changes a golden image.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 6, 14, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
