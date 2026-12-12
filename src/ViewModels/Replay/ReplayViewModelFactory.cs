using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Replay;

namespace Runwind.ViewModels.Replay;

/// <summary>Makes the Replay screen for a Run, with the services it needs.</summary>
public sealed class ReplayViewModelFactory(LoadReplayWorkflow workflow, TimeProvider timeProvider, ILoggerFactory loggerFactory)
{
    public ReplayViewModel Create(RunRecord run) => new(run, workflow, timeProvider, loggerFactory.CreateLogger<ReplayViewModel>());
}
