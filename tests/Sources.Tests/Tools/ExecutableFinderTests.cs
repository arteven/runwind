using Runwind.Sources.Tools;
using Shouldly;

namespace Runwind.Sources.Tests.Tools;

public class ExecutableFinderTests
{
    [Fact]
    public void The_first_folder_with_the_file_wins_and_folders_are_trimmed()
    {
        var files = new HashSet<string> { "/b/tool", "/c/tool" };
        var path = string.Join(Path.PathSeparator, "/a", " /b ", "/c");

        ExecutableFinder.Find("tool", path, windowsExtensions: null, files.Contains).ShouldBe("/b/tool");
    }

    [Fact]
    public void A_relative_folder_in_PATH_is_not_the_installed_one()
    {
        var files = new HashSet<string> { Path.Combine("bin", "tool") };

        ExecutableFinder.Find("tool", "bin", windowsExtensions: null, files.Contains).ShouldBeNull();
    }

    [Fact]
    public void On_Windows_the_extensions_of_PATHEXT_are_tried()
    {
        var files = new HashSet<string> { "/w/tool.exe" };

        ExecutableFinder.Find("tool", "/w", ".COM;.EXE", files.Contains).ShouldBe("/w/tool.exe");
    }

    [Fact]
    public void No_PATH_finds_nothing()
    {
        ExecutableFinder.Find("tool", null, null, _ => true).ShouldBeNull();
    }
}
