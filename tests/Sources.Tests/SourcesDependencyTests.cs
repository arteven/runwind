using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

// Sources may reference only Core and the DI abstractions it registers through
// (CODING_STANDARDS.md, Projects and dependencies).
public class SourcesDependencyTests
{
    private const string AssemblyName = "Runwind.Sources";

    private static readonly string[] Allowed = ["Runwind.Core", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions"];

    [Fact]
    public void Sources_assembly_references_only_the_BCL_and_allowed_assemblies() =>
        AssemblyDependencies.ForbiddenReferences(AssemblyName, Allowed).ShouldBeEmpty();

    [Fact]
    public void Sources_declares_no_project_or_package_dependency_beyond_the_allowed_ones() =>
        AssemblyDependencies.ForbiddenDeclaredDependencies(typeof(SourcesDependencyTests).Assembly, AssemblyName, Allowed).ShouldBeEmpty();
}
