using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Runwind.App.Controls;
using Runwind.App.Controls.Timeline;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Recording;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Testing;
using Runwind.ViewModels;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;

namespace Runwind.App.Snapshots;

/// <summary>
/// A named design-data state: how to bring a <see cref="SnapshotScene"/> to the screen a design
/// board draws. <see cref="Arrange"/> runs before the window is shown. <see cref="Interact"/> runs
/// once it is on screen, for what needs a laid-out window: an open popover, a hover. A state is the
/// main window unless <see cref="Capture"/> names another, such as the video window.
/// </summary>
public sealed record SnapshotState(
    string Name,
    string Description,
    Func<SnapshotScene, Task> Arrange,
    Func<SnapshotScene, Task>? Interact = null,
    Func<SnapshotScene, Avalonia.Controls.Window>? Capture = null)
{
    /// <summary>
    /// Every state, in the order they are listed. A new state is one entry here, plus its golden
    /// (docs/dev/snapshots.md).
    /// </summary>
    public static IReadOnlyList<SnapshotState> All { get; } =
    [
        new("first-run",
            "First launch: the empty Library with the Connect Warcraft Logs form, the game data downloading behind the ring on the status icon",
            async scene =>
            {
                scene.HoldFirstDownload();
                await scene.Shell.StartAsync(CancellationToken.None);
            }),

        new("credentials-rejected",
            "First run after Connect: Warcraft Logs refused the client, one red line under the form",
            async scene =>
            {
                await scene.Shell.StartAsync(CancellationToken.None);
                var form = scene.Shell.Library.ConnectForm;
                form.ClientId = SnapshotScene.RejectedClient.ClientId;
                form.ClientSecret = SnapshotScene.RejectedClient.ClientSecret;
                await form.ConnectCommand.ExecuteAsync(null);
            }),

        new("library",
            "A connected, empty Library",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
            }),

        // Variant F of the recorder screens, "off": the record dot is muted, and nothing else of the recorder shows.
        new("recorder-off",
            "The Library with Auto-record off: the record dot at the left of the gear is muted, and nothing else of the recorder shows (the board's off state)",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
            },
            OpenStatus),

        new("recorder-on",
            "The Library with Auto-record on: the record dot is teal, its tooltip \"Auto-record on\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Button>().First(button => button.Name == "AutoRecord"))),

        // Variant F, "settings": Recording is the first category.
        new("recorder-settings",
            "Settings → Recording with Auto-record on: the recordings folder with Open folder and Change…, and the three times",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            }),

        // Rolling storage: the cap and the floor, each with what the pruner found beside it.
        new("recorder-settings-storage",
            "Settings → Recording with the pruner's findings: Size cap 100 GB with \"63 GB used\", Free-space floor 10 GB with \"412 GB free\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Storage = new RecorderStorage(63_400_000_000, StorageLimits.Default, 412_300_000_000, FloorUnmet: false);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            }),

        new("recorder-settings-storage-error",
            "Settings → Recording after a floor under 2 GB was typed: the red line says why it is refused and the box shows the floor in use",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Storage = new RecorderStorage(63_400_000_000, StorageLimits.Default, 412_300_000_000, FloorUnmet: false);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
                scene.Shell.Settings.Recording.FreeSpaceFloorGb = 1;
                await scene.Shell.Settings.Recording.SaveTask;
            }),

        // Video and audio settings: the six lines after the free-space floor, then the muted "Applies from the next key".
        new("recorder-settings-video-audio",
            "Settings → Recording with 1080p, 30 fps, HEVC, Very high, World of Warcraft only and the microphone on: the six video and audio lines with the background-silence hint under the sound line",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(
                    AutoRecord: true, Resolution: nameof(CaptureResolution.P1080), FrameRate: 30, Codec: nameof(VideoCodec.Hevc), Quality: nameof(CaptureQuality.VeryHigh),
                    SoundFrom: nameof(SoundSource.WorldOfWarcraft), Microphone: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            }),

        new("recorder-settings-video-audio-end",
            "Settings → Recording scrolled down: Microphone, the muted \"Applies from the next key\", the three times and Your characters, with the defaults",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            scene =>
            {
                var sections = scene.Window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "Sections");
                sections.Offset = new Vector(0, 240);
                SnapshotInput.Settle();
                return Task.CompletedTask;
            }),

        new("recorder-settings-codec-needs-tool",
            "Settings → Recording with no gpu-screen-recorder: Codec shows H.264, disabled, with the tooltip \"Needs gpu-screen-recorder\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.GpuScreenRecorder.Installed = new ToolState.Missing("gpu-screen-recorder is not on PATH.");
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<ComboBox>().Single(box => box.Name == "Codec"))),

        // Story 54: Pookiexo is Your character because a recorded Run says so; Brannox was added by hand.
        new("recorder-settings-your-characters",
            "Settings → Recording with two recorded Runs and Brannox added by hand: Your characters reads \"Pookiexo, Brannox\" with Add… after it",
            async scene =>
            {
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, YourCharacters: ["Brannox"]);
                await LibraryWithRecordedRunsAsync(scene);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            }),

        new("recorder-settings-add-character",
            "Settings → Recording after Add…: a field for the character's name, with Add and Cancel, beside Your characters",
            async scene =>
            {
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, YourCharacters: ["Brannox"]);
                await LibraryWithRecordedRunsAsync(scene);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
                scene.Shell.Settings.Recording.BeginAddCharacterCommand.Execute(null);
            }),

        new("recorder-settings-folder-error",
            "Settings → Recording when the recordings folder can't be written: a red \"Can't write to ~/Videos/Runwind\" under the folder line, with Change… on it",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                scene.RecordingsFolder.Unwritable.Add(SnapshotScene.DefaultRecordingsFolder);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
                await scene.Shell.Settings.Recording.CheckTask;
            }),

        new("library-runs",
            "A connected Library with three Runs opened from Raider.IO links, the last opened on top and selected",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
            }),

        // Outcomes a Raider.IO Run never has: Abandoned and Unknown show muted, Unknown as a "?" with its reason in a tooltip.
        new("library-outcomes",
            "The Library with an Abandoned Run and a Run of Unknown Outcome (a grey ?) below the three Raider.IO Runs",
            LibraryWithOtherOutcomesAsync),

        new("library-outcome-unknown-hover",
            "The pointer on the ? of a Run of Unknown Outcome: its tooltip gives the reason",
            LibraryWithOtherOutcomesAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "?"))),

        // A recorded Run has no Region, no timer and no upgrades: Clear stands alone, the Outcome is plain text, and its Footage reads "Recorded".
        // A Recording is Temporary, with a muted hourglass, until it is Saved.
        new("library-recorded-runs",
            "The Library with two recorded Runs, a timed Voidscar Arena (Saved) and an abandoned Murder Row (Temporary), below the three Raider.IO Runs: no timer beside Clear, Outcome as plain text, Footage \"Recorded\", with the muted hourglass on the Temporary one",
            LibraryWithRecordedRunsAsync),

        // Story 51 to 52 and 88: the Footage cell of a Temporary Recording, a Saved one and a Run with no video.
        new("library-temporary-saved-no-video",
            "The Library with its three kinds of recorded Footage: \"Recorded\" with a muted hourglass while Temporary (Murder Row), plain \"Recorded\" once Saved (Voidscar Arena), and \"No video\" for a key that was only logged (Den of Nalorakk)",
            LibraryWithTemporarySavedAndNoVideoAsync),

        new("library-temporary-hover",
            "The pointer on the Footage of the Temporary Murder Row: the tooltip \"Temporary · deleted with its Run when space runs out\", and Save with Open on its hovered row",
            LibraryWithTemporarySavedAndNoVideoAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => FootageCellOf(window, cell => cell.IsTemporary))),

        new("library-no-video-hover",
            "The pointer on \"No video\": the tooltip gives the reason, \"Screen capture didn't start\"",
            LibraryWithTemporarySavedAndNoVideoAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => FootageCellOf(window, cell => cell.Platform == "No video"))),

        // Capture that stopped or stalled mid-key (story 87): the video is kept up to there, the Footage reads "Recorded" with a warning mark.
        new("library-partial-video",
            "The Library with a Run whose video stops before the key does: Voidscar Arena reads \"Recorded\" with an amber warning mark after it, beside a Temporary Run with its hourglass",
            LibraryWithPartialVideoAsync),

        new("library-partial-video-hover",
            "The pointer on the warning mark's Footage: the tooltip \"Video stops at 12:40 · capture stopped\"",
            LibraryWithPartialVideoAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => FootageCellOf(window, cell => cell.IsPartial))),

        // Story 53: the person column. Every recorded Run has the icon, and so has a Raider.IO Run with one of Your characters in its party.
        new("library-your-runs",
            "The Library with the person column: a muted person icon on both recorded Runs and on a Raider.IO Run that Pookiexo (a recorded Run's character) healed; none on the other three",
            LibraryWithYourRunsAsync),

        new("library-your-runs-hover",
            "The pointer on a person icon: its tooltip reads \"You played · Pookiexo\"",
            LibraryWithYourRunsAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Border>().Last(border => border.Name == "YouIcon" && border.IsEffectivelyVisible))),

        // Variant F, "recording": the red dot replaces the status icon and the recording row tops the Library.
        new("recorder-recording",
            "A key is recording: the blinking red dot (still here) replaces the status icon, and the recording row tops the Library with \"● Recording\" and no Open or ⋯",
            LibraryWhileRecordingAsync),

        new("recorder-recording-tooltip",
            "The pointer on the red dot: \"Recording · Voidscar Arena +16\" with the elapsed time under it",
            LibraryWhileRecordingAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Border>().First(border => border.Name == "RecordingIndicator" && border.IsEffectivelyVisible))),

        // Capture that didn't start: during a key the error icon replaces the dot and the recording row reads "Log only".
        new("recorder-log-only",
            "A key is recorded with no video: the red error icon replaces the dot, and the recording row tops the Library with \"Log only\" and no dot",
            LibraryWhileLogOnlyAsync),

        new("recorder-log-only-tooltip",
            "The pointer on the error icon during a key with no video: \"Not recording video · Voidscar Arena +16\" with the elapsed time under it",
            LibraryWhileLogOnlyAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Border>().First(border => border.Name == "LogOnlyIndicator" && border.IsEffectivelyVisible))),

        // Capture that stopped mid-key: the Log goes on, so the key is still recorded, but the error icon replaces the dot.
        new("recorder-video-stopped",
            "A key's capture stopped mid-key: the red error icon replaces the dot, and the recording row still tops the Library with \"Recording\"",
            LibraryWhileVideoStoppedAsync),

        new("recorder-video-stopped-tooltip",
            "The pointer on the error icon after capture stopped mid-key: \"Not recording video · Voidscar Arena +16\" with the elapsed time under it",
            LibraryWhileVideoStoppedAsync,
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Border>().First(border => border.Name == "LogOnlyIndicator" && border.IsEffectivelyVisible))),

        // Variant F, "close-confirm": × asks first while a key records.
        new("recorder-close-confirm",
            "The window closed while a key records: \"A key is recording. Stop it and quit?\" over the dimmed Library, with Cancel and Stop and quit",
            async scene =>
            {
                await LibraryWhileRecordingAsync(scene);
                scene.Shell.RequestQuit();
            }),

        new("library-filtered",
            "The Library with \"blinding\" typed in the filter: only the matching Run, and the count in the title follows",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
                scene.Shell.Library.Filter = "blinding";
            }),

        new("library-filter-no-match",
            "The Library with a filter that matches no Run: an empty table with a quiet note",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
                scene.Shell.Library.Filter = "nowhere";
            }),

        new("open-error",
            "The paste field after Open on a link Raider.IO doesn't know: one red line under the bar, no Run",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
                scene.Shell.Library.Link = "https://raiderio.com/mythic-plus-runs/season-design-1/9999-24-nowhere";
                await scene.Shell.Library.OpenCommand.ExecuteAsync(null);
            }),

        new("open-run-log-strip",
            "A Raider.IO link typed: the optional Warcraft Logs link strip shows under the bar",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(2);
                scene.Shell.Library.Link = SnapshotScene.DesignRuns[0].Link;
            }),

        // The Log's request stops at the third, so the line shows "Downloading 3 of 11" and the ring.
        new("opening-log",
            "A Run just opened with both links: the top row with its Log status line, a ring and the download part-way",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                scene.LogSource.Gate = new TaskCompletionSource().Task;
                scene.LogSource.RequestsBeforeGate = 2;
                _ = scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            }),

        // The board's Opening: the checks and the Log's third request never answer.
        new("opening",
            "A Run just opened with both links: under the top row a line for the Log and one per Footage being checked, Open off",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Resolver.CheckGate = new TaskCompletionSource().Task;
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                scene.LogSource.Gate = new TaskCompletionSource().Task;
                scene.LogSource.RequestsBeforeGate = 2;
                _ = scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            }),

        // Opening as amended: what checked out has gone, what can't play stays, and Open is teal.
        new("opening-footage-unavailable",
            "A Run opened with its Log in and one Footage removed: only that Footage's line under the row, its reason open, Open teal and the name struck through in the Footage column",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Resolver.Set(new FootageLocator.Twitch(SnapshotScene.RemovedVideo), new FootageResolution.Unavailable("the video was removed"));
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            },
            scene => SnapshotInput.HoverAsync(
                scene.Window,
                window => window.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("footageProblem") && border.IsEffectivelyVisible))),

        // The board's ToolMissing: yt-dlp is not found, so each Footage line says so and offers Set path, the status popover open.
        new("tool-missing",
            "A Run opened with its Log in while yt-dlp is not found: each Footage line says \"yt-dlp not found\" with Set path, and the status popover is open with yt-dlp red and the status icon red",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.YtDlp.Installed = new ToolState.Missing("yt-dlp is not on PATH.");
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            },
            OpenStatus),

        new("tool-missing-deno",
            "A Run opened with its Log in while Deno is missing: only the YouTube line says \"Deno not found\" with Set path, the Twitch lines have gone",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Deno.Installed = new ToolState.Missing("deno is not on PATH.");
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            }),

        // The board's Library: the problem line is not kept, the strike-through in the column is.
        new("library-footage-unavailable",
            "The Library after a removed Footage was found and the Library left: no line under the row, the name struck through in the Footage column",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Resolver.Set(new FootageLocator.Twitch(SnapshotScene.RemovedVideo), new FootageResolution.Unavailable("the video was removed"));
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunsAsync();
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
                scene.Shell.Settings.BackCommand.Execute(null);
            }),

        // The board's RateLimited: the budget runs out part-way; the download waits and resumes by itself.
        new("log-rate-limited",
            "A Run opened with its Log while the Warcraft Logs points run out: the Log's line turns amber with the time it resumes, and the status bar icon is amber",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                scene.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(32));
                _ = scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            }),

        new("log-private",
            "A Run opened with a private Log's link: the Run is kept without a Log, with a red line under its row",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                scene.LogSource.MakePrivate(SnapshotScene.DesignReportCode);
                await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            }),

        // The board's LogMismatch: a Log of another key. The Run keeps no Log and says everything that differs.
        new("log-mismatch",
            "A Run opened with the link of another key's Log: the Run is kept without a Log, with a red line naming the key level and clear time that differ",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                scene.LogSource.Add(new WarcraftLogsReportJson
                {
                    Code = SnapshotScene.OtherKeyReportCode,
                    Fights = [new WarcraftLogsReportJson.Fight(2, KeystoneLevel: 23, KeystoneTime: 1862000, Zone: SnapshotScene.DesignRuns[0].Dungeon)],
                });
                await scene.OpenDesignRunAsync(0, $"https://www.warcraftlogs.com/reports/{SnapshotScene.OtherKeyReportCode}#fight=2");
            }),

        new("log-mismatch-all",
            "A Log of another dungeon, key level and clear time: the red line names all three and wraps under the row",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                scene.LogSource.Add(new WarcraftLogsReportJson
                {
                    Code = SnapshotScene.OtherKeyReportCode,
                    Fights = [new WarcraftLogsReportJson.Fight(2, KeystoneLevel: 18, KeystoneTime: 2162000, Zone: SnapshotScene.DesignRuns[1].Dungeon)],
                });
                await scene.OpenDesignRunAsync(0, $"https://www.warcraftlogs.com/reports/{SnapshotScene.OtherKeyReportCode}#fight=2");
            }),

        // A report the source doesn't know answers like a deleted one, and like a private one that can't be told apart.
        new("log-unreadable",
            "A Run opened with the link of a Log that can't be read: the Run is kept without a Log, with a red line saying it may be private or deleted",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(0, "https://www.warcraftlogs.com/reports/DeletedReport0001#fight=1");
            }),

        new("log-link-error",
            "A Warcraft Logs link that isn't one: one red line under the strip, no Run created",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(0, "https://example.com/reports/abc");
            }),

        // Open shows teal on the hovered row, and only on a row whose Log is in.
        new("library-open-hover",
            "The Library with the pointer on a Run whose Log is in: Open shows teal at the right end of its row",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(2);
                await scene.OpenDesignRunAsync(1);
                await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            },
            scene =>
            {
                SnapshotInput.MoveMouseOver(scene.Window, window => window.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "Den of Nalorakk +24"));
                return Task.CompletedTask;
            }),

        new("library-row-menu",
            "The Library with the pointer on a Run whose Log is in and its ⋯ menu open: Refresh from Raider.IO, Re-download Log, Replace Log… and, after a hairline, Remove from Library",
            LibraryWithLogAsync,
            async scene =>
            {
                HoverTopRow(scene);
                await OpenFlyoutAsync(scene, RowMenu(scene, 0));
            }),

        // Board LibraryRowMenu: a Run without a Log has nothing to do to one.
        new("library-row-menu-no-log",
            "The Library with the pointer on a Run without a Log and its ⋯ menu open: Refresh from Raider.IO and, after a hairline, Remove from Library",
            LibraryWithLogAsync,
            async scene =>
            {
                await OpenFlyoutAsync(scene, RowMenu(scene, 1));
                SnapshotInput.MoveMouseOver(scene.Window, window => window.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "Blinding Vale +18"));
            }),

        // Board LibraryRemove.
        new("library-remove",
            "Remove from Library asked of a Run: the question over the dimmed Library, with Cancel and Remove",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                scene.Shell.Library.Runs[1].RemoveCommand.Execute(null);
            }),

        new("library-remove-failed",
            "A Run whose folder couldn't be deleted: the question stays up with a red line saying so",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                scene.LibraryStore.RemoveFailure = new IOException("The folder is in use.");
                scene.Shell.Library.Runs[1].RemoveCommand.Execute(null);
                await scene.Shell.RemoveConfirmation!.RemoveCommand.ExecuteAsync(null);
            }),

        new("library-log-redownloading",
            "A Log being downloaded again: a ring in the Log column of the Run's row, its tooltip \"Re-downloading Log\"",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                HoldDownload(scene);
                _ = scene.Shell.Library.Runs[0].RedownloadLogCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "LogIcon"))),

        new("library-log-redownload-failed",
            "A Log that couldn't be downloaded again: a red ! in the Log column with the reason in its tooltip, the old copy kept",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                scene.LogSource.MakePrivate(SnapshotScene.DesignReportCode);
                await scene.Shell.Library.Runs[0].RedownloadLogCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "LogIcon"))),

        new("library-refreshing",
            "A Run being refreshed from Raider.IO: a ring after its Footage, its tooltip \"Refreshing from Raider.IO\"",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                HoldRefresh(scene);
                _ = scene.Shell.Library.Runs[0].RefreshCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "RefreshIcon"))),

        new("library-refresh-failed",
            "A Run Raider.IO now describes as another key than its Log: a red ! after its Footage with what differs in its tooltip, the old snapshot kept",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                ListAsHigherKey(scene);
                await scene.Shell.Library.Runs[0].RefreshCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "RefreshIcon"))),

        new("library-replace-log",
            "Replace Log… chosen on a Run's row: the field for the new link next to the row",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                scene.Shell.Library.Runs[0].ReplaceLogCommand.Execute(null);
            }),

        new("library-replace-log-mismatch",
            "Another key's Log pasted into a row's replace field: the red line under it names what differs, and the field stays",
            async scene =>
            {
                await LibraryWithLogAsync(scene);
                KnowOtherKeyLog(scene);
                var row = scene.Shell.Library.Runs[0];
                row.ReplaceLogCommand.Execute(null);
                row.ReplaceLink = $"https://www.warcraftlogs.com/reports/{SnapshotScene.OtherKeyReportCode}#fight=2";
                await row.ReplaceCommand.ExecuteAsync(null);
            }),

        // The run header's ⋯ menu, the same as the row's.
        new("replay-run-menu",
            "The Replay with the Run's ⋯ menu open at the right end of the run header: Refresh from Raider.IO, Re-download Log, Replace Log… and, after a hairline, Remove from Library",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene => OpenFlyoutAsync(scene, VisibleNamed<Button>(scene, "RunMenu"))),

        new("replay-log-redownloading",
            "A Log being downloaded again with the Replay open: a ring next to ⋯, its tooltip \"Re-downloading Log\", the timeline as it was",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                HoldDownload(scene);
                _ = replay.RedownloadLogCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "LogIcon"))),

        new("replay-log-redownload-failed",
            "A Log that couldn't be downloaded again, with the Replay open: a red ! next to ⋯ with the reason in its tooltip, the timeline as it was",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                scene.LogSource.MakePrivate(SnapshotScene.DesignReportCode);
                await replay.RedownloadLogCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "LogIcon"))),

        new("replay-refreshing",
            "A Run being refreshed from Raider.IO with its Replay open: a ring at the right end of the Footage bar, its tooltip \"Refreshing from Raider.IO\"",
            async scene =>
            {
                var replay = await ReplayWithFootageAsync(scene);
                HoldRefresh(scene);
                _ = replay.RefreshCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "RefreshIcon"))),

        new("replay-refresh-rate-limited",
            "Raider.IO limiting requests during a refresh: the amber clock at the right end of the Footage bar, with when it resumes",
            async scene =>
            {
                var replay = await ReplayWithFootageAsync(scene);
                scene.RunOrigin.Forced = new RunOriginResponse.RateLimited(TimeSpan.FromMinutes(2));
                _ = replay.RefreshCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "RefreshIcon"))),

        new("replay-refresh-failed",
            "A refresh that couldn't reach Raider.IO, with the Replay open: a red ! at the right end of the Footage bar with the reason in its tooltip, the Run as it was",
            async scene =>
            {
                var replay = await ReplayWithFootageAsync(scene);
                scene.RunOrigin.Forced = new RunOriginResponse.Unavailable("Can't reach Raider.IO");
                await replay.RefreshCommand.ExecuteAsync(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Border>(window, "RefreshIcon"))),

        new("replay-replace-log",
            "Replace Log… chosen in the Replay: the field for the new link above the timeline, which stays",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.ReplaceLogCommand.Execute(null);
            }),

        new("replay-replace-log-mismatch",
            "Another key's Log pasted into the replace field: the red line under it names what differs, and the timeline stays",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                KnowOtherKeyLog(scene);
                replay.ReplaceLogCommand.Execute(null);
                replay.AttachLink = $"https://www.warcraftlogs.com/reports/{SnapshotScene.OtherKeyReportCode}#fight=2";
                await replay.AttachCommand.ExecuteAsync(null);
            }),

        // The board's NoFootage, with the view where the Replay opens: at Key start, the playhead on it.
        new("replay",
            "A Run's Replay just opened from the Library, with no Footage: the Pull strip from Key start and the playhead at 0:00",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            }),

        new("replay-playhead",
            "The Replay with the playhead at 10:02.4, the view paged to hold it",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            }),

        // The ring shows only after the build has taken over 300 ms, so the state waits that long for real.
        new("replay-loading",
            "A Replay whose build is slow: a small teal ring where the timeline will appear",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync(logGate: new TaskCompletionSource().Task);
                while (!replay.IsLoading)
                {
                    await Task.Delay(50);
                    SnapshotInput.Settle();
                }
            }),

        // The board's Timeline and NoGameData: a death with its ring, its line across the lanes.
        new("replay-deaths",
            "The Replay after two steps with Shift+PageDown: the healer's death selected, 3 seconds ahead of the playhead, with its dashed line and the tank's Near-death before it",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.NextEventCommand.Execute(null);
                replay.NextEventCommand.Execute(null);
            }),

        // Timeline zoom and follow (#25): the narrowest view, with frame ticks, and the widest.
        new("replay-zoomed-in",
            "The Replay zoomed all the way in to 5 seconds around the healer's death: frame ticks on the axis, times with tenths, the view window a sliver on the Run overview",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(480_000));
                while (replay.ViewSpan > TimelineZoom.Narrowest)
                {
                    replay.ZoomInCommand.Execute(null);
                }

                await replay.SaveTask;
            }),

        new("replay-whole-run",
            "The Replay zoomed all the way out: the whole Run and a little besides, the view window over the whole Run overview",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.WholeRunCommand.Execute(null);
                await replay.SaveTask;
            }),

        // The boards draw no other zoomed-out look than the stacked marks Merge replaced; the prototype's shots show these.
        new("replay-whole-run-bin",
            "The Replay zoomed out to the whole Run with the Bin look: marks that would overlap counted in columns",
            scene => WholeRunAsync(scene, ZoomedOutLook.Bin)),

        new("replay-whole-run-thin",
            "The Replay zoomed out to the whole Run with the Thin look, every cast on: the marks that matter most, the rest counted at the rows' right ends",
            async scene =>
            {
                await WholeRunAsync(scene, ZoomedOutLook.Thin);
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                replay.ToggleShowAllCastsCommand.Execute(null);
                await replay.SaveTask;
            }),

        new("replay-merged-tooltip",
            "The Replay on the whole Run with the tooltip of a merged bar on the Enemy row open: how many casts, from when to when, and the abilities",
            scene => WholeRunAsync(scene, ZoomedOutLook.Merge),
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        var row = replay.Layout.Of(TimelineRow.Enemy);
                        var bar = replay.MarksOn(row, viewport).Items.OfType<RowItem.Group>().MaxBy(group => group.Marks.Select(mark => mark.Name).Distinct().Count())!;
                        return new Point((viewport.XOf(bar.Start) + viewport.XOf(bar.End)) / 2, replay.Layout.TopOf(TimelineRow.Enemy) + (row.Height / 2));
                    });
            }),

        // The note fades after a second and a half, so the key is pressed once the window is up.
        new("replay-look-note",
            "M in the Replay: the muted note beside the View settings icon says which zoomed-out look it is now",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            async scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                replay.NextZoomedOutLookCommand.Execute(null);
                await replay.SaveTask;
            }),

        // Story 67: a recorded Run's Log holds no icon names, so they come from game data; the Replay draws them as it does a Run's of Warcraft Logs.
        new("replay-recorded-icons",
            "The Replay of a recorded Run (Voidscar Arena +16, from its combat log alone) at 10:47 zoomed in, with game data: the marks are spell icons, named by the game's own tables",
            async scene =>
            {
                scene.HaveGameData(FixtureGameData.Db2Tables(), omniCd: FixtureGameData.OmniCd());
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenRecordedReplayAsync(FixtureRuns.Voidscar);
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 47_000));
                while (replay.ViewSpan > TimelineZoom.Narrowest)
                {
                    replay.ZoomInCommand.Execute(null);
                }

                await replay.SaveTask;
            }),

        new("replay-icons-loading",
            "The Replay at 10:43 with its icons still on their way: every mark a generic glyph in its category's colour, the timeline otherwise whole",
            async scene =>
            {
                scene.IconSource.Gate = new TaskCompletionSource();
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(652_000));
            }),

        // The board's NoGameData.
        new("replay-no-game-data",
            "The Replay at 10:02.4 with no game data yet, still downloading: the healer's lane expanded, its category rows reading Needs game data, and the dispels, debuffs, casts and mana from the Log",
            async scene =>
            {
                scene.HoldFirstDownload();
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            }),

        new("replay-game-data",
            "The Replay at 10:43 with game data: the healer's Debuffs row adds the debuff that can be dispelled to those from Dangerous abilities",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(652_000));
            }),

        // The board's Timeline: "Lust 11:42" on the Pull strip and its hatching down the lanes.
        new("replay-lust-window",
            "The Replay at 10:02.4 with game data: the party's Lust window ahead, hatched across every lane, with its tag",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            }),

        new("replay-lust-tooltip",
            "The tooltip of a Lust window's tag open: when it was, and nobody named for it",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var window = replay.Lust.Visible(replay.ViewStart, replay.ViewStart + replay.ViewSpan)[0];
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    top => top.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        return new Point(LustTimeline.TagLeft(window, viewport) + (MarkSizes.LustTag / 2), replay.Layout.TopOf(TimelineRow.Pulls) + 9);
                    });
            }),

        new("replay-game-data-tooltip",
            "The tooltip of a press with game data: the cooldown and charges, and what the ability does, with no number for an amount",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(690_000));
            },
            scene => HoverPressAsync(scene, press => press.Ability == "Riptide", TimelineRow.Casts)),

        // The board's Timeline and Main: the healer's Healing & raid CDs filled, its Defensives and Externals "None in view".
        new("replay-cooldowns",
            "The Replay at 9:36 with game data and OmniCD: the healer's Healing & raid CDs row filled with its Healing Stream Totems and a Spirit Link Totem, its Defensives and Externals rows empty",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(565_000));
            }),

        new("replay-defensives",
            "The Replay at 5:50 with game data and OmniCD: the tank's compact lane with its Barkskin and Survival Instincts, each over a bar for how long it lasted",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(358_000));
            }),

        new("replay-tank-tracked",
            "The Replay at 5:50 with game data and OmniCD, the tank tracked: a row for each defensive cooldown with its length and uptime, then damage taken, externals, interrupts & dispels and debuffs",
            TrackedTankAsync),

        new("replay-tank-cooldown-row-tooltip",
            "The tooltip of the tank's Barkskin row header open: its cooldown length and uptime",
            TrackedTankAsync,
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var row = replay.Layout.TopOf(TimelineRow.Cooldown, 0, "Barkskin") + (TimelineLayout.TrackedRowHeight / 2);
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single(),
                    _ => new Point(40, row));
            }),

        new("replay-damage-taken-tooltip",
            "The tooltip of a column of the tank's damage taken open: how much, when and from what",
            TrackedTankAsync,
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var y = replay.Layout.TopOf(TimelineRow.DamageTaken, 0) + (TimelineLayout.TrackedRowHeight / 2);
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        var column = replay.DamageColumns(0, viewport)[0];
                        return new Point(viewport.XOf(column.Start) + 1, y);
                    });
            }),

        new("replay-dps-tracked",
            "The Replay at 9:36 with game data and OmniCD, a DPS tracked in the healer's place: the category rows without healing cooldowns",
            async scene =>
            {
                var replay = await ReplayWithCooldownsAsync(scene, 565_000);
                replay.ToggleTrackedCommand.Execute(1);
                replay.ToggleTrackedCommand.Execute(2);
                await replay.SaveTask;
            }),

        new("replay-externals",
            "The Replay at 10:00 with game data and OmniCD, a Pain Suppression on the tank and a Rallying Cry from a DPS: given on the casters' lanes, received on the others, and on the healer's Externals row",
            async scene =>
            {
                scene.LogSource.Add(SampleLogs.WithRallyingCryAndPainSuppression(SampleLogs.RunA(SnapshotScene.DesignRuns[0].Dungeon, SnapshotScene.DesignRuns[0].Level, (long)SnapshotScene.DesignRuns[0].ClearTime.TotalMilliseconds)));
                scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(595_000));
            }),

        new("replay-cooldowns-whole-run",
            "The whole Run with game data and OmniCD: the healer's cooldown row and the tank's compact lane as merged bars, one colour for each category",
            async scene =>
            {
                scene.LogSource.Add(SampleLogs.WithRallyingCryAndPainSuppression(SampleLogs.RunA(SnapshotScene.DesignRuns[0].Dungeon, SnapshotScene.DesignRuns[0].Level, (long)SnapshotScene.DesignRuns[0].ClearTime.TotalMilliseconds)));
                scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.WholeRunCommand.Execute(null);
            }),

        new("replay-cooldown-tooltip",
            "The tooltip of the healer's Spirit Link Totem open: when it was pressed, and its cooldown",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(565_000));
            },
            scene => HoverPressAsync(scene, press => press.Ability == "Spirit Link Totem", TimelineRow.HealingCooldowns)),

        new("replay-cooldown-row-tooltip",
            "The tooltip of the healer's Healing & raid CDs row header open: what the row holds and that it is cooldowns of 30 s or longer",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(565_000));
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var row = replay.Layout.TopOf(TimelineRow.HealingCooldowns, 1) + (TimelineLayout.TrackedRowHeight / 2);
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single(),
                    _ => new Point(40, row));
            }),

        new("replay-game-data-enemy-tooltip",
            "The tooltip of an Enemy ability cast with game data: its cast time and what it does, wrapped under the facts from the Log",
            async scene =>
            {
                scene.HaveGameData(SampleGameData.Db2());
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var cast = replay.Enemies.Casts.First(cast => cast.Ability == "Crushing Smash");
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        return new Point(viewport.XOf(cast.Time) + (MarkSizes.Icon / 2), replay.Layout.TopOf(TimelineRow.Enemy) + (TimelineLayout.EnemyHeight / 2));
                    });
            }),

        new("replay-healer-collapsed",
            "The Replay at 10:02.4 with the healer's lane collapsed to its header",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
                replay.ToggleTrackedCommand.Execute(1);
            }),

        new("replay-row-header-tooltip",
            "The tooltip of the healer's Casts row header open: what the row holds and how presses are drawn",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var casts = replay.Layout.TopOf(TimelineRow.Casts, 1) + (TimelineLayout.TrackedRowHeight / 2);
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single(),
                    _ => new Point(40, casts));
            }),

        // The board's RowChooser: the healer's row chooser open, with its Casts row unticked.
        new("replay-row-chooser",
            "The healer's row chooser open below its icon on the lane header: Healer rows, a ticked line for each row with Casts unticked, a hairline and Reset",
            async scene =>
            {
                await ReplayWithCooldownsAsync(scene, 565_000);
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                replay.HideRowCommand.Execute(replay.Layout.Of(TimelineRow.Casts, 1));
                await replay.SaveTask;
            },
            scene => OpenLaneMenuAsync(scene, "RowChooser")),

        new("replay-row-hide-tooltip",
            "The pointer on the healer's Casts row header: the filter icon and the ⊘ appear, and the ⊘'s tooltip says it hides the row for healers",
            scene => ReplayWithCooldownsAsync(scene, 565_000),
            async scene =>
            {
                HoverCastsHeader(scene);
                await SnapshotInput.HoverAsync(scene.Window, window => VisibleNamed<Button>(window, "HideRow"));
            }),

        new("replay-casts-filter",
            "The Casts row's filter open: Healer casts, a line for each category with a square in its mark colour, Offensive and Uncategorised · other unticked, and Reset",
            scene => ReplayWithCooldownsAsync(scene, 565_000),
            scene =>
            {
                HoverCastsHeader(scene);
                return OpenLaneMenuAsync(scene, "CastFilter");
            }),

        new("replay-casts-filter-no-game-data",
            "The Casts row's filter open while game data is still downloading: the category lines are muted and disabled, and the two Uncategorised lines are ticked and working",
            async scene =>
            {
                scene.HoldFirstDownload();
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                HoverCastsHeader(scene);
                return OpenLaneMenuAsync(scene, "CastFilter");
            }),

        new("replay-casts-filtered",
            "The healer's Casts row with Offensive and Uncategorised · other ticked and the pointer elsewhere: the filter icon stays, muted, because the categories are not the defaults",
            async scene =>
            {
                var replay = await ReplayWithCooldownsAsync(scene, 565_000);
                var menu = replay.CastMenuOf(1);
                foreach (var choice in menu.Choices.Where(choice => choice.Label is "Offensive" or "Uncategorised · other"))
                {
                    choice.ToggleCommand.Execute(null);
                }

                await replay.SaveTask;
            }),

        new("replay-row-hidden",
            "The healer's Healing & raid CDs row hidden with its ⊘: its Healing Stream Totems and Spirit Link Totem are drawn on the Casts row instead",
            async scene =>
            {
                var replay = await ReplayWithCooldownsAsync(scene, 565_000);
                replay.HideRowCommand.Execute(replay.Layout.Of(TimelineRow.HealingCooldowns, 1));
                await replay.SaveTask;
            }),

        new("replay-tank-row-chooser",
            "The tank's row chooser open: Tank rows, a line for each defensive cooldown row and for the rest of the tank's rows",
            TrackedTankAsync,
            scene => OpenLaneMenuAsync(scene, "RowChooser")),

        new("replay-interrupt-tooltip",
            "The tooltip of one of the healer's interrupts open: what was interrupted on which enemy",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(450_000));
            },
            scene => HoverPressAsync(scene, press => press.Interrupted.Length > 0)),

        new("replay-dispel-tooltip",
            "The tooltip of one of the healer's dispels open: what was removed from whom",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(690_000));
            },
            scene => HoverPressAsync(scene, press => press.Dispelled.Length > 0)),

        new("replay-near-death-tooltip",
            "The healer's Near-deaths on Nalorakk, with the tooltip of one open: the health reached and the threshold",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(1_200_000));
                replay.NextEventCommand.Execute(null);

                // On to the Near-deaths after the one stepped to.
                replay.Pan(TimeSpan.FromSeconds(87));
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var healer = replay.Layout.TopOf(TimelineRow.Lane, 1) + (TimelineLayout.LaneHeight / 2);
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot => new Point(new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width).XOf(new LogTime(1_371_000)), healer));
            }),

        // The board's Timeline: the Enemy row with an interrupted cast dimmed and struck through, and its tooltip.
        new("replay-enemy-tooltip",
            "The Replay with the tooltip of an interrupted Enemy ability cast open: its name, time, caster, that it was interrupted and why it is dangerous",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var cast = replay.Enemies.Casts.First(cast => cast.IsInterrupted);
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        return new Point(viewport.XOf(cast.Time) + (MarkSizes.Icon / 2), replay.Layout.TopOf(TimelineRow.Enemy) + (TimelineLayout.EnemyHeight / 2));
                    });
            }),

        new("replay-danger-sources-tooltip",
            "The Replay with the boss mods, the Encounter Journal and the boss timeline flagging abilities: Healing Breeze now on the Enemy row, and the tooltip of a Crushing Smash listing every reason it is dangerous",
            async scene =>
            {
                const int Smash = SampleGameData.Smash;
                const int HealingBreeze = 9102;
                scene.HaveGameData(
                    SampleGameData.Db2(journal: [(2001, Smash, 16 | 32)], timeline: [(Smash, 2, 2001)]),
                    bossMods: SampleBossMods.Files(SampleBossMods.Trash(SampleBossMods.DenOfNalorakk, Smash, HealingBreeze)));
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var cast = replay.Enemies.Casts.First(cast => cast.Ability == "Crushing Smash");
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        return new Point(viewport.XOf(cast.Time) + (MarkSizes.Icon / 2), replay.Layout.TopOf(TimelineRow.Enemy) + (TimelineLayout.EnemyHeight / 2));
                    });
            }),

        new("replay-mdt-enemy-tooltip",
            "The Replay with Mythic Dungeon Tools' details in the tooltip of a Healing Breeze: interruptible, its dispel flag and the enemies that cast it, MDT listed among the reasons beside the boss mods",
            async scene =>
            {
                const int HealingBreeze = 9102;
                scene.HaveGameData(
                    SampleGameData.Empty(),
                    bossMods: SampleBossMods.Files(SampleBossMods.Trash(SampleBossMods.DenOfNalorakk, HealingBreeze)),
                    mdt: SampleMdt.Files(SampleMdt.Dungeon(
                        SampleMdt.DenOfNalorakk,
                        new SampleMdt.Enemy(241814, "Earthwhisper Tender", new SampleMdt.Spell(HealingBreeze, "interruptible", "magic")),
                        new SampleMdt.Enemy(245855, "Spirit of Hunger", new SampleMdt.Spell(HealingBreeze)))));
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var cast = replay.Enemies.Casts.First(cast => cast.Ability == "Healing Breeze");
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot =>
                    {
                        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                        return new Point(viewport.XOf(cast.Time) + (MarkSizes.Icon / 2), replay.Layout.TopOf(TimelineRow.Enemy) + (TimelineLayout.EnemyHeight / 2));
                    });
            }),

        new("replay-enemies-expanded",
            "The Replay on Nalorakk with the Enemy row expanded: a row for each ability shown in that Pull",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(1_365_000));
                replay.ToggleEnemyRowCommand.Execute(null);
            }),

        new("replay-enemies-all-casts",
            "The Replay at 10:02.4 with Show all casts on: every cast on the Enemy row, the toggle teal",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
                replay.ToggleShowAllCastsCommand.Execute(null);
                await replay.SaveTask;
            }),

        new("replay-no-player-names",
            "A Replay of a Log saved without player names: an amber icon on every lane, with the tooltip of the tank's open, and the healer's rows reading Unknown",
            async scene =>
            {
                var run = SnapshotScene.DesignRuns[0];
                scene.LogSource.Add(SampleLogs.RunA(run.Dungeon, run.Level, (long)run.ClearTime.TotalMilliseconds, playerNames: false));
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene => SnapshotInput.HoverAsync(
                scene.Window,
                window => LaneHeader(window, lane: 0),
                header => new Point(header.Bounds.Width - 16, header.Bounds.Height / 2))),

        // The note fades after a second and a half, so the key is pressed once the window is up.
        new("replay-step-end-note",
            "Shift+PageUp at the start of the Run: nothing moves and a muted note says there is nothing earlier",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                ((ReplayViewModel)scene.Shell.CurrentScreen).PreviousEventCommand.Execute(null);
                return Task.CompletedTask;
            }),

        // The View settings menu (the boards' README): below the icon when the play bar is high up, above it over the video.
        new("replay-view-settings",
            "The View settings menu open below its icon, over the timeline: speed, zoom, Whole Run, the follow modes and Timeline settings…",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene => OpenFlyoutAsync(scene, "ViewSettings")),

        new("replay-view-settings-footage",
            "The View settings menu open above its icon, over the video band, with 2× chosen",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SpeedUpCommand.Execute(null);
                await replay.SaveTask;
            },
            scene => OpenFlyoutAsync(scene, "ViewSettings")),

        new("replay-jump-to-playhead",
            "The view panned away from the playhead at 2×: the speed and the Jump to playhead button on the play bar, its tooltip open",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SpeedUpCommand.Execute(null);
                replay.Pan(TimeSpan.FromMinutes(5));
                await replay.SaveTask;
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "JumpToPlayhead"))),

        // The note fades after a second and a half, so the key is pressed once the window is up.
        new("replay-follow-note",
            "Shift+F in the Replay: the muted note beside the View settings icon says which follow mode it is now",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            async scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                replay.NextFollowModeCommand.Execute(null);
                await replay.SaveTask;
            }),

        // The board's Timeline: the Spike band across the lanes and its chip on the axis. The tooltip names the Spike, its top abilities and the keys.
        new("replay-spike-tooltip",
            "The Replay with the tooltip of a Spike's chip open: its time, the abilities behind it and PgUp / PgDn",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                return SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
                    plot => new Point(new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width).XOf(new LogTime(145_000)), 3));
            }),

        new("replay-spike-step",
            "The Replay after two steps with PageDown: the playhead 3 seconds before the second Spike, whose band and chip are ahead of it",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.NextSpikeCommand.Execute(null);
                replay.NextSpikeCommand.Execute(null);
            }),

        // The note fades after a second and a half, so the key is pressed once the window is up.
        new("replay-spike-end-note",
            "PageUp at the start of the Run: nothing moves and a muted note says there is no earlier Spike",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                ((ReplayViewModel)scene.Shell.CurrentScreen).PreviousSpikeCommand.Execute(null);
                return Task.CompletedTask;
            }),

        // The board's Main: video docked and synced by the estimate. The headless render draws no video, only its band.
        new("replay-footage",
            "A Run's Replay with its Twitch Footage at the estimated Sync: the Footage bar, the video band, frame steps and the amber Sync icon, the playhead at 10:02.4",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            }),

        // The board's Resolving: the resolve never finishes.
        // The board's MissingLog: a Run opened without a Log. The video is still, at Key start.
        new("replay-missing-log",
            "The Replay of a Run without a Log: \"No Log\" in the header, the Footage, and in place of the timeline the attach block with the Find links",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayWithoutLogAsync();
            }),

        // The board's PrivateLog: the refusal under the attach field.
        new("replay-log-private",
            "A private Log pasted into the attach block: a red field border and one red line under it",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayWithoutLogAsync();
                scene.LogSource.MakePrivate(SnapshotScene.DesignReportCode);
                replay.AttachLink = SnapshotScene.DesignLogLink;
                await replay.AttachCommand.ExecuteAsync(null);
            }),

        // The board's LogMismatch: the same refusal as when opening, under the attach field.
        new("replay-log-mismatch",
            "Another key's Log pasted into the attach block: the red line under the field names what differs",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayWithoutLogAsync();
                scene.LogSource.Add(new WarcraftLogsReportJson
                {
                    Code = SnapshotScene.OtherKeyReportCode,
                    Fights = [new WarcraftLogsReportJson.Fight(2, KeystoneLevel: 23, KeystoneTime: 1862000, Zone: SnapshotScene.DesignRuns[0].Dungeon)],
                });
                replay.AttachLink = $"https://www.warcraftlogs.com/reports/{SnapshotScene.OtherKeyReportCode}#fight=2";
                await replay.AttachCommand.ExecuteAsync(null);
            }),

        // The amber line of the board's RateLimited, under the attach field.
        new("replay-log-rate-limited",
            "An attach that runs out of Warcraft Logs points: the field off, the amber line under it with the time it resumes",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayWithoutLogAsync();
                scene.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(32));
                replay.AttachLink = SnapshotScene.DesignLogLink;
                _ = replay.AttachCommand.ExecuteAsync(null);
            }),

        new("replay-resolving",
            "The Replay while the stream resolves: a ring in the Footage bar, the video band empty, the timeline and play bar live",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Resolver.Gate = new TaskCompletionSource().Task;
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            }),

        // The board's Reconnecting: the stream died and is being resolved again, with play still asked for.
        new("replay-reconnecting",
            "The Replay while a dead stream is resolved again: \"Reconnecting…\" over the dimmed picture, the clock frozen and play asked for",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                await replay.FootageTask;
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
                scene.Resolver.Gate = new TaskCompletionSource().Task;
                scene.Player.FailFootage("The video could not be played: the stream stopped before its end.");
                SnapshotInput.Settle();
                replay.TogglePlayCommand.Execute(null);
            }),

        new("replay-footage-picker",
            "The Footage picker open: the chosen Footage ticked, and one the check found removed struck through, with its tooltip",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Resolver.Set(new FootageLocator.Twitch(SnapshotScene.RemovedVideo), new FootageResolution.Unavailable("the video was removed"));
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            },
            async scene =>
            {
                var picker = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FootagePicker");
                picker.Flyout!.ShowAt(picker);
                SnapshotInput.Settle();
                await SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<Panel>().Single(panel => panel.DataContext is FootageItem { IsUnavailable: true } && ToolTip.GetTip(panel) is not null));
            }),

        new("replay-footage-tool-missing",
            "The Footage picker open while yt-dlp is not found: every Footage struck through with a red ! and Set path, the first one's tooltip open",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.YtDlp.Installed = new ToolState.Missing("yt-dlp is not on PATH.");
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            },
            async scene =>
            {
                var picker = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FootagePicker");
                picker.Flyout!.ShowAt(picker);
                SnapshotInput.Settle();
                await SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<Panel>().First(panel => panel.DataContext is FootageItem { NeedsTool: true } && ToolTip.GetTip(panel) is not null));
            }),

        // The check that carries on in the Replay: it never answers.
        new("replay-footage-checking",
            "A Run's Replay while its Footage is still being checked: the video on, and the ring in the Footage bar",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                scene.Resolver.CheckGate = new TaskCompletionSource().Task;
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            }),

        // The board's FootageUnavailable: nothing to show, so the timeline alone under the Footage bar.
        new("replay-footage-unavailable",
            "The Replay when no Footage can play: the Footage bar struck through with the reason open, and the timeline alone",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                foreach (var video in new[] { SnapshotScene.HealerVideo, SnapshotScene.DpsVideo, SnapshotScene.RemovedVideo })
                {
                    scene.Resolver.Set(new FootageLocator.Twitch(video), new FootageResolution.Unavailable("the video was removed"));
                }

                scene.Resolver.Set(new FootageLocator.YouTube(SnapshotScene.YouTubeVideo), new FootageResolution.Unavailable("the video is private"));

                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            },
            scene => SnapshotInput.HoverAsync(
                scene.Window,
                window => window.GetVisualDescendants().OfType<PathIcon>().Single(icon => icon.Name == "FootageProblem"))),

        // The board's SyncIcons, the Estimated state.
        new("replay-sync-tooltip",
            "The Sync status icon's tooltip on an estimated Sync",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene => HoverSyncIconAsync(scene, "SyncIcon")),

        // The Sync status of Footage that was recorded: from the recording's clock, with no marking.
        new("replay-sync-recorded-tooltip",
            "The Sync status icon's tooltip on a Sync read from the recording's clock: the teal ✓ and what it is good to",
            RecordedSyncReplayAsync,
            scene => HoverSyncIconAsync(scene, "SyncIcon")),

        // The Sync status menu on a recorded Sync: the status, Resync and Key start is here.
        new("replay-sync-recorded-menu",
            "The Sync status icon's menu on a Sync read from the recording's clock",
            RecordedSyncReplayAsync,
            scene => OpenFlyoutAsync(scene, "SyncIcon")),

        // The board's SyncIcons, "Synced by you".
        new("replay-sync-set-tooltip",
            "The Sync status icon's tooltip after Key start is here: the teal ✓ and what was paired",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.KeyStartIsHereCommand.Execute(null);
                await replay.SyncSaveTask;
            },
            scene => HoverSyncIconAsync(scene, "SyncIcon")),

        // The Sync status menu, as the board's MainDetached draws it open.
        new("replay-sync-menu",
            "The Sync status icon's menu: the status, Resync and Key start is here",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            },
            scene => OpenFlyoutAsync(scene, "SyncIcon")),

        // The board's MainDetached: the video is in its own window, so the timeline has the height and the chip is in the header.
        new("replay-detached",
            "The video detached: the chip in the run header, the timeline taking the freed height, the Sync status menu open",
            async scene =>
            {
                var replay = await ReplayWithFootageAsync(scene);
                replay.DetachCommand.Execute(null);
            },
            scene => OpenFlyoutAsync(scene, "SyncIcon")),

        // The board's VideoWindow, captured by itself: the picker, the run, the clock and Dock above the picture.
        new("video-window",
            "The detached video's own window: the Footage picker, the clock, Dock to main window and the picture",
            async scene =>
            {
                var replay = await ReplayWithFootageAsync(scene);
                replay.DetachCommand.Execute(null);
            },
            Capture: scene => scene.Window.VideoWindow ?? throw new InvalidOperationException("The video is not detached.")),

        // The board's MainResync.
        new("replay-resync",
            "A Resync with the Sync menu open: the two players, the video outlined in teal, the dashed white \"unlinked\" playhead",
            async scene => await ResyncAsync(scene),
            scene => OpenFlyoutAsync(scene, "SyncMore")),

        // The board's FirstSync.
        new("replay-first-sync",
            "YouTube Footage with no Sync yet: the Resync split, the Sync menu open with the two marks alone",
            async scene =>
            {
                scene.SaveValidClient();
                scene.EnableFootage();
                await scene.Shell.StartAsync(CancellationToken.None);
                var replay = await scene.OpenDesignReplayAsync();
                replay.SelectFootageCommand.Execute(replay.Footage.Items.Single(item => item.Platform == "YouTube"));
                await replay.FootageTask;
                replay.Unlinked!.SeekTo(new FootageTime(41_300));
                replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
            },
            scene => OpenFlyoutAsync(scene, "SyncMore")),

        // The board's SyncIcons, "Unlinked".
        new("replay-sync-unlinked-tooltip",
            "The grey broken link's tooltip during a Resync",
            async scene => await ResyncAsync(scene),
            scene => HoverSyncIconAsync(scene, "SyncUnlinked")),

        // The Recorder group of the popover: first in it, listed only while Auto-record is on.
        new("status-popover-recorder-no-folder",
            "The status popover with Auto-record on and no WoW folder yet: an amber \"Not found · start WoW, or choose it\" with Choose folder…",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true);
                await scene.Shell.StartAsync(CancellationToken.None);
            },
            OpenStatus),

        new("status-popover-recorder-following",
            "The status popover with the combat log being followed: a green \"Following the combat log\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Current = new RecorderStatus.Following();
            },
            OpenStatus),

        new("status-popover-recorder-mid-key",
            "The status popover when a key was already running as Runwind opened: an amber warning that it isn't recorded",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Current = new RecorderStatus.Following(RecordingWarning.KeyRunningWhenRunwindOpened);
            },
            OpenStatus),

        new("status-popover-recorder-codec-fallback",
            "The status popover while capture records in H.264 for want of HEVC: an amber \"HEVC isn't available, recording in H.264\", the key still recorded",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs", Codec: nameof(VideoCodec.Hevc));
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Current = new RecorderStatus.Following();
                scene.RecorderStatus.CodecFallbackFrom = VideoCodec.Hevc;
            },
            OpenStatus),

        new("status-popover-recorder-recording",
            "The status popover while a key is being recorded: a green \"Recording Voidscar Arena +16\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Current = new RecorderStatus.Recording(new RecordingKey("Voidscar Arena", 2923, 16), DesignTimeProvider.Now - new TimeSpan(0, 12, 4));
            },
            OpenStatus),

        new("status-popover-recorder-ready",
            "The status popover with every Recorder check fixed: the six rows in fix order, all calm, and the status icon calm",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true)),
            OpenStatus),

        new("status-popover-recorder-not-ready",
            "The status popover with the WoW folder found but the addon not installed (amber, with Install addon) and ffmpeg missing (red, with Change…): the status icon is red",
            async scene =>
            {
                scene.Ffmpeg.Installed = new ToolState.Missing("ffmpeg is not on PATH.");
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.NotInstalled, []), null);
            },
            OpenStatus),

        // The Screen capture row of the Recorder group, where KDE's window picker stands.
        new("status-popover-recorder-picker-waiting",
            "The status popover while KDE's window picker waits: an amber \"Choose the World of Warcraft window in the KDE dialog\" on the Screen capture row and the status icon amber",
            async scene =>
            {
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
                scene.Capture.ShowPicker();
            },
            OpenStatus),

        new("status-popover-recorder-picker-declined",
            "The status popover after the KDE picker was cancelled: a red \"Screen capture was declined\" with Try again on the Screen capture row and the status icon red",
            async scene =>
            {
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
                scene.Capture.DeclinePicker();
            },
            OpenStatus),

        new("status-popover-recorder-capture-didnt-start",
            "The status popover when capture didn't start after its one retry: a red \"Screen capture didn't start\" with Try again on the Screen capture row and the status icon red",
            async scene =>
            {
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
                scene.RecorderStatus.CaptureFailure = new CaptureFailure("gpu-screen-recorder showed no frame within 10 s");
            },
            OpenStatus),

        new("status-popover-recorder-capture-stopped",
            "The status popover after capture stopped mid-key: a red \"Screen capture stopped\" with Try again on the Screen capture row and the status icon red",
            async scene =>
            {
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
                scene.RecorderStatus.CaptureFailure = new CaptureFailure("gpu-screen-recorder stopped during the key", CaptureFailure.Stopped);
            },
            OpenStatus),

        new("status-popover-recorder-no-portal",
            "The status popover on a desktop with no window-capture portal: a red \"This desktop doesn't offer screen capture\" on the Screen capture row, with no button, and the status icon red",
            async scene =>
            {
                scene.GpuScreenRecorder.Installed = new ToolState.Found("/usr/bin/gpu-screen-recorder", "6.1.7")
                {
                    RecorderInfo = new GpuScreenRecorderInfo(RecorderCodecs.H264, RecorderCaptureOptions.None),
                };
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
            },
            OpenStatus),

        new("status-popover-recorder-capture-working",
            "The status popover with capture working: a calm Screen capture row with a quiet \"Choose window again\"",
            async scene =>
            {
                await ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true));
                await scene.Capture.StartAsync(new CaptureSettings("gpu-screen-recorder", "/home/you/Videos/Runwind", "/home/you/.local/share/runwind/capture/portal-token", "/run/user/1000/runwind.sock", new CaptureFormat()), CancellationToken.None);
            },
            OpenStatus),

        // Rolling storage in the Recorder group: the space line, and the amber warning when the floor can't be kept.
        new("status-popover-recorder-space",
            "The status popover with the combat log followed and the space line under it: \"Temporary recordings 63 of 100 GB · 412 GB free\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Current = new RecorderStatus.Following();
                scene.RecorderStatus.Storage = new RecorderStorage(63_400_000_000, StorageLimits.Default, 412_300_000_000, FloorUnmet: false);
            },
            OpenStatus),

        new("status-popover-recorder-floor-unmet",
            "The status popover while a key records with under 10 GB free and no temporary recording left: the space line and the amber \"Under 10 GB free, no temporary recordings left to delete\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.RecorderStatus.Current = new RecorderStatus.Recording(new RecordingKey("Voidscar Arena", 2923, 16), DesignTimeProvider.Now - new TimeSpan(0, 12, 4));
                scene.RecorderStatus.Storage = new RecorderStorage(0, StorageLimits.Default, 7_400_000_000, FloorUnmet: true);
            },
            OpenStatus),

        new("status-popover-combat-logging-ok",
            "The status popover with the Runwind addon installed and a log with advanced lines: a green Combat logging row",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", true)),
            OpenStatus),

        new("status-popover-combat-logging-not-installed",
            "The status popover with the Runwind addon not installed: an amber row with \"Install addon\"",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.NotInstalled, []), null),
            OpenStatus),

        new("status-popover-combat-logging-conflict",
            "The status popover with SimpleCombatLogger in the AddOns folder and Runwind's addon not installed: an amber row, no \"Install addon\"",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.NotInstalled, ["SimpleCombatLogger"]), null),
            OpenStatus),

        new("status-popover-combat-logging-conflict-after-install",
            "The status popover with AutoCombatLogger and AutoInstanceLog turned up after Runwind's addon: an amber warning, the addon left in place",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, ["AutoCombatLogger", "AutoInstanceLog"]), new CombatLogFacts("12.1.7", true)),
            OpenStatus),

        new("status-popover-combat-logging-out-of-date",
            "The status popover with a log from a game build newer than the addon's interface: \"Runwind's addon is out of date for 12.2.0, update Runwind\"",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.2.0", true)),
            OpenStatus),

        new("status-popover-combat-logging-no-advanced",
            "The status popover with a log that has no advanced lines: an amber row naming System → Network → Advanced Combat Logging",
            scene => ArrangeCombatLoggingAsync(scene, new AddonState(AddonInstall.Current, []), new CombatLogFacts("12.1.7", false)),
            OpenStatus),

        new("status-popover-combat-logging-restart",
            "The status popover after the addon was updated while the game was running: the row says to restart WoW",
            async scene =>
            {
                scene.Addon.State = new AddonState(AddonInstall.Older, []);
                scene.Game.Running = true;
                await ArrangeCombatLoggingAsync(scene, scene.Addon.State, new CombatLogFacts("12.1.7", true));
            },
            OpenStatus),

        new("status-popover",
            "The Library with the status popover open: Warcraft Logs is fine",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
            },
            scene =>
            {
                scene.Shell.StatusBar.IsOpen = true;
                return Task.CompletedTask;
            }),

        new("status-popover-points",
            "The status popover after a Log download: Warcraft Logs is connected, with the points spent this hour",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            },
            scene =>
            {
                scene.Shell.StatusBar.IsOpen = true;
                return Task.CompletedTask;
            }),

        new("status-popover-rate-limited",
            "The status popover while the Warcraft Logs points are used up: amber icon, \"Points used up · resumes hh:mm\" and the points underneath",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.LogSource.UsePointsUpAfter(4, TimeSpan.FromMinutes(32));
                _ = scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
            },
            scene =>
            {
                scene.Shell.StatusBar.IsOpen = true;
                return Task.CompletedTask;
            }),

        new("status-popover-rejected",
            "The status popover when the saved client is refused: red icon, reason underneath",
            async scene =>
            {
                scene.SaveRejectedClient();
                await scene.Shell.StartAsync(CancellationToken.None);
            },
            scene =>
            {
                scene.Shell.StatusBar.IsOpen = true;
                return Task.CompletedTask;
            }),

        new("status-popover-icons-failed",
            "The status popover after icons failed to download: \"Spell icons\" amber with how many and why, the overall icon amber, the marks left with their glyphs",
            async scene =>
            {
                scene.SaveValidClient();
                scene.IconSource.Offline = "offline";
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            OpenStatus),

        // The board's FirstRun, its status list open.
        new("status-popover-first-run",
            "The status popover on a first run: the game data downloading, with how far it is, and \"Update game data\" off meanwhile",
            async scene =>
            {
                scene.HoldFirstDownload();
                await scene.Shell.StartAsync(CancellationToken.None);
                var source = scene.Shell.StatusBar.GameData.Sources[0];
                for (var waits = 0; source.Line != "Downloading 62%"; waits++)
                {
                    if (waits == 500)
                    {
                        throw new TimeoutException($"The first download never got to 62%: \"{source.Line}\"");
                    }

                    await Task.Delay(20);
                    SnapshotInput.Settle();
                }
            },
            OpenStatus),

        // The board's StatusPopover: a source whose update failed, the old copy still in use.
        new("status-popover-game-data-failed",
            "The status popover after an update: BigWigs and LittleWigs failed their check, with a red ! and \"using the Nov 30 copy\", and OmniCD outdated",
            async scene =>
            {
                scene.SaveValidClient();
                await FailUpdateAsync(scene);
            },
            OpenStatus),

        new("status-popover-game-data-outdated",
            "The status popover when an old copy can't be checked: the amber clock and \"Outdated: offline\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.HaveGameData(SampleGameData.Empty(), daysOld: 12);
                scene.GameDataSource.Offline = "offline";
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.GameData.UpdateTask;
            },
            OpenStatus),

        // The board's Settings, its "Update failed" tooltip open.
        new("settings-game-data",
            "Settings with the Game data section and its \"Update failed\" tooltip open: what was wrong with the new copy, and which copy is in use",
            async scene =>
            {
                scene.SaveValidClient();
                await FailUpdateAsync(scene);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            scene => SnapshotInput.HoverAsync(
                scene.Window,
                window => window.GetVisualDescendants().OfType<StatusIcon>().First(icon => icon.DataContext is GameDataSourceViewModel { IsError: true }))),

        new("settings",
            "Settings with its categories and its Warcraft Logs, Game data and Timeline sections",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            }),

        new("settings-timeline",
            "Settings scrolled to Timeline: the four rows of the board, then after a hairline Near-death at and Cooldown rows from",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            scene =>
            {
                var timeline = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Timeline");
                timeline.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SnapshotInput.Settle();
                return Task.CompletedTask;
            }),

        // The board's Settings → Tools: path, version and Change… for each, yt-dlp not found.
        new("settings-tools",
            "Settings scrolled to Tools: yt-dlp not found (red cross, tooltip open), Deno at a path the user set, libmpv found",
            async scene =>
            {
                scene.SaveValidClient();
                scene.YtDlp.Installed = new ToolState.Missing("yt-dlp is not on PATH.");
                scene.Deno.At["/home/you/.local/bin/deno"] = new ToolState.Found("/home/you/.local/bin/deno", "2.6.1");
                scene.ViewSettingsStore.Saved = new ViewSettings(ToolPaths: new Dictionary<string, string?> { ["Deno"] = "/home/you/.local/bin/deno" });
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            async scene =>
            {
                var tools = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Tools");
                tools.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SnapshotInput.Settle();
                await SnapshotInput.HoverAsync(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<StatusIcon>().First(icon => icon.DataContext is Runwind.ViewModels.Tools.ToolViewModel { State: StatusState.Missing }));
            }),

        // The recorder's tools in Settings → Tools (the spec's "Tools" row): nothing on the boards, so the same line as any tool.
        new("settings-tools-recorder-missing",
            "Settings scrolled to Tools with gpu-screen-recorder and ffmpeg not found: a red cross each, the tooltip of gpu-screen-recorder open; the status icon stays calm",
            async scene =>
            {
                scene.SaveValidClient();
                scene.GpuScreenRecorder.Installed = new ToolState.Missing("gpu-screen-recorder is not on PATH.");
                scene.Ffmpeg.Installed = new ToolState.Missing("ffmpeg is not on PATH.");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            ShowToolsHoveringProblem),

        new("settings-tools-recorder-too-old",
            "Settings scrolled to Tools with gpu-screen-recorder 6.1.6: a red cross, \"Too old: 6.1.7 or newer is needed\" in the tooltip; ffmpeg found",
            async scene =>
            {
                scene.SaveValidClient();
                scene.GpuScreenRecorder.Installed = new ToolState.TooOld("/usr/bin/gpu-screen-recorder", "6.1.6", "6.1.7");
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            ShowToolsHoveringProblem),

        // The board's Settings, scrolled to the end: the list of hidden spells and where the files are.
        new("settings-storage",
            "Settings scrolled to Storage: four hidden spells, the line of one of them hovered for its Show, the folders and \"Reset view settings…\"",
            async scene =>
            {
                scene.SaveValidClient();
                scene.ViewSettingsStore.Saved = new ViewSettings(HiddenSpells:
                [
                    new("player", "Mana Potion"), new("enemy", "Auto Attack"),
                    new("player", "Healing Stream Totem"), new("enemy", "Shoot"),
                ]);
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            scene =>
            {
                // As a click on the category does, then the pointer on a line, where "Show" is.
                var storage = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Storage");
                storage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SnapshotInput.Settle();
                SnapshotInput.MoveMouseOver(
                    scene.Window,
                    window => window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "Auto Attack"));
                return Task.CompletedTask;
            }),

        // The right-click on a mark: what hides a spell.
        new("replay-hide-spell-menu",
            "The Replay with the menu of a right-click on an Enemy ability cast open: hide that spell everywhere",
            async scene =>
            {
                scene.SaveValidClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                await scene.OpenDesignReplayAsync();
            },
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var plot = scene.Window.GetVisualDescendants().OfType<TimelinePlot>().Single();
                var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
                var cast = replay.Enemies.OnRow.First(cast => cast.Time >= replay.ViewStart);
                var y = replay.Layout.TopOf(TimelineRow.Enemy) + (TimelineLayout.EnemyHeight / 2.0);
                var at = plot.TranslatePoint(new Point(viewport.XOf(cast.Time) + (MarkSizes.Icon / 2), y), scene.Window)!.Value;
                scene.Window.MouseMove(at);
                SnapshotInput.Settle();
                scene.Window.MouseDown(at, MouseButton.Right);
                scene.Window.MouseUp(at, MouseButton.Right);
                SnapshotInput.Settle();
                return Task.CompletedTask;
            }),

        // A tooltip: the overlay layer holds it, and only a pointer over the icon opens it.
        new("settings-status-tooltip",
            "Settings with the Warcraft Logs status tooltip open: the saved client is refused, the reason is in the tooltip",
            async scene =>
            {
                scene.SaveRejectedClient();
                await scene.Shell.StartAsync(CancellationToken.None);
                scene.Shell.Library.OpenSettingsCommand.Execute(null);
            },
            scene => SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<StatusIcon>().First(icon => icon.IsEffectivelyVisible && ToolTip.GetTip(icon) is not null))),
    ];

    private static async Task ShowToolsHoveringProblem(SnapshotScene scene)
    {
        var tools = scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Tools");
        tools.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SnapshotInput.Settle();
        await SnapshotInput.HoverAsync(
            scene.Window,
            window => window.GetVisualDescendants().OfType<StatusIcon>().First(icon => icon.DataContext is Runwind.ViewModels.Tools.ToolViewModel { State: StatusState.Missing }));
    }

    private static async Task ArrangeCombatLoggingAsync(SnapshotScene scene, AddonState addon, CombatLogFacts? log)
    {
        scene.SaveValidClient();
        scene.Addon.State = addon;
        scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
        await scene.Shell.StartAsync(CancellationToken.None);
        scene.RecorderStatus.Current = new RecorderStatus.Following();
        scene.RecorderStatus.Log = log;
        await scene.AddonSession.RefreshAsync(CancellationToken.None);
    }

    private static Task OpenStatus(SnapshotScene scene)
    {
        scene.Shell.StatusBar.IsOpen = true;
        return Task.CompletedTask;
    }

    // A copy from Nov 30 in use, and "Update game data" finding a newer build whose table has lost a column.
    // As the board's status popover: OmniCD can't be checked, and the new BigWigs and LittleWigs fail their check.
    private static async Task FailUpdateAsync(SnapshotScene scene)
    {
        scene.HaveGameData(SampleGameData.Empty(), daysOld: 6);
        await scene.Shell.StartAsync(CancellationToken.None);
        scene.OmniCdSource.Offline = "offline";
        scene.GameDataSource.Files = SampleGameData.Empty();
        scene.BossModsSource.Version = "v431 / v12.1.32";
        scene.BossModsSource.Files = new Dictionary<string, string> { ["LittleWigs/LittleWigs/Core.lua"] = "local nothing = true" };
        await scene.Shell.StatusBar.GameData.UpdateCommand.ExecuteAsync(null);
    }

    // The design Replay zoomed out to the whole Run, its marks drawn with this look.
    private static async Task WholeRunAsync(SnapshotScene scene, ZoomedOutLook look)
    {
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        replay.SetZoomedOutCommand.Execute(look);
        replay.WholeRunCommand.Execute(null);
        await replay.SaveTask;
    }

    // The design Replay with its video on, unlinked at 10:02.4 on the timeline.
    // The board's Replay with its Footage playing, the playhead at 10:02.4.
    private static async Task<ReplayViewModel> ReplayWithFootageAsync(SnapshotScene scene)
    {
        scene.SaveValidClient();
        scene.EnableFootage();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
        return replay;
    }

    private static async Task ResyncAsync(SnapshotScene scene)
    {
        scene.SaveValidClient();
        scene.EnableFootage();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        replay.SeekTo(new LogTime(LogTime.KeyStart.Milliseconds + (10 * 60 * 1000) + 2400));
        replay.ResyncCommand.Execute(null);
    }

    // The design Run's Replay, its healer's Footage in a Sync read from the recording's clock. The design Run's Footage is Twitch,
    // which the Recorder can't produce; the status UI is the same for any Footage, so the board shows it there.
    private static async Task RecordedSyncReplayAsync(SnapshotScene scene)
    {
        scene.SaveValidClient();
        scene.EnableFootage();
        await scene.Shell.StartAsync(CancellationToken.None);
        var healer = new FootageLocator.Twitch(SnapshotScene.HealerVideo);
        await scene.OpenDesignReplayAsync(beforeReplay: () => scene.RunLibrary.SetSyncAsync(
            scene.RunLibrary.Runs.Single(run => run.Footage.Any(footage => footage.Locator == healer)).Id,
            healer,
            Sync.FromRecording(new FootageTime(93_300)),
            CancellationToken.None));
    }

    private static Task HoverSyncIconAsync(SnapshotScene scene, string name) =>
        SnapshotInput.HoverAsync(scene.Window, window => window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == name));

    // The Library with three Runs, the top one with its Log.
    // The three design Runs, and two more kept by an earlier session that ended otherwise.
    private static async Task LibraryWithOtherOutcomesAsync(SnapshotScene scene)
    {
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        await scene.OpenDesignRunsAsync();
        var kept = scene.LibraryStore.Runs.First();
        var others = new (string Id, Outcome Outcome, int Day)[]
        {
            ("01J0KEYAAAAAAAAAAAAAAAAAAB", new Outcome.Abandoned(), 7),
            ("01J0KEYAAAAAAAAAAAAAAAAAAC", new Outcome.Unknown(UnknownReason.LogWentSilent), 8),
        };
        foreach (var (id, outcome, day) in others)
        {
            scene.LibraryStore.Seed(
                kept with { Id = RunId.Parse(id), Summary = kept.Summary with { Outcome = outcome, CompletedAt = new DateTimeOffset(2026, 12, day, 21, 0, 0, TimeSpan.Zero) } });
        }

        await scene.Shell.Library.LoadAsync(CancellationToken.None);
    }

    private static async Task LibraryWithRecordedRunsAsync(SnapshotScene scene)
    {
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        await scene.OpenDesignRunsAsync();
        var kept = scene.LibraryStore.Runs.First();
        var recorded = new (string Id, string Dungeon, int Level, Outcome Outcome, int Day, TimeSpan Clear, bool Saved)[]
        {
            ("01J0KEYAAAAAAAAAAAAAAAAAAD", "Voidscar Arena", 16, new Outcome.Timed(), 15, TimeSpan.FromMilliseconds(1_673_391), Saved: true),
            ("01J0KEYAAAAAAAAAAAAAAAAAAE", "Murder Row", 18, new Outcome.Abandoned(), 16, TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(33), Saved: false),
        };
        foreach (var (id, dungeon, level, outcome, day, clear, saved) in recorded)
        {
            var runId = RunId.Parse(id);
            scene.LibraryStore.Seed(new RunRecord(
                runId,
                new RunOrigin.Recorded(runId),
                kept.Summary with
                {
                    Dungeon = dungeon,
                    Level = level,
                    Region = string.Empty,
                    Outcome = outcome,
                    CompletedAt = new DateTimeOffset(2026, 12, day, 23, 24, 14, TimeSpan.FromHours(1)),
                    ClearTime = clear,
                    Timer = null,
                    HasLog = true,
                    PlayedAs = "Pookiexo",
                },
                [new RunFootage(new FootageLocator.Local(id + ".mp4"), null, "Healer1", null)],
                new LogLocator.Local())
            {
                Video = new VideoState.Recorded(),
                Saved = saved,
            });
        }

        await scene.Shell.Library.LoadAsync(CancellationToken.None);
    }

    // The recorded Runs, and a key that was only logged: its capture never started, so it has a Log and no video.
    private static async Task LibraryWithTemporarySavedAndNoVideoAsync(SnapshotScene scene)
    {
        await LibraryWithRecordedRunsAsync(scene);
        var recorded = scene.LibraryStore.Runs.First(run => run.Origin is RunOrigin.Recorded);
        var id = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAG");
        scene.LibraryStore.Seed(recorded with
        {
            Id = id,
            Origin = new RunOrigin.Recorded(id),
            Summary = recorded.Summary with
            {
                Dungeon = "Den of Nalorakk",
                Level = 17,
                Outcome = new Outcome.Unknown(UnknownReason.LogWentSilent),
                CompletedAt = new DateTimeOffset(2026, 12, 16, 21, 2, 40, TimeSpan.FromHours(1)),
                ClearTime = TimeSpan.FromMinutes(34) + TimeSpan.FromSeconds(10),
            },
            Footage = [],
            Video = new VideoState.NoVideo("Screen capture didn't start"),
            Saved = false,
        });
        await scene.Shell.Library.LoadAsync(CancellationToken.None);
    }

    // The Footage text of the first row whose single cell matches: where its tooltip opens.
    private static Control FootageCellOf(Window window, Func<FootageCell, bool> match) =>
        window.GetVisualDescendants().OfType<TextBlock>().First(text =>
            text.IsEffectivelyVisible && FootageCellsText.GetCells(text) is [var cell] && match(cell));

    // The recorded Runs of the Library, and a key in the middle of being recorded for 12:04.
    private static async Task LibraryWhileRecordingAsync(SnapshotScene scene)
    {
        scene.RecorderSettingsStore.Saved = new RecorderSettings(AutoRecord: true, WowLogsFolder: "/mnt/games/World of Warcraft/_retail_/Logs");
        await LibraryWithYourRunsAsync(scene);
        scene.RecorderStatus.Current = new RecorderStatus.Recording(new RecordingKey("Voidscar Arena", 2923, 16), DesignTimeProvider.Now - new TimeSpan(0, 12, 4));
    }

    // The recorded Runs, with Voidscar Arena's video stopping at 12:40 because capture stopped, and Murder Row still Temporary.
    private static async Task LibraryWithPartialVideoAsync(SnapshotScene scene)
    {
        await LibraryWithRecordedRunsAsync(scene);
        var voidscar = scene.LibraryStore.Runs.First(run => run.Summary.Dungeon == "Voidscar Arena" && run.Origin is RunOrigin.Recorded);
        scene.LibraryStore.Seed(voidscar with { Video = new VideoState.Partial(FootageTime.FromSeconds(760), CaptureFailure.StoppedReason) });
        await scene.Shell.Library.LoadAsync(CancellationToken.None);
    }

    // The same Library, with the key's Log followed and its video stopped by capture stopping.
    private static async Task LibraryWhileVideoStoppedAsync(SnapshotScene scene)
    {
        await LibraryWhileRecordingAsync(scene);
        scene.RecorderStatus.Current = new RecorderStatus.Recording(new RecordingKey("Voidscar Arena", 2923, 16), DesignTimeProvider.Now - new TimeSpan(0, 12, 4), VideoStopped: true);
    }

    // The same Library, with the key's Log followed and no video made for it.
    private static async Task LibraryWhileLogOnlyAsync(SnapshotScene scene)
    {
        await LibraryWhileRecordingAsync(scene);
        scene.RecorderStatus.Current = new RecorderStatus.Recording(new RecordingKey("Voidscar Arena", 2923, 16), DesignTimeProvider.Now - new TimeSpan(0, 12, 4), LogOnly: true);
    }

    // The recorded Runs as Pookiexo, and a Raider.IO Run of a key that Pookiexo healed: both carry the person icon, the three others don't.
    private static async Task LibraryWithYourRunsAsync(SnapshotScene scene)
    {
        await LibraryWithRecordedRunsAsync(scene);
        var kept = scene.LibraryStore.Runs.First(run => run.Origin is RunOrigin.RaiderIo);
        scene.LibraryStore.Seed(kept with
        {
            Id = RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAF"),
            Origin = new RunOrigin.RaiderIo("season-design-1", 1004),
            Summary = kept.Summary with
            {
                CompletedAt = new DateTimeOffset(2026, 12, 14, 20, 30, 0, TimeSpan.Zero),
                Roster = [.. kept.Summary.Roster.Select(member => member.Role == PartyRole.Healer ? member with { Name = "Pookiexo" } : member)],
            },
        });
        await scene.Shell.Library.LoadAsync(CancellationToken.None);
    }

    private static async Task LibraryWithLogAsync(SnapshotScene scene)
    {
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        await scene.OpenDesignRunAsync(2);
        await scene.OpenDesignRunAsync(1);
        await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
    }

    private static void HoverTopRow(SnapshotScene scene) =>
        SnapshotInput.MoveMouseOver(scene.Window, window => window.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "Den of Nalorakk +24"));

    // The ⋯ of one row of the Library: every row has one.
    private static Button RowMenu(SnapshotScene scene, int row) => scene.Window.GetVisualDescendants().OfType<Button>()
        .Single(button => button.Name == "RunMenu" && button.DataContext == scene.Shell.Library.Runs[row]);

    // The control of that name that is on screen: every row has one, and most are hidden.
    private static T VisibleNamed<T>(SnapshotScene scene, string name)
        where T : Control => VisibleNamed<T>(scene.Window, name);

    private static T VisibleNamed<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name && control.IsEffectivelyVisible);

    // The next Log download stops after two requests and never finishes, so that its ring stays.
    private static void HoldDownload(SnapshotScene scene)
    {
        scene.LogSource.RequestsBeforeGate = scene.LogSource.Requests.Count + 2;
        scene.LogSource.Gate = new TaskCompletionSource().Task;
    }

    // The next Raider.IO request never answers, so that the refresh's ring stays.
    private static void HoldRefresh(SnapshotScene scene) => scene.RunOrigin.Gate = new TaskCompletionSource().Task;

    // Raider.IO now says the first design Run is one key level higher than its Log.
    private static void ListAsHigherKey(SnapshotScene scene)
    {
        var run = SnapshotScene.DesignRuns[0];
        var body = run.ToNode();
        body["mythic_level"] = run.Level + 1;
        scene.RunOrigin.Add(run.Origin, System.Text.Encoding.UTF8.GetBytes(body.ToJsonString()));
    }

    // A report of another key level, for a Log that doesn't match.
    private static void KnowOtherKeyLog(SnapshotScene scene) => scene.LogSource.Add(new WarcraftLogsReportJson
    {
        Code = SnapshotScene.OtherKeyReportCode,
        Fights = [new WarcraftLogsReportJson.Fight(2, KeystoneLevel: 23, KeystoneTime: 1862000, Zone: SnapshotScene.DesignRuns[0].Dungeon)],
    });

    private static Task OpenFlyoutAsync(SnapshotScene scene, Button button)
    {
        button.Flyout!.ShowAt(button);
        SnapshotInput.Settle();
        return Task.CompletedTask;
    }

    private static Task OpenFlyoutAsync(SnapshotScene scene, string name)
    {
        var button = scene.Window.GetVisualDescendants().OfType<Button>().Single(control => control.Name == name);
        button.Flyout!.ShowAt(button);
        SnapshotInput.Settle();
        return Task.CompletedTask;
    }

    // Hovers the first mark in view on the healer's Dispels & interrupts row that matches.
    private static Task HoverPressAsync(SnapshotScene scene, Func<PlayerPress, bool> match, TimelineRow on = TimelineRow.DispelsAndInterrupts)
    {
        var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
        var press = replay.Party.Presses(1, on, replay.ViewStart, replay.ViewStart + replay.ViewSpan).First(match);
        var y = replay.Layout.TopOf(on, 1) + (TimelineLayout.TrackedRowHeight / 2);
        return SnapshotInput.HoverAsync(
            scene.Window,
            window => window.GetVisualDescendants().OfType<TimelinePlot>().Single(),
            plot => new Point(new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width).XOf(press.Time), y));
    }

    // Run A with game data and OmniCD, its Replay sought to `at` ms from dungeonstart.
    private static async Task<ReplayViewModel> ReplayWithCooldownsAsync(SnapshotScene scene, long at)
    {
        scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        replay.SeekTo(new LogTime(at));
        return replay;
    }

    // The pointer on the healer's Casts row header, where its ⊘ and its filter appear.
    private static void HoverCastsHeader(SnapshotScene scene)
    {
        var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
        var headers = scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single();
        var casts = replay.Layout.TopOf(TimelineRow.Casts, 1) + (TimelineLayout.TrackedRowHeight / 2);
        scene.Window.MouseMove(headers.TranslatePoint(new Point(40, casts), scene.Window)!.Value);
        SnapshotInput.Settle();
    }

    // Opens the popover of the header button of that name.
    private static Task OpenLaneMenuAsync(SnapshotScene scene, string button)
    {
        VisibleNamed<Button>(scene, button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SnapshotInput.Settle();
        return Task.CompletedTask;
    }

    private static async Task TrackedTankAsync(SnapshotScene scene)
    {
        var replay = await ReplayWithCooldownsAsync(scene, 358_000);

        // The healer's lane makes way, so that the tank's rows are all on screen.
        replay.ToggleTrackedCommand.Execute(1);
        replay.ToggleTrackedCommand.Execute(0);
        await replay.SaveTask;
    }

    // The button over a lane's header, which tracks its player.
    private static Button LaneHeader(Window window, int lane) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "LaneToggle" && Equals(button.CommandParameter, lane));

    public static SnapshotState? Find(string name) => All.FirstOrDefault(state => state.Name == name);
}
