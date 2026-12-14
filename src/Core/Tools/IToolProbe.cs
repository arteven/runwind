namespace Runwind.Core.Tools;

/// <summary>Looks for one tool and asks its version. There is one adapter per <see cref="Tool"/>.</summary>
public interface IToolProbe
{
    Tool Tool { get; }

    /// <summary>
    /// Looks for the tool: at <paramref name="userPath"/> when the user set one, and nowhere else, or where
    /// the system keeps programs. Every outcome is a <see cref="ToolState"/>.
    /// </summary>
    Task<ToolState> ProbeAsync(string? userPath, CancellationToken cancellationToken);
}
