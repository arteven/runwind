using Runwind.App.Snapshots;
using Shouldly;

namespace Runwind.App.Tests;

// The argument handling, which fails before Avalonia starts. Rendering is covered by the golden images.
public class SnapshotCommandTests
{
    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = SnapshotCommand.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public void An_unknown_state_fails_and_lists_the_known_ones()
    {
        var (code, output, error) = Run("--snapshot", "no-such-state");

        code.ShouldBe(2);
        output.ShouldBeEmpty();
        error.ShouldContain("Unknown state 'no-such-state'");
        foreach (var state in SnapshotState.All)
        {
            error.ShouldContain(state.Name);
        }
    }

    [Fact]
    public void A_missing_state_name_fails_and_lists_the_known_ones()
    {
        var (code, _, error) = Run("--snapshot");

        code.ShouldBe(2);
        error.ShouldContain(SnapshotState.All[0].Name);
    }

    [Fact]
    public void Snapshot_all_needs_a_folder()
    {
        var (code, _, error) = Run("--snapshot-all");

        code.ShouldBe(2);
        error.ShouldContain("--out");
    }

    [Theory]
    [InlineData("--snapshot", true)]
    [InlineData("--snapshot-all", true)]
    [InlineData("--other", false)]
    public void Only_the_snapshot_flags_are_handled(string flag, bool handled) =>
        SnapshotCommand.Handles([flag]).ShouldBe(handled);

    [Fact]
    public void Nothing_is_handled_without_arguments() => SnapshotCommand.Handles([]).ShouldBeFalse();

    [Fact]
    public void State_names_are_unique_and_described()
    {
        SnapshotState.All.Select(state => state.Name).ShouldBeUnique();
        SnapshotState.All.ShouldAllBe(state => state.Description.Length > 0);
    }
}
