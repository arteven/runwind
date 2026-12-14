using System.Text;
using Runwind.Core.GameData;

namespace Runwind.Testing;

/// <summary>A game-data source that serves the files it is given, as the DB2 one, the OmniCD one, the boss mods' one or MDT's.</summary>
public sealed class InMemoryGameDataSource(GameDataSourceId? id = null) : IGameDataSource
{
    public GameDataSourceId Id { get; } = id ?? GameDataSourceId.Db2;

    /// <summary>The version that is out now.</summary>
    public string Version { get; set; } = id == GameDataSourceId.OmniCd ? "2.8.35.1"
        : id == GameDataSourceId.BossMods ? "v430.1 / v12.1.31"
        : id == GameDataSourceId.Mdt ? "6.3.35"
        : "12.1.7.71423";

    /// <summary>The files of that version, by name.</summary>
    public IReadOnlyDictionary<string, string> Files { get; set; } = new Dictionary<string, string>();

    /// <summary>While set, nothing is reached and this is why.</summary>
    public string? Offline { get; set; }

    /// <summary>While set, asking which version is out throws this.</summary>
    public Exception? Failure { get; set; }

    /// <summary>While set, a download waits for it once it has told <see cref="ProgressAtGate"/>.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public double ProgressAtGate { get; set; }

    /// <summary>How often the version was asked for.</summary>
    public int ReleaseRequests { get; private set; }

    /// <summary>The versions downloaded, oldest first.</summary>
    public List<string> Downloads { get; } = [];

    public Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken)
    {
        ReleaseRequests++;
        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.FromResult<GameDataRelease>(Offline is { } reason
            ? new GameDataRelease.Unavailable(reason)
            : new GameDataRelease.Fetched(Encoding.UTF8.GetBytes(Release())));
    }

    // As the source's own host answers: wago.tools' latest build, GitHub's latest release with its assets, and for the boss
    // mods the two releases they come from.
    private string Release()
    {
        if (Id == GameDataSourceId.BossMods)
        {
            var versions = Version.Split(" / ");
            return $"[{{\"assets\":[{{\"name\":\"BigWigs-{versions[0]}.zip\"}}]}},{{\"assets\":[{{\"name\":\"LittleWigs-{versions[^1]}.zip\"}}]}}]";
        }

        if (Id == GameDataSourceId.Mdt)
        {
            return $"{{\"tag_name\":\"{Version}\",\"assets\":[{{\"name\":\"MythicDungeonTools-{Version}.zip\"}}]}}";
        }

        return Id == GameDataSourceId.OmniCd
            ? $"{{\"tag_name\":\"v2026.12.13.07.19\",\"assets\":[{{\"name\":\"omnicd-v{Version}.-bc.zip\"}},{{\"name\":\"omnicd-v{Version}.zip\"}}]}}"
            : $"{{\"wow\":{{\"product\":\"wow\",\"version\":\"{Version}\"}}}}";
    }

    public async Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        if (Gate is { } gate)
        {
            progress.Report(ProgressAtGate);
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (Offline is { } reason)
        {
            return new GameDataDownload.Unavailable(reason);
        }

        Downloads.Add(version);
        return new GameDataDownload.Downloaded(new InMemoryGameDataFiles(Files));
    }
}
