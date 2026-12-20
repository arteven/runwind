using Runwind.Testing;
using Shouldly;

namespace Runwind.App.Tests;

// App may reference everything (CODING_STANDARDS.md, Projects and dependencies), so this asserts
// what it must reference: every production project, so that it can register each one.
public class AppDependencyTests
{
    // The executable is named `runwind` (root Directory.Build.props).
    private const string AssemblyName = "runwind";

    private static readonly string[] ProductionProjects = ["Runwind.Core", "Runwind.Playback", "Runwind.Recorder", "Runwind.Sources", "Runwind.ViewModels"];

    [Fact]
    public void App_references_every_production_project() =>
        ProductionProjects
            .Except(AssemblyDependencies.DeclaredDependencies(typeof(AppDependencyTests).Assembly, AssemblyName))
            .ShouldBeEmpty();
}
