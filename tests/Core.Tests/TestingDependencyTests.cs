using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// Testing holds the shared in-memory adapters and test helpers. It may reference only Core
// (CODING_STANDARDS.md, Projects and dependencies). It has no test project of its own, so Core.Tests
// checks it: Core.Tests references Testing and so sees it in its deps.json.
public class TestingDependencyTests
{
    private const string AssemblyName = "Runwind.Testing";

    private static readonly string[] Allowed = ["Runwind.Core"];

    [Fact]
    public void Testing_assembly_references_only_the_BCL_and_Core() =>
        AssemblyDependencies.ForbiddenReferences(AssemblyName, Allowed).ShouldBeEmpty();

    [Fact]
    public void Testing_declares_no_project_or_package_dependency_beyond_Core() =>
        AssemblyDependencies.ForbiddenDeclaredDependencies(typeof(TestingDependencyTests).Assembly, AssemblyName, Allowed).ShouldBeEmpty();
}
