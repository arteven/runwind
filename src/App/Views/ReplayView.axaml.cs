using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Views;

public partial class ReplayView : UserControl
{
    // The video band is this high in a window of the boards' size, and takes half of what a bigger one adds.
    private const double BandHeight = 252;
    private const double BandHeightAt = 696;
    private const double SmallestBand = 180;

    private ReplayViewModel? _replay;

    public ReplayView()
    {
        InitializeComponent();

        // The attach block goes when the timeline takes its place, and the replace field with Cancel or a kept Log: the
        // field in them may have had the keys. The replace field is also off while its download runs.
        TakeKeysWhenFalse(AttachBlock, IsVisibleProperty);
        TakeKeysWhenFalse(ReplaceBlock, IsVisibleProperty);
        TakeKeysWhenFalse(ReplaceField, IsEffectivelyEnabledProperty);

        TimelineScroll.SizeChanged += (_, _) => FitTimeline();
    }

    // The timeline's rows and marks grow into the height it has to spare.
    private void FitTimeline() => _replay?.FitTimeline(TimelineScroll.Bounds.Width, TimelineScroll.Bounds.Height);

    private void TakeKeysWhenFalse(Control control, AvaloniaProperty property) => control.PropertyChanged += (_, e) =>
    {
        if (e.Property == property && e.NewValue is false)
        {
            Dispatcher.UIThread.Post(() => Focus());
        }
    };

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_replay is not null)
        {
            _replay.PropertyChanged -= OnReplayChanged;
        }

        _replay = DataContext as ReplayViewModel;
        if (_replay is not null)
        {
            _replay.PropertyChanged += OnReplayChanged;
        }

        ArrangePlayers();
        FitTimeline();
    }

    private void OnReplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReplayViewModel.IsResyncing))
        {
            ArrangePlayers();
        }
    }

    // During a Resync the video's player and the timeline's share the bar; otherwise the one player takes what it needs.
    private void ArrangePlayers()
    {
        var resyncing = _replay is { IsResyncing: true };
        Players.ColumnDefinitions[0].Width = resyncing ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        OverviewPanel.Margin = new Thickness(resyncing ? 8 : 18, 0, 0, 0);

        // The ▾ whose menu was open is gone with its player.
        if (!resyncing)
        {
            SyncMore.Flyout?.Hide();
        }
    }

    // Choosing from a Sync menu closes it, and the keys go on working. Posted, as for the Footage picker.
    private void OnSyncChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        SyncIcon.Flyout?.Hide();
        SyncMore.Flyout?.Hide();
        Focus();
    });

    // Only "Timeline settings…" closes the View settings menu: it goes to another screen. The rest leave it open.
    private void OnTimelineSettingsChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => ViewSettings.Flyout?.Hide());

    // However the View settings menu closed, the keys go on working.
    private void OnViewMenuClosed(object? sender, EventArgs e) => Focus();

    // Remove from Library closes the menu and leaves the focus to the question it asks.
    private void OnRemoveChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() => RunMenu.Flyout?.Hide());

    // Choosing from the Run's menu closes it, and the keys go on working, unless the choice put up a field to type in.
    private void OnRunMenuChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        RunMenu.Flyout?.Hide();
        if (ReplaceBlock.IsVisible)
        {
            ReplaceField.Focus();
        }
        else
        {
            Focus();
        }
    });

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var height = Math.Round(Math.Max(SmallestBand, BandHeight + ((e.NewSize.Height - BandHeightAt) / 2)));
        VideoBand.Height = height;
        VideoHost.Width = Math.Round(height * 16 / 9);
    }

    // Choosing Footage closes the picker, and the keys go on working. Posted: a button raises Click
    // before it runs its command, and a picker closed here would take the command away with it.
    private void OnFootageChosen(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        FootagePicker.Flyout?.Hide();
        Focus();
    });

    // The keys work as soon as the screen is up, without a click to focus it first.
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
    }
}
