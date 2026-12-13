using Runwind.Sources.Tools;
using Shouldly;

namespace Runwind.Sources.Tests.Tools;

public class ExecutableFinderTests
{
    // Rooted on either system; what is found is joined the way this one does it.
    private static string Folder(string name) => Path.DirectorySeparatorChar + name;

    [Fact]
    public void The_first_folder_with_the_file_wins_and_folders_are_trimmed()
    {
        var files = new HashSet<string> { Path.Combine(Folder("b"), "tool"), Path.Combine(Folder("c"), "tool") };
        var path = string.Join(Path.PathSeparator, Folder("a"), $" {Folder("b")} ", Folder("c"));

        ExecutableFinder.Find("tool", path, windowsExtensions: null, files.Contains).ShouldBe(Path.Combine(Folder("b"), "tool"));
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
        var files = new HashSet<string> { Path.Combine(Folder("w"), "tool.exe") };

        ExecutableFinder.Find("tool", Folder("w"), ".COM;.EXE", files.Contains).ShouldBe(Path.Combine(Folder("w"), "tool.exe"));
    }

    // npm puts a shell script called "deno" beside its "deno.cmd", and Windows can't run the script.
    [Fact]
    public void On_Windows_a_file_without_an_extension_is_not_the_program()
    {
        var files = new HashSet<string> { Path.Combine(Folder("w"), "tool"), Path.Combine(Folder("w"), "tool.cmd") };

        ExecutableFinder.Find("tool", Folder("w"), ".EXE;.CMD", files.Contains).ShouldBe(Path.Combine(Folder("w"), "tool.cmd"));
    }

    [Fact]
    public void No_PATH_finds_nothing()
    {
        ExecutableFinder.Find("tool", null, null, _ => true).ShouldBeNull();
    }
}
