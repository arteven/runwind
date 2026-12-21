using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Core.Tools;

namespace Runwind.ViewModels.Recording;

/// <summary>One thing a dropdown offers, with the label it shows.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The video and audio lines of Settings → Recording: Resolution, Frame rate, Codec, Quality, Record sound from and Microphone.
/// A change applies at once to the settings and from the next key to the recording ("Applies from the next key"). The codecs offered
/// are the ones gpu-screen-recorder says the GPU encodes; without it Codec shows H.264, disabled.
/// </summary>
public sealed partial class VideoAudioSettingsViewModel : ObservableObject
{
    /// <summary>What sits under the video and audio settings.</summary>
    public const string AppliesFromNextKey = "Applies from the next key";

    /// <summary>What sits under Record sound from: the game is silent in the background unless it is told otherwise.</summary>
    public const string BackgroundSilenceHint = "WoW is silent while it is in the background, unless Sound in Background is on in its sound options.";

    /// <summary>The Codec line's tooltip while there is no gpu-screen-recorder to ask.</summary>
    public const string NeedsGpuScreenRecorder = "Needs gpu-screen-recorder";

    private readonly RecorderSettingsSession _settings;
    private readonly ToolsSession _tools;

    public VideoAudioSettingsViewModel(RecorderSettingsSession settings, ToolsSession tools)
    {
        _settings = settings;
        _tools = tools;
        settings.Changed += (_, _) => OnSettingsChanged();
        tools.Changed += (_, _) => OnCodecsChanged();
    }

    public IReadOnlyList<Choice<CaptureResolution>> Resolutions { get; } =
    [
        new(CaptureResolution.Native, "Native"),
        new(CaptureResolution.P1440, "1440p"),
        new(CaptureResolution.P1080, "1080p"),
        new(CaptureResolution.P720, "720p"),
    ];

    public IReadOnlyList<Choice<int>> FrameRates { get; } = [.. CaptureFormat.FrameRates.Select(rate => new Choice<int>(rate, $"{rate} fps"))];

    public IReadOnlyList<Choice<CaptureQuality>> Qualities { get; } =
    [
        new(CaptureQuality.Medium, "Medium"),
        new(CaptureQuality.High, "High"),
        new(CaptureQuality.VeryHigh, "Very high"),
        new(CaptureQuality.Ultra, "Ultra"),
    ];

    public IReadOnlyList<Choice<SoundSource>> Sounds { get; } =
    [
        new(SoundSource.Everything, "Everything you hear"),
        new(SoundSource.WorldOfWarcraft, "World of Warcraft only"),
    ];

    /// <summary>The codecs the GPU encodes, H.264 alone while that isn't known.</summary>
    public IReadOnlyList<Choice<VideoCodec>> Codecs => [.. OfferedCodecs().Select(codec => new Choice<VideoCodec>(codec, CaptureFormat.Label(codec)))];

    /// <summary>False while there is nothing to choose between: no gpu-screen-recorder, or a GPU with H.264 alone.</summary>
    public bool CodecEnabled => OfferedCodecs().Count > 1;

    /// <summary>"Needs gpu-screen-recorder" while the tool can't be used; null otherwise.</summary>
    public string? CodecTooltip => _tools.StateOf(Tool.GpuScreenRecorder) is null or ToolState.Found ? null : NeedsGpuScreenRecorder;

    public Choice<CaptureResolution> Resolution
    {
        get => Resolutions.Single(choice => choice.Value == _settings.Format.Resolution);
        set => Change(value, format => format with { Resolution = value.Value });
    }

    public Choice<int> FrameRate
    {
        get => FrameRates.Single(choice => choice.Value == _settings.Format.FrameRate);
        set => Change(value, format => format with { FrameRate = value.Value });
    }

    /// <summary>The codec recording is done in: the one chosen, or H.264 when the GPU doesn't offer it (the choice is kept for when it does).</summary>
    public Choice<VideoCodec> Codec
    {
        get => Codecs.FirstOrDefault(choice => choice.Value == _settings.Format.Codec) ?? Codecs[0];
        set => Change(value, format => format with { Codec = value.Value });
    }

    public Choice<CaptureQuality> Quality
    {
        get => Qualities.Single(choice => choice.Value == _settings.Format.Quality);
        set => Change(value, format => format with { Quality = value.Value });
    }

    public Choice<SoundSource> Sound
    {
        get => Sounds.Single(choice => choice.Value == _settings.Format.Sound);
        set => Change(value, format => format with { Sound = value.Value });
    }

    /// <summary>Whether the default microphone is mixed in.</summary>
    public bool Microphone
    {
        get => _settings.Format.Microphone;
        set => Change(value, format => format with { Microphone = value });
    }

    /// <summary>Why the last change could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSaveError))]
    public partial string? SaveError { get; private set; }

    public bool ShowsSaveError => SaveError is not null;

    /// <summary>The save of the last change.</summary>
    public Task SaveTask { get; private set; } = Task.CompletedTask;

    // A dropdown clears its selection as it goes away: that is no choice.
    private void Change<T>(T? value, Func<CaptureFormat, CaptureFormat> change)
    {
        if (value is null)
        {
            return;
        }

        var format = change(_settings.Format);
        if (format != _settings.Format)
        {
            SaveTask = SaveAsync(format);
        }
    }

    private async Task SaveAsync(CaptureFormat format) =>
        SaveError = await _settings.SetFormatAsync(format, CancellationToken.None) ? null : SettingsViewModel.CouldNotSave;

    private IReadOnlyList<VideoCodec> OfferedCodecs() => _tools.RecorderInfo is { EncodedCodecs: { Count: > 0 } codecs } ? codecs : [VideoCodec.H264];

    private void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(Resolution));
        OnPropertyChanged(nameof(FrameRate));
        OnPropertyChanged(nameof(Codec));
        OnPropertyChanged(nameof(Quality));
        OnPropertyChanged(nameof(Sound));
        OnPropertyChanged(nameof(Microphone));
    }

    private void OnCodecsChanged()
    {
        OnPropertyChanged(nameof(Codecs));
        OnPropertyChanged(nameof(Codec));
        OnPropertyChanged(nameof(CodecEnabled));
        OnPropertyChanged(nameof(CodecTooltip));
    }
}
