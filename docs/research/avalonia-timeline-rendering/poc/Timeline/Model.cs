namespace TimelinePoc;

// Stand-in for what the timeline providers from #14 hand the view: rows of generic marks and spans.
// No domain logic here: the control only draws what it gets.

public enum MarkKind : byte { Icon, Bar, Tick, Death, NearDeath, Pull, Spike }

public enum Cat : byte { None, Healing, Personal, External, Dispel, Interrupt, Raid, Enemy, Boss, Trash, Debuff, Cast }

/// <summary>One mark. Times are ms on the Run's timeline; End == Start for instants.</summary>
public readonly record struct Mark(int Start, int End, MarkKind Kind, Cat Cat, ushort Icon, int Id);

public sealed class Row
{
    public required string Label { get; init; }
    public string? Sub { get; init; }
    public double Height { get; init; } = 16;
    public bool LaneHeader { get; init; }
    public Mark[] Marks { get; private set; } = [];
    public (int T, float V)[]? Series { get; init; }
    /// <summary>Longest mark, so a window query can start early enough to catch spans that began before it.</summary>
    public int MaxLength { get; private set; }

    public Row WithMarks(IEnumerable<Mark> marks)
    {
        Marks = marks.OrderBy(m => m.Start).ToArray();
        MaxLength = Marks.Length == 0 ? 0 : Marks.Max(m => m.End - m.Start);
        return this;
    }

    /// <summary>Virtualisation by time window: index range of marks that can intersect [t0, t1]. O(log n).</summary>
    public (int From, int To) Visible(double t0, double t1)
    {
        var from = LowerBound(Marks, (int)Math.Floor(t0) - MaxLength);
        var to = LowerBound(Marks, (int)Math.Ceiling(t1) + 1);
        return (from, to);
    }

    static int LowerBound(Mark[] a, int start)
    {
        int lo = 0, hi = a.Length;
        while (lo < hi) { var mid = (lo + hi) >> 1; if (a[mid].Start < start) lo = mid + 1; else hi = mid; }
        return lo;
    }
}

public sealed class TimelineModel
{
    public required int DurationMs { get; init; }
    public required Row[] Rows { get; init; }
    public required (int Start, int End)[] Lust { get; init; }
    public required int[] Deaths { get; init; }
    public required (int Start, int End)[] Spikes { get; init; }
    public int MarkCount => Rows.Sum(r => r.Marks.Length + (r.Series?.Length ?? 0)) + Spikes.Length + Lust.Length;

    public string Tooltip(Row row, Mark m) =>
        $"{row.Label}{(row.Sub is null ? "" : " · " + row.Sub)}\nSpell #{m.Icon} ({m.Cat}) at {Fmt(m.Start)}" +
        (m.End > m.Start ? $"\nfor {(m.End - m.Start) / 1000.0:0.0} s" : "");

    public static string Fmt(double ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}";
    }
}

/// <summary>
/// Synthetic Run with the mark counts of sample Run A (Den of Nalorakk +24, 27:56, 12 Pulls), from the
/// tracked-player-lanes prototype data. Names are fake. density scales every count (5 ≈ every row of every player).
/// </summary>
public static class Synthetic
{
    public const int DurationMs = 1_676_419;

    public static TimelineModel Create(double density = 1, int seed = 7)
    {
        var rng = new Random(seed);
        int N(int n) => (int)Math.Round(n * density);

        // 12 Pulls, bosses at 4, 8, 12 (in Run A the boss Pulls are the long ones).
        var pulls = new List<(int S, int E, bool Boss)>();
        var t = 20_000;
        for (var i = 1; i <= 12; i++)
        {
            var boss = i % 4 == 0;
            var len = boss ? rng.Next(150_000, 200_000) : rng.Next(60_000, 110_000);
            pulls.Add((t, Math.Min(t + len, DurationMs - 5_000), boss));
            t += len + rng.Next(8_000, 25_000);
        }
        var scale = (DurationMs - 30_000) / (double)pulls[^1].E;
        pulls = pulls.Select(p => ((int)(p.S * scale), (int)(p.E * scale), p.Boss)).ToList();

        int InPull()
        {
            if (rng.NextDouble() < 0.15) return rng.Next(0, DurationMs);
            var p = pulls[rng.Next(pulls.Count)];
            return rng.Next(p.S, p.E);
        }
        IEnumerable<Mark> Icons(int n, Cat cat, int minDur, int maxDur, int iconBase) =>
            Enumerable.Range(0, n).Select(i =>
            {
                var s = InPull();
                var d = maxDur == 0 ? 0 : rng.Next(minDur, maxDur);
                return new Mark(s, s + d, MarkKind.Icon, cat, (ushort)(iconBase + rng.Next(8)), i);
            });
        IEnumerable<Mark> Bars(int n, Cat cat, int minDur, int maxDur) =>
            Enumerable.Range(0, n).Select(i => { var s = InPull(); return new Mark(s, s + rng.Next(minDur, maxDur), MarkKind.Bar, cat, (ushort)rng.Next(64), i); });
        IEnumerable<Mark> Ticks(int n) =>
            Enumerable.Range(0, n).Select(i => { var s = InPull(); return new Mark(s, s, MarkKind.Tick, Cat.Cast, (ushort)rng.Next(64), i); });

        var deaths = new[] { 609_800, 1_404_000 };
        var lust = new[] { (702_000, 742_000), (pulls[10].S + 1_000, pulls[10].S + 41_000) };
        var spikes = Enumerable.Range(0, N(27)).Select(_ => { var s = InPull(); return (s, s + rng.Next(3_000, 9_000)); })
            .OrderBy(x => x.Item1).ToArray();

        var mana = new List<(int, float)>();
        float m = 1;
        for (var i = 0; i < N(833); i++)
        {
            m = Math.Clamp(m + (float)(rng.NextDouble() - 0.52) * 0.06f, 0.05f, 1);
            mana.Add(((int)(i * (double)DurationMs / N(833)), m));
        }

        var rows = new List<Row>
        {
            new Row { Label = "", Height = 24 }.WithMarks(spikes.Select((s, i) => new Mark(s.Item1, s.Item2, MarkKind.Spike, Cat.None, 0, i))),
            new Row { Label = "Pulls", Height = 18 }.WithMarks(pulls.Select((p, i) => new Mark(p.S, p.E, MarkKind.Pull, p.Boss ? Cat.Boss : Cat.Trash, 0, i))),
            new Row { Label = "Enemy abilities", Sub = "Dangerous only", Height = 34 }.WithMarks(Icons(N(769), Cat.Enemy, 0, 0, 0)),
            new Row { Label = "Tank1", Sub = "Tank", Height = 26, LaneHeader = true }.WithMarks(Icons(N(250), Cat.Personal, 4_000, 12_000, 8)),
            new Row { Label = "Healer1", Sub = "Healer", Height = 26, LaneHeader = true }.WithMarks(
                deaths.Select((d, i) => new Mark(d, d, MarkKind.Death, Cat.None, 0, i))
                    .Concat(Enumerable.Range(0, N(8)).Select(i => { var s = InPull(); return new Mark(s, s, MarkKind.NearDeath, Cat.None, 0, i); }))),
            new Row { Label = "Healing & raid CDs" }.WithMarks(Icons(N(60), Cat.Healing, 0, 0, 16).Concat(Icons(N(10), Cat.Raid, 6_000, 10_000, 24))),
            new Row { Label = "Defensives" }.WithMarks(Icons(N(10), Cat.Personal, 8_000, 12_000, 32)),
            new Row { Label = "Externals" }.WithMarks(Icons(N(14), Cat.External, 8_000, 12_000, 40)),
            new Row { Label = "Dispels & interrupts" }.WithMarks(Icons(N(20), Cat.Dispel, 0, 0, 48).Concat(Icons(N(10), Cat.Interrupt, 0, 0, 56))),
            new Row { Label = "Debuffs" }.WithMarks(Bars(N(66), Cat.Debuff, 3_000, 14_000)),
            new Row { Label = "Casts" }.WithMarks(Ticks(N(1031))),
            new Row { Label = "Mana", Series = mana.ToArray() }.WithMarks([]),
            new Row { Label = "Dps1", Sub = "DPS", Height = 24, LaneHeader = true }.WithMarks(Icons(N(109), Cat.Personal, 4_000, 10_000, 8)),
            new Row { Label = "Dps2", Sub = "DPS", Height = 24, LaneHeader = true }.WithMarks(Icons(N(67), Cat.Personal, 4_000, 10_000, 8)),
            new Row { Label = "Dps3", Sub = "DPS", Height = 24, LaneHeader = true }.WithMarks(Icons(N(51), Cat.Personal, 4_000, 10_000, 8)),
        };
        return new TimelineModel { DurationMs = DurationMs, Rows = rows.ToArray(), Lust = lust, Deaths = deaths, Spikes = spikes };
    }
}
