using Xunit.v3;

namespace Runwind;

// Test-selection conventions. A test opts in by tagging itself; the mise tasks and CI filter on
// the traits below (see `mise.toml`):
//
//   [Live]         Category=Live    Hits Raider.IO, WCL or yt-dlp. Only `mise run test:live`; never in CI.
//   [Native]       Native=true      Needs a native library or tool (libmpv, ffmpeg). Excluded on Windows.
//   [Desktop]      Category=Desktop Drives the real gpu-screen-recorder on the owner's desktop, with a window picker and a person
//                                   at the keyboard. Only `mise run test:desktop`; never in CI or the sandbox.
//   [Local]        Category=Local   Reads files only this machine has (the gitignored `artifacts/`). Skips itself when they're
//                                   absent, which they always are in CI.
//   [GoldenImage]  Category=Golden  Compares rendered images. Linux only. Failing tests write expected,
//                                   actual and diff PNGs to `artifacts/golden-failures/`; CI uploads them.
//
// This one file is compiled into every `tests/*.Tests` project (`tests/Directory.Build.props`).
// It can't live in `tests/Testing`, which may reference only Core and so can't take the xUnit
// reference these need.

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

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LocalAttribute : Attribute, ITraitAttribute
{
    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new("Category", "Local")];
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class DesktopAttribute : Attribute, ITraitAttribute
{
    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new("Category", "Desktop")];
}
