using Runwind.Core.Runs;

namespace Runwind.Core.Recording;

/// <summary>
/// The program that captures the game window to a video file. An extension point with one production adapter, the
/// gpu-screen-recorder driver in the Recorder, and a scripted fake for tests (OBS or GStreamer would be further adapters).
/// </summary>
/// <remarks>
/// The engine runs while the game window exists and records only between <see cref="StartRecordingAsync"/> and
/// <see cref="StopRecordingAsync"/>. It counts as running only once it shows frames: an open control channel means nothing.
/// None of these methods throws for something going wrong with the engine: that is a typed result.
/// </remarks>
public interface ICaptureEngine
{
    /// <summary>True from the engine's first frame-rate line until it ends.</summary>
    bool IsRunning { get; }

    /// <summary>Where the engine stands with the system's window picker.</summary>
    CaptureState State { get; }

    /// <summary>
    /// Raised, on whatever thread the engine works on, when <see cref="State"/> changed. It can be raised while the engine holds its own
    /// locks: a listener hands the change on and returns, and never calls the engine back from the handler.
    /// </summary>
    event EventHandler? StateChanged;

    /// <summary>
    /// Starts the engine for the game window and returns once it shows frames, ends, or doesn't get to frames in time.
    /// While the system's window picker is expected (no saved permission yet, or the saved one was refused) there is no time limit.
    /// </summary>
    Task<CaptureStart> StartAsync(CaptureSettings settings, CancellationToken cancellationToken);

    /// <summary>Begins a recording now, which will be the file of <paramref name="run"/>. The engine has to be running.</summary>
    Task<CaptureRecordingStart> StartRecordingAsync(RunId run, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the recording begun for <paramref name="run"/> and gives the finished file, named by the Run, in the recordings
    /// folder. Works when the engine has already ended: whatever it wrote is finalised and kept.
    /// </summary>
    Task<CaptureRecordingEnd> StopRecordingAsync(RunId run, CancellationToken cancellationToken);

    /// <summary>Stops the engine. Nothing is recorded after this.</summary>
    Task StopAsync(CancellationToken cancellationToken);
}

/// <summary>What the engine needs to run.</summary>
/// <param name="Program">The engine's program: the user's path or where it was found.</param>
/// <param name="RecordingsFolder">Where recordings are written.</param>
/// <param name="TokenFile">Runwind's own file for the permission the system's window picker gave, so the picker comes once.</param>
/// <param name="SocketFile">Where the engine's control channel is made.</param>
/// <param name="Format">The video and audio settings it records with, for as long as it runs: a change is a new start.</param>
public sealed record CaptureSettings(string Program, string RecordingsFolder, string TokenFile, string SocketFile, CaptureFormat Format);

/// <summary>What starting the engine came to. A closed type.</summary>
public abstract record CaptureStart
{
    private CaptureStart() { }

    /// <summary>It shows frames. <paramref name="ProcessId"/> is the capture child's, kept for recovery after a crash.</summary>
    public sealed record Running(int ProcessId) : CaptureStart;

    /// <summary>
    /// It never got to frames: it ended (a cancelled picker among those), or showed none in time. <paramref name="Rejected"/> is true when
    /// it ended on its own before any frame with no picker involved: what it was told to do, the codec among it, is the likely cause.
    /// </summary>
    public sealed record Failed(string Reason, bool Rejected = false) : CaptureStart;
}

/// <summary>What beginning a recording came to. A closed type.</summary>
public abstract record CaptureRecordingStart
{
    private CaptureRecordingStart() { }

    /// <summary>
    /// Recording. <paramref name="FirstFrameAt"/> is the wall-clock time of its first frame, when the engine could say yet (it is
    /// asked again when the recording ends); <paramref name="ProcessId"/> is the capture child's. <paramref name="VideoFile"/> is the
    /// name, in the recordings folder, of the file the video is being written to until the recording ends (the engine's own name for
    /// it, not the Run's), so that a Runwind that dies before then can find it again; null when the engine doesn't say.
    /// </summary>
    public sealed record Started(int ProcessId, DateTimeOffset? FirstFrameAt, string? VideoFile = null) : CaptureRecordingStart;

    public sealed record Failed(string Reason) : CaptureRecordingStart;
}

/// <summary>What ending a recording came to. A closed type.</summary>
public abstract record CaptureRecordingEnd
{
    private CaptureRecordingEnd() { }

    /// <summary>
    /// The finished file, by name in the recordings folder. <paramref name="FirstFrameAt"/> is the wall-clock time of its first
    /// frame, null when the engine didn't say. <paramref name="EndedEarly"/> says why the engine stopped before it was asked
    /// to (a crash), so the file stops short of the key; null when it ran to the stop.
    /// </summary>
    public sealed record Saved(string FileName, DateTimeOffset? FirstFrameAt, string? EndedEarly = null) : CaptureRecordingEnd;

    /// <summary>There is no file: it was never written, or can't be found.</summary>
    public sealed record Failed(string Reason) : CaptureRecordingEnd;
}
