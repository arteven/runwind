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

    private RecorderStorage? _storage;

    /// <summary>What the Temporary recordings take and the room left: nothing, until a test or a scene says otherwise.</summary>
    public RecorderStorage? Storage
    {
        get => _storage;
        set
        {
            _storage = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private VideoCodec? _codecFallbackFrom;

    /// <summary>The codec capture couldn't use and went to H.264 from: none, until a test or a scene says otherwise.</summary>
    public VideoCodec? CodecFallbackFrom
    {
        get => _codecFallbackFrom;
        set
        {
            _codecFallbackFrom = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private CaptureFailure? _captureFailure;

    /// <summary>Why capture didn't start: nothing, until a test or a scene says otherwise.</summary>
    public CaptureFailure? CaptureFailure
    {
        get => _captureFailure;
        set
        {
            _captureFailure = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? Changed;
}
