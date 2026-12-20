namespace Runwind.Core.Runs;

/// <summary>Reads the facts of a Run opened from Raider.IO: they are all in its snapshot.</summary>
public sealed class RaiderIoRunFactsReader : IRunFactsReader
{
    /// <summary>What the Raider.IO snapshot, the raw body of the run-details call, is called in a Run.</summary>
    public const string SnapshotFileName = "rio.json";

    public bool Handles(RunOrigin origin) => origin is RunOrigin.RaiderIo;

    public IReadOnlyList<string> RawFileNames(RunOrigin origin) => [SnapshotFileName];

    public IReadOnlyList<RawFile> RawFilesFrom(RunOrigin origin, byte[] response) => [new RawFile(SnapshotFileName, response)];

    public RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files)
    {
        if (origin is not RunOrigin.RaiderIo raiderIo)
        {
            throw new ArgumentException($"Not a Raider.IO origin: {origin}.", nameof(origin));
        }

        var snapshot = files.FirstOrDefault(file => file.Name == SnapshotFileName);
        return snapshot is null
            ? new RunFactsResult.Unreadable("The Raider.IO snapshot is missing")
            : RaiderIoRunParser.Parse(raiderIo, snapshot.Body);
    }
}
