using Runwind.Testing;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// ViewModels may reference only Core, the DI abstractions it registers through, and CommunityToolkit.Mvvm
// (CODING_STANDARDS.md, Projects and dependencies).
public class ViewModelsDependencyTests
{
    private const string AssemblyName = "Runwind.ViewModels";

    private static readonly string[] Allowed = ["Runwind.Core", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions", "CommunityToolkit.Mvvm"];

    [Fact]
    public void ViewModels_assembly_references_only_the_BCL_and_allowed_assemblies() =>
        AssemblyDependencies.ForbiddenReferences(AssemblyName, Allowed).ShouldBeEmpty();

    [Fact]
    public void ViewModels_declares_no_project_or_package_dependency_beyond_the_allowed_ones() =>
        AssemblyDependencies.ForbiddenDeclaredDependencies(typeof(ViewModelsDependencyTests).Assembly, AssemblyName, Allowed).ShouldBeEmpty();
}
