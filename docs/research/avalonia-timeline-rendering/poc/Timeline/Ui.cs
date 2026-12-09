using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TimelinePoc;

/// <summary>Colour roles from docs/dev/designs/13_replay-screen/README.md, as immutable brushes and pens (no per-frame allocation).</summary>
public static class Ui
{
    static ImmutableSolidColorBrush B(string hex, double opacity = 1) => new(Color.Parse(hex), opacity);
    static ImmutablePen P(string hex, double w = 1, double opacity = 1, ImmutableDashStyle? dash = null) => new(B(hex, opacity), w, dash);

    public static readonly IBrush Ground = B("#0f1214"), Surface = B("#14181b"), Surface2 = B("#121619");
    public static readonly IPen Line = P("#242b30");
    public static readonly IBrush Ink = B("#e4e9ec"), Muted = B("#93a0a8");
    public static readonly IBrush Accent = B("#2dd4bf"), OnAccent = B("#04201c");
    public static readonly IPen AccentPen = P("#2dd4bf", 2);
    public static readonly IBrush Death = B("#ff4d4d"), NearDeath = B("#ff9f43");
    public static readonly IPen DeathLine = P("#ff4d4d", 1, 0.7, new ImmutableDashStyle([4, 3], 0));
    public static readonly IBrush Boss = B("#c77dff", 0.22), Trash = B("#7d8b96", 0.22);
    public static readonly IPen BossEdge = P("#c77dff", 2), TrashEdge = P("#7d8b96", 2);
    public static readonly IBrush Spike = B("#ff4d4d", 0.08), SpikeChip = B("#ff4d4d", 0.85);
    public static readonly IPen LustHatch = P("#ffd24a", 1, 0.18), LustEdge = P("#ffd24a", 1, 0.8, new ImmutableDashStyle([3, 3], 0));
    public static readonly IBrush LustTag = B("#2b2410"), LustInk = B("#ffd24a");
    public static readonly IBrush DebuffBar = B("#c0444a"), CastTick = B("#7fa6b8");
    public static readonly IPen ManaPen = P("#4f8fe0", 1.5);
    public static readonly IBrush White = B("#ffffff");

    public static IPen Border(Cat c) => s_border[(int)c];
    public static IBrush Fill(Cat c) => s_fill[(int)c];

    static readonly string[] s_hex =
    [
        "#93a0a8", // None
        "#6fcf75", // Healing
        "#f2b84b", // Personal
        "#4fc3f7", // External
        "#b39ddb", // Dispel
        "#ef8a5a", // Interrupt
        "#9ad1ff", // Raid
        "#ff8a3d", // Enemy (trash Enemy ability)
        "#c77dff", // Boss
        "#7d8b96", // Trash
        "#c0444a", // Debuff
        "#7fa6b8", // Cast
    ];
    static readonly IPen[] s_border = s_hex.Select(h => (IPen)P(h, 1.5)).ToArray();
    static readonly IBrush[] s_fill = s_hex.Select(h => (IBrush)B(h)).ToArray();

    public static readonly Typeface Font = new("fonts:Inter#Inter");
    public static readonly Typeface FontBold = new("fonts:Inter#Inter", FontStyle.Normal, FontWeight.SemiBold);
}
