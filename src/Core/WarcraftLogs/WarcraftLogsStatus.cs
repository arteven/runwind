namespace Runwind.Core.WarcraftLogs;

/// <summary>How the Warcraft Logs connection stands, as the status bar and Settings show it.</summary>
public abstract record WarcraftLogsStatus
{
    private WarcraftLogsStatus() { }

    /// <summary>No client saved.</summary>
    public sealed record NotConnected : WarcraftLogsStatus;

    /// <summary>Asking Warcraft Logs about the client.</summary>
    public sealed record Checking : WarcraftLogsStatus;

    public sealed record Connected : WarcraftLogsStatus;

    /// <summary>Warcraft Logs refuses the saved client.</summary>
    public sealed record Rejected(string Reason) : WarcraftLogsStatus;

    /// <summary>The saved client could not be checked: Warcraft Logs didn't answer.</summary>
    public sealed record Unavailable(string Reason) : WarcraftLogsStatus;
}

/// <summary>What happened when the user asked to connect with a client.</summary>
public abstract record ConnectOutcome
{
    private ConnectOutcome() { }

    public sealed record Connected : ConnectOutcome;

    public sealed record Rejected(string Reason) : ConnectOutcome;

    public sealed record Unavailable(string Reason) : ConnectOutcome;

    /// <summary>Something unexpected went wrong. The log has the detail.</summary>
    public sealed record Failed(string Reason) : ConnectOutcome;

    /// <summary>The client is valid but could not be saved, so nothing changed.</summary>
    public sealed record SaveFailed(string Reason) : ConnectOutcome;
}
