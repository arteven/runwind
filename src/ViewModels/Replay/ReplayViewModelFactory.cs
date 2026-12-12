using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>Makes the Replay screen for a Run, with the services it needs.</summary>
public sealed class ReplayViewModelFactory(LoadReplayWorkflow workflow, OpenFootageWorkflow footage, PlayheadClockRegistry clocks, ViewSettingsSession viewSettings, TimeProvider timeProvider, ILogger<ReplayViewModel> logger)
{
    public ReplayViewModel Create(RunRecord run) => new(run, workflow, footage, clocks, viewSettings, timeProvider, logger);
}
