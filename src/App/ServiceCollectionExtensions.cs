using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Runwind.App.Platform;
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
using Runwind.Core.Threading;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;

namespace Runwind.App;

public static class ServiceCollectionExtensions
{
    // Registers this project's services, and the Core ones: Core registers nothing itself.
    // The clock is the system's, and game data is held to retail's sizes, unless the caller registered another
    // first (the design-data scenes do).
    public static IServiceCollection AddRunwindApp(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IFilePicker, AvaloniaFilePicker>();
        services.TryAddSingleton<IFolderPicker, AvaloniaFolderPicker>();
        services.AddSingleton<IRunFactsReader, RaiderIoRunFactsReader>();
        services.AddSingleton<IRunFactsReader, RecordedRunFactsReader>();
        services.AddSingleton<ILogFinder, PastedLinkLogFinder>();
        services.AddSingleton<ILogParser, WarcraftLogsLogParser>();
        services.AddSingleton<ILogParser, LocalLogSliceParser>();
        services.AddSingleton<IDangerRule, LogPromotionRule>();
        services.AddSingleton<IDangerRule, BossModDangerRule>();
        services.AddSingleton<IDangerRule, EncounterJournalDangerRule>();
        services.AddSingleton<IDangerRule, BossTimelineDangerRule>();
        services.AddSingleton<IDangerRule, MdtDangerRule>();
        services.TryAddSingleton(Db2Expectations.Live);
        services.AddSingleton<IGameDataReader, Db2GameDataReader>();
        services.TryAddSingleton(OmniCdExpectations.Live);
        services.AddSingleton<IGameDataReader, OmniCdGameDataReader>();
        services.TryAddSingleton(BossModExpectations.Live);
        services.AddSingleton<IGameDataReader, BossModGameDataReader>();
        services.TryAddSingleton(MdtExpectations.Live);
        services.AddSingleton<IGameDataReader, MdtGameDataReader>();
        services.AddSingleton<IPlayheadClockFactory, InternalPlayheadClockFactory>();
        return services
            .AddSingleton<ViewSettingsSession>()
            .AddSingleton<RecorderSettingsSession>()
            .AddSingleton<IUiLoopBound>(provider => provider.GetRequiredService<RecorderSettingsSession>())
            .AddSingleton<RunwindAddonSession>()
            .AddSingleton<YourCharacters>()
            .AddSingleton<ToolsSession>()
            .AddSingleton<IToolPrograms>(provider => provider.GetRequiredService<ToolsSession>())
            .AddSingleton<WarcraftLogsSession>()
            .AddSingleton<WarcraftLogsBudget>()
            .AddSingleton<LogRegistry>()
            .AddSingleton<LogParserRegistry>()
            .AddSingleton<GameDataReaderRegistry>()
            .AddSingleton<GameDataSession>()
            .AddSingleton<SpellIcons>()
            .AddSingleton<PlayheadClockRegistry>()
            .AddSingleton<LoadReplayWorkflow>()
            .AddSingleton<FootageResolverRegistry>()
            .AddSingleton<OpenFootageWorkflow>()
            .AddSingleton<CheckFootageWorkflow>()
            .AddSingleton<AttachLogWorkflow>()
            .AddSingleton<RedownloadLogWorkflow>()
            .AddSingleton<RefreshRunWorkflow>()
            .AddSingleton<RunOriginRegistry>()
            .AddSingleton<RunFactsReaderRegistry>()
            .AddSingleton<RunLibrary>()
            .AddSingleton<IUiLoopBound>(provider => provider.GetRequiredService<RunLibrary>())
            .AddSingleton<OpenRunWorkflow>()
            .AddSingleton<OpenRunWithLogWorkflow>()
            .AddSingleton<AddRecordedRunWorkflow>()
            .AddSingleton<MainWindow>();
    }
}
