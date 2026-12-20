using Microsoft.Extensions.Logging;
using Runwind.Core.Settings;

namespace Runwind.Core.Tools;

/// <summary>
/// The tools of the running app: where each is, what version, and the paths the user set. They are looked
/// for at start, again when a path changes, and again when something needs one that wasn't there, so
/// installing a tool or setting its path works without a restart.
/// </summary>
/// <remarks>Used from one thread, the UI's: <see cref="Changed"/> is raised on it.</remarks>
public sealed class ToolsSession : IToolPrograms
{
    private readonly Dictionary<Tool, IToolProbe> _probes = [];
    private readonly Dictionary<Tool, ToolState> _states = [];

    // The check of each tool that is under way, with the path it looks at.
    private readonly Dictionary<Tool, (string? Path, Task<ToolState> Task)> _checks = [];
    private readonly Dictionary<Tool, int> _latest = [];
    private readonly ViewSettingsSession _settings;
    private readonly ILogger<ToolsSession> _logger;

    /// <param name="probes">One per tool; of two for the same tool, the later one counts, as with any registration.</param>
    public ToolsSession(IEnumerable<IToolProbe> probes, ViewSettingsSession settings, ILogger<ToolsSession> logger)
    {
        _settings = settings;
        _logger = logger;
        foreach (var probe in probes)
        {
            _probes[probe.Tool] = probe;
        }

        Tools = [.. _probes.Keys.Order()];
    }

    /// <summary>The tools there is a way to look for, in the order they are listed.</summary>
    public IReadOnlyList<Tool> Tools { get; }

    /// <summary>Raised when what is known of a tool changes.</summary>
    public event EventHandler? Changed;

    /// <summary>What the last check of <paramref name="tool"/> found; null before the first answer.</summary>
    public ToolState? StateOf(Tool tool) => _states.GetValueOrDefault(tool);

    /// <summary>Why <paramref name="tool"/> can't be used, as last checked; null when it can, or nothing is known yet.</summary>
    public ToolProblem? ProblemOf(Tool tool) => StateOf(tool) switch
    {
        ToolState.Missing => new ToolProblem(tool),
        ToolState.TooOld => new ToolProblem(tool, TooOld: true),
        _ => null,
    };

    /// <summary>The problem with the first of <paramref name="tools"/> that has one, as last checked.</summary>
    public ToolProblem? FirstProblem(IEnumerable<Tool> tools) => tools.Select(ProblemOf).FirstOrDefault(problem => problem is not null);

    /// <summary>What the found gpu-screen-recorder can do, as last read; null when it isn't found or said nothing readable.</summary>
    public GpuScreenRecorderInfo? RecorderInfo => (StateOf(Tool.GpuScreenRecorder) as ToolState.Found)?.RecorderInfo;

    public string? UserPathOf(Tool tool) => _settings.ToolPathOf(tool);

    public string? LocationOf(Tool tool) => UserPathOf(tool) ?? (StateOf(tool) as ToolState.Found)?.Location;

    /// <summary>Looks for every tool.</summary>
    public Task CheckAllAsync(CancellationToken cancellationToken) =>
        Task.WhenAll(Tools.Select(tool => CheckAsync(tool, cancellationToken)));

    /// <summary>Looks for <paramref name="tool"/> now, joining a check of the same path already under way.</summary>
    public Task<ToolState> CheckAsync(Tool tool, CancellationToken cancellationToken)
    {
        if (!_probes.TryGetValue(tool, out var probe))
        {
            throw new InvalidOperationException($"There is no adapter to look for {tool.Name()}");
        }

        var path = UserPathOf(tool);
        if (_checks.TryGetValue(tool, out var underWay) && underWay.Path == path && !underWay.Task.IsCompleted)
        {
            return underWay.Task.WaitAsync(cancellationToken);
        }

        var number = _latest[tool] = _latest.GetValueOrDefault(tool) + 1;

        // The check itself is nobody's to cancel: others may be waiting for the same answer.
        var check = ProbeAsync(probe, path, number);
        _checks[tool] = (path, check);
        return check.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Makes sure <paramref name="tools"/> are there for something about to use them: one that wasn't is looked
    /// for again. Returns the problem with the first that can't be had, or null.
    /// </summary>
    public async Task<ToolProblem?> RequireAsync(IEnumerable<Tool> tools, CancellationToken cancellationToken)
    {
        ToolProblem? problem = null;
        foreach (var tool in tools)
        {
            // yt-dlp goes on without a Deno it can't run and says nothing of it, so Deno is asked after every time.
            if (StateOf(tool) is not ToolState.Found || tool == Tool.Deno)
            {
                await CheckAsync(tool, cancellationToken);
            }

            problem ??= ProblemOf(tool);
        }

        return problem;
    }

    /// <summary>
    /// Sets the path <paramref name="tool"/> is taken from, or goes back to looking for it with null, and checks
    /// what is there. False when the path could not be saved: it then lasts until the app closes.
    /// </summary>
    public async Task<bool> SetPathAsync(Tool tool, string? path, CancellationToken cancellationToken)
    {
        _logger.LogInformation("The path of {Tool} set to {Path}", tool.Name(), path ?? "(looked up)");
        var saved = await _settings.SetToolPathAsync(tool, path, cancellationToken);
        await CheckAsync(tool, cancellationToken);

        // Said even when the new path holds what the old one did: whose choice it is has changed.
        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    private async Task<ToolState> ProbeAsync(IToolProbe probe, string? path, int number)
    {
        ToolState state;
        try
        {
            state = await probe.ProbeAsync(path, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The edge of the check: whatever went wrong ends as an icon, not a crash.
            _logger.LogError(ex, "Looking for {Tool} failed", probe.Tool.Name());
            state = new ToolState.Missing("Looking for it failed (details are in the log).");
        }

        // A check started since, of another path, has the say.
        if (number != _latest[probe.Tool])
        {
            return state;
        }

        if (_states.GetValueOrDefault(probe.Tool) == state)
        {
            return state;
        }

        _states[probe.Tool] = state;
        switch (state)
        {
            case ToolState.Found found:
                _logger.LogInformation("{Tool} {Version} found at {Location}", probe.Tool.Name(), found.Version, found.Location);
                break;
            case ToolState.TooOld old:
                _logger.LogWarning("{Tool} {Version} at {Location} is too old: {Minimum} or newer is needed", probe.Tool.Name(), old.Version, old.Location, old.Minimum);
                break;
            case ToolState.Missing missing:
                _logger.LogWarning("{Tool} is missing: {Reason}", probe.Tool.Name(), missing.Reason);
                break;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return state;
    }
}
