using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace VisualCheck.ViewModels;

public sealed record PullEvent(double Time, string Label, bool IsDeath);

public partial class ReplayViewModel : ObservableObject
{
    [ObservableProperty] private string _runTitle = "";
    [ObservableProperty] private double _duration;
    [ObservableProperty] private double _position;
    [ObservableProperty] private string? _videoPath;

    public ObservableCollection<PullEvent> Events { get; } = new();

    public string PositionText => TimeSpan.FromSeconds(Position).ToString(@"mm\:ss");
    partial void OnPositionChanged(double value) => OnPropertyChanged(nameof(PositionText));
}

/// <summary>Sample data shared by the previewer, the headless snapshot and the tests.</summary>
public static class DesignData
{
    public static ReplayViewModel Replay { get; } = Create();

    public static ReplayViewModel Create()
    {
        var vm = new ReplayViewModel
        {
            RunTitle = "Ara-Kara +14 (sample Run)",
            Duration = 1800,
            Position = 642,
            VideoPath = Environment.GetEnvironmentVariable("VISUALCHECK_VIDEO"),
        };
        foreach (var e in new[]
                 {
                     new PullEvent(95, "Pull 1: Avanoxx", false),
                     new PullEvent(410, "Pull 4: trash", false),
                     new PullEvent(642, "Death: Healer", true),
                     new PullEvent(890, "Pull 7: Anub'zekt", false),
                     new PullEvent(1490, "Pull 11: Ki'katal", false),
                 })
            vm.Events.Add(e);
        return vm;
    }
}
