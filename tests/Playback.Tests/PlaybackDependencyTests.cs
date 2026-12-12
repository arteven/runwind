using Runwind.Testing;
using Shouldly;

namespace Runwind.Playback.Tests;

// Playback may reference only Core, and the DI and logging abstractions it registers and logs through
// (CODING_STANDARDS.md, Projects and dependencies).
public class PlaybackDependencyTests
{
    private const string AssemblyName = "Runwind.Playback";

    private static readonly string[] Allowed = ["Runwind.Core", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions"];

    [Fact]
    public void Playback_assembly_references_only_the_BCL_and_allowed_assemblies() =>
        AssemblyDependencies.ForbiddenReferences(AssemblyName, Allowed).ShouldBeEmpty();

    [Fact]
    public void Playback_declares_no_project_or_package_dependency_beyond_the_allowed_ones() =>
        AssemblyDependencies.ForbiddenDeclaredDependencies(typeof(PlaybackDependencyTests).Assembly, AssemblyName, Allowed).ShouldBeEmpty();
}
