using System.Reflection;
using System.Text.Json;
using Shouldly;

namespace Runwind.Core.Tests;

// Core is the pure domain library: it may reference only the BCL, System.Text.Json and the logging
// abstractions (CODING_STANDARDS.md, Projects and dependencies). Both checks below read facts the
// build produces, so adding a forbidden package or project reference makes this test fail.
public class CoreDependencyTests
{
    private const string CoreAssemblyName = "Runwind.Core";

    // Packages Core may depend on. System.Text.Json ships in the shared framework, so it
    // is covered by the BCL rule rather than listed here.
    private static readonly string[] AllowedPackages = ["Microsoft.Extensions.Logging.Abstractions"];

    [Fact]
    public void Core_assembly_references_only_the_BCL_and_allowed_packages()
    {
        var core = Assembly.Load(CoreAssemblyName);

        var forbidden = core.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !IsBcl(name) && !AllowedPackages.Contains(name))
            .ToArray();

        forbidden.ShouldBeEmpty();
    }

    [Fact]
    public void Core_declares_no_project_or_package_dependency_beyond_the_allowed_ones()
    {
        // The test host's deps.json lists the direct dependencies of every project it uses. This
        // catches a forbidden reference even before any code in Core uses it.
        var depsFile = Path.Combine(AppContext.BaseDirectory, $"{typeof(CoreDependencyTests).Assembly.GetName().Name}.deps.json");
        using var deps = JsonDocument.Parse(File.ReadAllText(depsFile));

        var coreEntry = deps.RootElement.GetProperty("targets").EnumerateObject()
            .SelectMany(target => target.Value.EnumerateObject())
            .Single(library => library.Name.StartsWith($"{CoreAssemblyName}/", StringComparison.Ordinal));

        var declared = coreEntry.Value.TryGetProperty("dependencies", out var dependencies)
            ? dependencies.EnumerateObject().Select(dependency => dependency.Name).ToArray()
            : [];

        declared.Where(name => !AllowedPackages.Contains(name)).ShouldBeEmpty();
    }

    private static bool IsBcl(string assemblyName) =>
        assemblyName is "mscorlib" or "netstandard" or "System"
        || assemblyName.StartsWith("System.", StringComparison.Ordinal);
}
