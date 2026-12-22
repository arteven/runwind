using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Runwind.App.Views;

/// <summary>The question asked before the app quits while a key records.</summary>
public partial class QuitWhileRecordingDialog : UserControl
{
    public QuitWhileRecordingDialog() => InitializeComponent();

    // The keys are the dialog's as soon as it is up, on Cancel, which changes nothing.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => QuitCancel.Focus(), DispatcherPriority.Input);
    }
}
