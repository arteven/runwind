using Microsoft.Extensions.Logging.Testing;
using Runwind.Sources.Files;
using Shouldly;

namespace Runwind.Sources.Tests;

// The WoW folder finder against real temp folders.
public sealed class FileWowLogsLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "runwind-wow-" + Guid.NewGuid().ToString("N"));
    private readonly FileWowLogsLocator _locator = new(new FakeLogger<FileWowLogsLocator>());

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Make(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    private Task<string?> FindAsync(string chosen) => _locator.FindLogsFolderAsync(chosen, TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_WoW_folder_leads_to_the_Logs_folder_of_retail()
    {
        var wow = Make("World of Warcraft");
        Make("World of Warcraft/_retail_/Logs");

        (await FindAsync(wow)).ShouldBe(Path.Combine(wow, "_retail_", "Logs"));
    }

    [Fact]
    public async Task The_retail_folder_leads_to_its_Logs_folder_even_before_the_game_has_made_it()
    {
        var retail = Make("World of Warcraft/_retail_");

        (await FindAsync(retail)).ShouldBe(Path.Combine(retail, "Logs"));
    }

    [Fact]
    public async Task The_Logs_folder_is_accepted_as_it_is()
    {
        var logs = Make("World of Warcraft/_retail_/Logs");

        (await FindAsync(logs + Path.DirectorySeparatorChar)).ShouldBe(logs);
    }

    [Fact]
    public async Task A_folder_with_a_PTR_or_Classic_folder_only_is_not_a_retail_folder()
    {
        var wow = Make("World of Warcraft");
        Make("World of Warcraft/_ptr_/Logs");
        Make("World of Warcraft/_classic_/Logs");

        (await FindAsync(wow)).ShouldBeNull();
        (await FindAsync(Make("World of Warcraft/_ptr_"))).ShouldBeNull();
    }

    [Fact]
    public async Task A_folder_that_is_missing_or_not_a_full_path_is_none()
    {
        (await FindAsync(Path.Combine(_root, "nowhere"))).ShouldBeNull();
        (await FindAsync("relative/Logs")).ShouldBeNull();
        (await FindAsync("")).ShouldBeNull();
    }
}
