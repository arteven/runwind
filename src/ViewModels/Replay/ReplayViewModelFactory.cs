using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels.Replay;

/// <summary>Makes the Replay screen for a Run, with the services it needs.</summary>
public sealed class ReplayViewModelFactory(
    LoadReplayWorkflow workflow,
    OpenFootageWorkflow footage,
    FootageStatuses footageStatuses,
    LogActions logActions,
    RunLibrary library,
    LogStatuses logStatuses,
    RefreshActions refreshActions,
    RefreshStatuses refreshStatuses,
    WarcraftLogsSession session,
    PlayheadClockRegistry clocks,
    ViewSettingsSession viewSettings,
    GameDataSession gameData,
    SpellIcons icons,
    TimeProvider timeProvider,
    ILogger<ReplayViewModel> logger)
{
    public ReplayViewModel Create(RunRecord run) =>
        new(run, workflow, footage, footageStatuses, logActions, library, logStatuses.Of(run.Id), refreshActions, refreshStatuses.Of(run.Id), session, clocks, viewSettings, gameData, icons, timeProvider, logger);
}
