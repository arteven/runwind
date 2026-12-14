using Runwind.Core.Tools;

namespace Runwind.ViewModels;

/// <summary>What a tool that can't be used is called on screen.</summary>
internal static class ToolText
{
    /// <summary>"yt-dlp not found", or "yt-dlp too old": what Footage that needs it says.</summary>
    public static string Problem(ToolProblem problem) => $"{problem.Tool.Name()} {(problem.TooOld ? "too old" : "not found")}";
}
