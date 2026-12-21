using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Recording;

namespace Runwind.ViewModels.Recording;

/// <summary>
/// What shows while a key is being recorded: the status icon's red dot and its tooltip, the recording row at the top of the
/// Library, and what the window and the tray ask before they quit. It follows <see cref="IRecorderStatusSource"/> and
/// counts the elapsed time itself, once a second, on the time provider it is given.
/// </summary>
public sealed partial class RecordingNowViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private readonly IRecorderStatusSource _status;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _context;
    private readonly Lock _gate = new();
    private ITimer? _timer;
    private DateTimeOffset _since;

    public RecordingNowViewModel(IRecorderStatusSource status, TimeProvider time)
    {
        _status = status;
        _time = time;
        _context = SynchronizationContext.Current;
        status.Changed += OnStatusChanged;
        Update();
    }

    /// <summary>True while a key is being recorded (its Log, and its video unless <see cref="IsLogOnly"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDot), nameof(ShowsErrorIcon))]
    public partial bool IsRecording { get; private set; }

    /// <summary>True while a key is recorded with no video: the error icon replaces the red dot, and the recording row reads "Log only".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDot), nameof(ShowsErrorIcon), nameof(FootageText))]
    public partial bool IsLogOnly { get; private set; }

    /// <summary>True while a key's video stopped short because capture stopped: the Log goes on, and the error icon replaces the red dot.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDot), nameof(ShowsErrorIcon), nameof(FootageText))]
    public partial bool IsVideoStopped { get; private set; }

    /// <summary>True while the red dot shows: a key is recorded with its video, and the video is still being made.</summary>
    public bool ShowsDot => IsRecording && !IsLogOnly && !IsVideoStopped;

    /// <summary>True while the error icon takes the dot's place during a key: there is no video, or it stopped.</summary>
    public bool ShowsErrorIcon => IsRecording && (IsLogOnly || IsVideoStopped);

    /// <summary>"Voidscar Arena +16", or empty while nothing records.</summary>
    [ObservableProperty]
    public partial string Dungeon { get; private set; } = string.Empty;

    /// <summary>The recording row's date cell: a recording is always from today.</summary>
    public string Date => "Today";

    /// <summary>How long the key has been recorded: "12:04", or "1:02:03" past an hour.</summary>
    [ObservableProperty]
    public partial string Elapsed { get; private set; } = string.Empty;

    /// <summary>The status icon's tooltip title: "Recording · Voidscar Arena +16", or "Not recording video · Voidscar Arena +16" while Log only or once capture stopped.</summary>
    [ObservableProperty]
    public partial string TooltipTitle { get; private set; } = string.Empty;

    /// <summary>The recording row's cell for the party. Empty: the roster is read from the Log once the key is over.</summary>
    public string Roster => string.Empty;

    /// <summary>The recording row's Footage cell: "Recording", or "Log only" while no video is being recorded (none was started, or capture stopped).</summary>
    public string FootageText => IsLogOnly || IsVideoStopped ? "Log only" : "Recording";

    public void Dispose()
    {
        _status.Changed -= OnStatusChanged;
        StopTicking();
    }

    private void OnStatusChanged(object? sender, EventArgs e)
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            Update();
        }
        else
        {
            _context.Post(_ => Update(), null);
        }
    }

    private void Update()
    {
        if (_status.Current is RecorderStatus.Recording recording)
        {
            lock (_gate)
            {
                _since = recording.Since;
            }

            Dungeon = $"{recording.Key.Dungeon} +{recording.Key.Level}";
            TooltipTitle = $"{(recording.LogOnly || recording.VideoStopped ? "Not recording video" : "Recording")} · {Dungeon}";
            Elapsed = ElapsedText();
            IsLogOnly = recording.LogOnly;
            IsVideoStopped = recording.VideoStopped;
            IsRecording = true;
            StartTicking();
        }
        else
        {
            StopTicking();
            IsRecording = false;
            IsLogOnly = false;
            IsVideoStopped = false;
            Dungeon = string.Empty;
            TooltipTitle = string.Empty;
            Elapsed = string.Empty;
        }
    }

    private void StartTicking()
    {
        lock (_gate)
        {
            _timer ??= _time.CreateTimer(_ => OnTick(), null, Tick, Tick);
        }
    }

    private void StopTicking()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private void OnTick()
    {
        if (_context is null)
        {
            Refresh();
        }
        else
        {
            _context.Post(_ => Refresh(), null);
        }
    }

    // A tick posted just before the key ended runs after it: it must not refill what Update cleared.
    private void Refresh()
    {
        if (IsRecording)
        {
            Elapsed = ElapsedText();
        }
    }

    private string ElapsedText()
    {
        DateTimeOffset since;
        lock (_gate)
        {
            since = _since;
        }

        var elapsed = _time.GetUtcNow() - since;
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        return elapsed.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{elapsed.Minutes}:{elapsed.Seconds:00}");
    }
}
