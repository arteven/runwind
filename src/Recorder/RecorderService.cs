using Microsoft.Extensions.Hosting;

namespace Runwind.Recorder;

/// <summary>
/// The Recorder's one hosted service: the Generic Host starts and stops the <see cref="RunRecorder"/> with the app. Starting doesn't
/// wait for anything: the Recorder follows the log once the Library has been scanned and Auto-record is on.
/// </summary>
public sealed class RecorderService(RunRecorder recorder) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => recorder.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => recorder.StopAsync(cancellationToken);
}
