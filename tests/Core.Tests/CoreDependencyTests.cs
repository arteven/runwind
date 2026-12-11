using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// Core is the pure domain library: it may reference only the BCL, System.Text.Json and the logging
// abstractions (CODING_STANDARDS.md, Projects and dependencies). Both checks below read facts the
// build produces, so adding a forbidden package or project reference makes this test fail.
public class CoreDependencyTests
{
    private const string AssemblyName = "Runwind.Core";

    // Packages Core may depend on. System.Text.Json ships in the shared framework, so it
    // is covered by the BCL rule rather than listed here.
    private static readonly string[] Allowed = ["Microsoft.Extensions.Logging.Abstractions"];

    [Fact]
    public void Core_assembly_references_only_the_BCL_and_allowed_packages() =>
        AssemblyDependencies.ForbiddenReferences(AssemblyName, Allowed).ShouldBeEmpty();

    [Fact]
    public void Core_declares_no_project_or_package_dependency_beyond_the_allowed_ones() =>
        AssemblyDependencies.ForbiddenDeclaredDependencies(typeof(CoreDependencyTests).Assembly, AssemblyName, Allowed).ShouldBeEmpty();
}
