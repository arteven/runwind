using System.Reflection;
using System.Text.Json;

namespace Runwind.Testing;

/// <summary>
/// Reports the references of a Runwind assembly that its allowed list doesn't cover, for the
/// architecture test in each test project (CODING_STANDARDS.md, Projects and dependencies).
/// Both checks return the offending names, so a test asserts the result is empty.
/// </summary>
/// <remarks>
/// Uses only the BCL so that Testing itself stays within "may reference only Core".
/// An allowed name is an assembly or package name, such as <c>Runwind.Core</c>.
/// The BCL needs no entry.
/// </remarks>
public static class AssemblyDependencies
{
    /// <summary>
    /// Assemblies the compiled <paramref name="assemblyName"/> references, other than the BCL and
    /// the allowed ones. Catches a reference the code actually uses.
    /// </summary>
    public static IReadOnlyList<string> ForbiddenReferences(string assemblyName, IReadOnlyCollection<string> allowed) =>
        Assembly.Load(assemblyName).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !IsBcl(name) && !allowed.Contains(name))
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Projects and packages the build declares for <paramref name="assemblyName"/> (read from the
    /// test host's deps.json), other than the allowed ones. Catches a forbidden reference even
    /// before any code uses it.
    /// </summary>
    /// <param name="testHost">The test assembly: its deps.json lists the direct dependencies of every project it uses.</param>
    public static IReadOnlyList<string> ForbiddenDeclaredDependencies(Assembly testHost, string assemblyName, IReadOnlyCollection<string> allowed) =>
        DeclaredDependencies(testHost, assemblyName).Where(name => !allowed.Contains(name)).ToArray();

    /// <summary>
    /// Every project and package the build declares for <paramref name="assemblyName"/>, in
    /// ordinal order. Use it for a project that may reference everything: there is no allowed list
    /// to check against, so the test asserts the dependencies it must have.
    /// </summary>
    /// <param name="testHost">The test assembly: its deps.json lists the direct dependencies of every project it uses.</param>
    public static IReadOnlyList<string> DeclaredDependencies(Assembly testHost, string assemblyName)
    {
        var depsFile = Path.Combine(AppContext.BaseDirectory, $"{testHost.GetName().Name}.deps.json");
        using var deps = JsonDocument.Parse(File.ReadAllText(depsFile));

        var entry = deps.RootElement.GetProperty("targets").EnumerateObject()
            .SelectMany(target => target.Value.EnumerateObject())
            .Single(library => library.Name.StartsWith($"{assemblyName}/", StringComparison.Ordinal));

        return entry.Value.TryGetProperty("dependencies", out var dependencies)
            ? dependencies.EnumerateObject()
                .Select(dependency => dependency.Name)
                .Order(StringComparer.Ordinal)
                .ToArray()
            : [];
    }

    // Microsoft.Win32.Primitives is part of the framework under another prefix: it holds Win32Exception,
    // which starting a process throws.
    private static bool IsBcl(string assemblyName) =>
        assemblyName is "mscorlib" or "netstandard" or "System" or "Microsoft.Win32.Primitives"
        || assemblyName.StartsWith("System.", StringComparison.Ordinal);
}
