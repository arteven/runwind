using Xunit.v3;

namespace Runwind.Core.Tests;

// Test-selection conventions. A test opts in by tagging itself; the mise tasks and CI filter on
// the traits below (see `mise.toml`):
//
//   [Live]         Category=Live    Hits Raider.IO, WCL or yt-dlp. Only `mise run test:live`; never in CI.
//   [Native]       Native=true      Loads libmpv. Excluded on Windows.
//   [GoldenImage]  Category=Golden  Compares rendered images. Linux only. Failing tests write expected,
//                                   actual and diff PNGs to `artifacts/golden-failures/`; CI uploads them.
//
// They stay here: `tests/Testing` may reference only Core, so it can't take the xUnit reference they need.
// Another test project that needs them gets its own copy until the owner decides otherwise.

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LiveAttribute : Attribute, ITraitAttribute
{
    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new("Category", "Live")];
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class NativeAttribute : Attribute, ITraitAttribute
{
    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new("Native", "true")];
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class GoldenImageAttribute : Attribute, ITraitAttribute
{
    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new("Category", "Golden")];
}
