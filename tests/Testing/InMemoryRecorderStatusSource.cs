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

    public event EventHandler? Changed;
}
