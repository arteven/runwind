using Runwind.App.Snapshots;
using Shouldly;

namespace Runwind.App.Tests.Golden;

// Every design-data state, rendered headless, against its committed golden. Linux only: the
// Windows job excludes the `Golden` trait. A failure leaves expected, actual and diff PNGs in
// artifacts/golden-failures. To accept a change on purpose: `mise run goldens`, then review the PNG diff.
[GoldenImage]
public class GoldenImageTests
{
    public static TheoryData<string> StateNames() => [.. SnapshotState.All.Select(state => state.Name)];

    [Theory]
    [MemberData(nameof(StateNames))]
    public async Task A_state_renders_as_its_golden(string name)
    {
        var state = SnapshotState.Find(name)!;

        var diff = await TestApp.OnUiThread(async () => GoldenImages.Check(name, await SnapshotRenderer.RenderAsync(state)));

        diff.IsMatch.ShouldBeTrue(
            $"'{name}' differs from tests/App.Tests/Goldens/{name}.png: {diff}. See {GoldenImages.FailureFolder}. " +
            "If the change is intended, run `mise run goldens` and review the PNG diff.");
    }

    [Fact]
    public void Every_golden_belongs_to_a_state()
    {
        var known = SnapshotState.All.Select(state => state.Name).ToHashSet();

        Directory.GetFiles(GoldenImages.GoldenFolder, "*.png")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => !known.Contains(name!))
            .ShouldBeEmpty("a golden with no state is stale: delete it");
    }
}
