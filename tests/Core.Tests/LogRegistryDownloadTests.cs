using Runwind.Core.Logs;
using Shouldly;

namespace Runwind.Core.Tests;

public class LogRegistryDownloadTests
{
    [Fact]
    public void A_Warcraft_Logs_Log_can_be_downloaded_and_a_local_one_has_nowhere_to_download_from()
    {
        LogRegistry.CanDownload(new LogLocator.WarcraftLogs("abc", 1)).ShouldBeTrue();
        LogRegistry.CanDownload(new LogLocator.Local()).ShouldBeFalse();
    }
}
