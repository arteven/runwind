using System.Text;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>
/// A Run facts reader whose Runs keep their facts the way no Raider.IO Run does: in two raw files, <see cref="ResponseFileName"/>
/// (what the origin answered with) and <see cref="NoteFileName"/>. It handles the Raider.IO origins of one
/// <see cref="Season"/> only, so that a registry holds it beside <see cref="RaiderIoRunFactsReader"/> and has a reason to choose.
/// </summary>
public sealed class InMemoryRunFactsReader(string season = InMemoryRunFactsReader.DefaultSeason) : IRunFactsReader
{
    public const string DefaultSeason = "season-in-memory";
    public const string ResponseFileName = "memory-response.json";
    public const string NoteFileName = "memory-note.txt";

    public string Season { get; } = season;

    public bool Handles(RunOrigin origin) => origin is RunOrigin.RaiderIo raiderIo && raiderIo.Season == Season;

    public IReadOnlyList<string> RawFileNames(RunOrigin origin) => [ResponseFileName, NoteFileName];

    public IReadOnlyList<RawFile> RawFilesFrom(RunOrigin origin, byte[] response) =>
        [new RawFile(ResponseFileName, response), new RawFile(NoteFileName, Encoding.UTF8.GetBytes($"kept for {origin}"))];

    public RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files)
    {
        if (origin is not RunOrigin.RaiderIo raiderIo)
        {
            throw new ArgumentException($"Not a Raider.IO origin: {origin}.", nameof(origin));
        }

        var response = files.FirstOrDefault(file => file.Name == ResponseFileName);
        return files.Any(file => file.Name == NoteFileName) && response is not null
            ? RaiderIoRunParser.Parse(raiderIo, response.Body)
            : new RunFactsResult.Unreadable("The in-memory Run's files are missing");
    }
}
