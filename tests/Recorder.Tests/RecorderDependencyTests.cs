using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The Recorder may reference Core, Sources and the abstractions it registers and hosts through
// (CODING_STANDARDS.md, Projects and dependencies). Only App references the Recorder.
public class RecorderDependencyTests
{
    private const string AssemblyName = "Runwind.Recorder";

    private static readonly string[] Allowed =
    [
        "Runwind.Core",
        "Runwind.Sources",
        "Microsoft.Extensions.DependencyInjection.Abstractions",
        "Microsoft.Extensions.Hosting.Abstractions",
        "Microsoft.Extensions.Logging.Abstractions",
    ];

    [Fact]
    public void Recorder_assembly_references_only_the_BCL_and_allowed_assemblies() =>
        AssemblyDependencies.ForbiddenReferences(AssemblyName, Allowed).ShouldBeEmpty();

    [Fact]
    public void Recorder_declares_no_project_or_package_dependency_beyond_the_allowed_ones() =>
        AssemblyDependencies.ForbiddenDeclaredDependencies(typeof(RecorderDependencyTests).Assembly, AssemblyName, Allowed).ShouldBeEmpty();

    [Theory]
    [InlineData("Runwind.Core")]
    [InlineData("Runwind.Sources")]
    [InlineData("Runwind.Playback")]
    [InlineData("Runwind.ViewModels")]
    public void No_other_production_project_references_the_Recorder(string assembly) =>
        System.Reflection.Assembly.Load(assembly).GetReferencedAssemblies().Select(reference => reference.Name).ShouldNotContain(AssemblyName);
}
