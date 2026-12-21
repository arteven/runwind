# A Log locator names its Warcraft Logs report and fight

A **Run** keeps a **Log locator** in `run.json`, and the locator, the Log request types and the Log folder name use Warcraft Logs' own words: `LogLocator.WarcraftLogs(ReportCode, Fight)`, `WarcraftLogsRequest.ReportFights`, `WarcraftLogsRequest.FightHeader`, and `log/<report>-<fight>/`. This is a deliberate exception to the domain-language rule that keeps third-party vocabulary inside the parser and adapter, and to the _Avoid_ words **Report** and **Fight**.

Why: the locator is a **Log**'s address, and a Warcraft Logs address is exactly a report code plus a fight id. Hiding them behind other words would make the saved `run.json`, the folder on disk and the host's own URL disagree, and a reader going from one to the other would have to translate. The words stay out of everything that isn't an address or a request to the host: matching, the **Run**'s summary, the ViewModels and the UI say **Log** and **Pull**.

The request types and the source seam are Warcraft Logs' own: `WarcraftLogsRequest` and `IWarcraftLogsLogSource`. A second Log host would add its own locator case and its own request type.

**Split, December 2026:** `LogRequest` was split when a local Log (a slice of the player's own combat log, never downloaded) was planned. The Warcraft Logs requests are now `WarcraftLogsRequest` and the source seam is `IWarcraftLogsLogSource`, in `Runwind.Core.WarcraftLogs`. A Log that is never downloaded needs neither a source nor a request, so it can be added without touching them. `LogRegistry` handles the Warcraft Logs and the local kind (a slice the Recorder kept in the Run's folder); its download is the Warcraft Logs one. Warcraft Logs downloads behave as before.

## Considered Options

- **Rename to Run, Pull and Log words** (`LogLocator.WarcraftLogs(Code, Attempt)`): consistent with the glossary, but it adds a translation between what the file says and what the host's link says, for no behaviour.
- **Hide the request types in the adapter** (`IWarcraftLogsLogSource.FetchAsync(locator, part)`): would keep the seam host-neutral, but Core's download decides which requests to make and in what order, so the request cases belong to Core.
