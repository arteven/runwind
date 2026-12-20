using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A Recorder status a test or a design-data scene sets.</summary>
public sealed class InMemoryRecorderStatusSource : IRecorderStatusSource
{
    private RecorderStatus _current = new RecorderStatus.Stopped();

    public RecorderStatus Current
    {
        get => _current;
        set
        {
            _current = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private CombatLogFacts? _log;

    /// <summary>What the Recorder read of the newest combat log: nothing, until a test or a scene says otherwise.</summary>
    public CombatLogFacts? Log
    {
        get => _log;
        set
        {
            _log = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? Changed;
}
