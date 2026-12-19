# Marking Runwind's KDE Task Manager entry while it records

Research for [#156](https://github.com/arteven/runwind/issues/156). Done 2026-12-19 from source only: nothing was run (no display here), so how each mark looks is read from QML, not seen. Claims are tagged **verified** (read in the source cited) or **inferred** (reasoning from source, or no source). The [script](kde-taskbar-recording-mark/try-taskbar-marks.py) settles the visual questions on the desktop.

## Short answer

- Use the `com.canonical.Unity.LauncherEntry` D-Bus signal with `count=1, count-visible=true`. Plasma draws a **count badge**: a small accent-coloured pill with the number "1" at the top-right of the entry's icon. It is not a red dot, and cannot be one: the badge always shows a number and takes no colour from the sender.
- It needs an **installed `.desktop` file** that the entry matches (via app id or `StartupWMClass`), and the signal's sender must **stay on the D-Bus session bus** for as long as the mark should show.
- A **runtime window-icon change cannot give a red dot on an installed app**: once a `.desktop` file matches, Plasma shows the `.desktop` icon and ignores the window's icon. Avalonia 12.2.1 also reaches the compositor only for XWayland windows (see below).
- Unverified: exact look, whether a count badge reads as "recording" at the user's icon size, behaviour under Do Not Disturb on the user's Plasma version.

## Sources and versions

Read on 2026-12-19 from the GitHub mirrors of the KDE repositories (`invent.kde.org` returned 403 to this sandbox), at their master heads: [KDE/plasma-desktop](https://github.com/KDE/plasma-desktop) `3a02123`, [KDE/plasma-workspace](https://github.com/KDE/plasma-workspace) `bd061d4` (version string 6.8.80, the development line after 6.8), [KDE/kwin](https://github.com/KDE/kwin) `30b050e`, [KDE/kirigami](https://github.com/KDE/kirigami); [AvaloniaUI/Avalonia](https://github.com/AvaloniaUI/Avalonia) at tag `12.2.1`; [wayland-protocols 1.44](https://gitlab.freedesktop.org/wayland/wayland-protocols) via Debian's package (gitlab.freedesktop.org is blocked here). The user's installed Plasma is **unverified**; the mechanisms below are old (see per-row notes), but master was read, not their release.

## 1. What the Task Manager honours

| Mechanism | Plasma version | On the entry | Source |
|---|---|---|---|
| `com.canonical.Unity.LauncherEntry` `Update`: `count` + `count-visible` | Long-standing: `smartlauncherbackend.cpp` header says 2016 (Plasma 5). **verified** in master | Count badge on the icon, and the same number in the tooltip header (first window only) | `applets/taskmanager/smartlauncherbackend.cpp`, `qml/TaskBadgeOverlay.qml`, `qml/ToolTipInstance.qml` |
| same signal: `progress` + `progress-visible` | same | A progress bar drawn over the entry's frame (0-100 %, no indeterminate state) | `qml/TaskProgressOverlay.qml` |
| same signal: `urgent` | same | The entry switches to the "attention" frame, the same as a window demanding attention | `qml/Task.qml` states block (`name: "attention"`) |
| Window icon set at runtime: `xdg-toplevel-icon-v1` (native Wayland) | KWin 6.3 (first tag containing the commit "Implement xdg_toplevel_icon", 2024-11-05, is v6.2.90) | Changes KWin's window icon, **but the Task Manager ignores it when a `.desktop` file matches** (next section) | `kwin/src/wayland/xdgtoplevelicon_v1.cpp`, `kwin/src/xdgshellwindow.cpp` `updateIcon()` |
| Window icon set at runtime: `_NET_WM_ICON` (XWayland windows) | Old | Same: KWin's `X11Window::getIcons()` returns early with the `.desktop` icon when one matches | `kwin/src/x11window.cpp` `getIcons()` |
| Window title | n/a | **Inferred**: Task Manager shows the title in the tooltip and, in the non-icon-only variant, as the entry label (`model.display` in `Task.qml`) | `qml/Task.qml` |

All **verified** unless noted. Details that matter:

- **The badge is a number, in the default colour.** `TaskBadgeOverlay.qml` draws a `Kirigami.Badge` with `text` = the count and no `type` or colour set. Kirigami's default type is `Information` (`templates/Badge.qml`), whose colour comes from the theme's active/accent colour (`controls/Badge.qml`), not red. The overlay also cuts a hole in the icon behind the badge (`KGraphicalEffects.BadgeEffect`). It is only created when the entry's icon is at least small-icon height. With `count=0` and `count-visible=true` the text is "0" (the text is `unreadCount.toLocaleString(...)`); there is no number-less dot.
- **Settings can hide it.** `Backend::count/countVisible` return 0/false when the user has turned off "badges in Task Manager" (default on, `badgesettings.kcfg`), when the app is in the per-app badge blacklist, or when **Do Not Disturb** is active (`doNotDisturbMode()`). Progress and urgent are not subject to these checks.
- **The sender's bus connection owns the state.** `Update` handlers record `message().service()` (the sender's unique bus name) and watch it with a `QDBusServiceWatcher`; when that name disappears the entry's launcher state is removed (`onServiceUnregistered`). So a one-shot `gdbus emit`/`dbus-send` shows and then clears; the app must hold its session-bus connection open. Clearing explicitly: send `count-visible=false` (the appium test does exactly this).
- **The object path is irrelevant.** The backend subscribes with no path or sender filter (`sessionBus.connect({}, {}, "com.canonical.Unity.LauncherEntry", "Update", ...)`), and Plasma's own test uses `/com/canonical/unity/launcherentry/1` (`appiumtests/applets/taskmanagertest.py`). The signal body is `(s uri, a{sv} props)`; props are `count` (int64), `count-visible`, `progress` (double 0..1), `progress-visible`, `urgent` (bool).

### Which icon a running window shows

- **Task Manager** (`libtaskmanager/waylandtasksmodel.cpp`, `Private::icon()`): returns `appData(window).icon` if not null; the window's own icon is used **only as a fallback** when no `.desktop` file was matched. `appDataFromService()` (`tasktools.cpp`) fills `icon` from the matched service's `Icon=`. So: matched `.desktop` file, the `.desktop` icon; none, the window icon. This is the same for pinned launchers (always the `.desktop` icon). **verified**
- **KWin** also prefers the `.desktop` icon for its own window icon (`X11Window::getIcons()` returns early when `iconFromDesktopFile()` is non-empty; `XdgToplevelWindow::updateIcon()` prefers the client's custom icon, then the `.desktop` icon). It forwards `Window::iconChanged` to the Task Manager over `org_kde_plasma_window` (`window.cpp`, `plasmawindowmanagement.cpp`). **verified**
- The protocol itself only says the icon "may be shown in window switchers, window overviews and taskbars" and that clearing it resets to the application's `.desktop` icon (`xdg-toplevel-icon-v1.xml`); a taskbar may ignore it. **verified**

Consequence: a red-dot window icon would show on the Task Manager only if Runwind has **no** matching `.desktop` file, which also breaks pinning, the app menu and the badge itself. Not a viable route for an installed app.

## 2. Avalonia 12.2.1 on Linux

- **Default is X11, so under a Wayland session Runwind is an XWayland client.** `Avalonia.Desktop`'s `UsePlatformDetect()` calls `UseX11()` on Linux and references only `Avalonia.X11` (`src/Avalonia.Desktop/AppBuilderDesktopExtensions.cs` and `.csproj` at tag 12.2.1). Runwind's `Program.cs` uses `UsePlatformDetect()`. **verified**
- A separate **`Avalonia.Wayland`** project exists at 12.2.1 (NuGet versions 12.1.0 to 12.2.2 exist), enabled with `.UseWayland()` or `.UsePlatformDetect().UseWaylandWithFallback()` (`AvaloniaWaylandPlatformExtensions.cs`). Its **`WindowImpl.SetIcon` is an empty method** at 12.2.1 and still on master, so `Window.Icon` never reaches the compositor there. It sets `xdg_toplevel.set_app_id` from `WaylandPlatformOptions.AppId` (default: the entry assembly name). **verified**
- **X11:** `Window.Icon` is bound to the platform window and re-applied on every change (`Window.cs`: `CreatePlatformImplBinding(IconProperty, SetEffectiveIcon)`); `X11Window.SetIcon` writes `_NET_WM_ICON` (or deletes it for null). So a runtime `Window.Icon` change does reach KWin under XWayland. It just does not change the entry when a `.desktop` file matches (section 1). **verified**
- **X11 app identity:** `WM_CLASS` is set with `res_name` = `$RESOURCE_NAME` or the process name, and `res_class` = `X11PlatformOptions.WmClass` (default: entry assembly name), overridable per window with `X11Properties.SetWmClass` (`X11Window.cs`, `X11Platform.cs`). Avalonia sets no `_KDE_NET_WM_DESKTOP_FILE`. **verified**

## 3. What each mechanism needs

| | Unity count/progress/urgent | Window icon change |
|---|---|---|
| Installed `.desktop` file | **Required.** The URI is looked up with `KService::serviceByStorageId` (the `application://` prefix is stripped); no file, the update is dropped with a warning (`Failed to find service for Unity Launcher`) | Must be **absent** for the icon to show (section 1) |
| Matching the window to the file | The entry's `LauncherUrlWithoutIcon` must be `applications:<menuId>` of that same file, so the window must match the `.desktop` file as below | n/a |
| App id / class | See below | See below |
| D-Bus | Own connection held open; any object path | none (X11 property, or `xdg_toplevel_icon_v1` request) |
| Pinned launcher vs. running window | Works on both: every Task with the same storage id gets the state (`Item::init`/`populate`); a running window **without** a matched `.desktop` file has an empty launcher URL, so no badge | Running window only |

How a window is matched to a `.desktop` file (`libtaskmanager/tasktools.cpp` `serviceFromMetadata`, then KWin `x11window.cpp`), in order: app id equals the file's desktop-entry name (case-insensitive); `StartupWMClass` equals the window's `WM_CLASS` name, then class; app id equals `Name=`; a `BAMF_DESKTOP_FILE_HINT`/`APPDIR` environment hint; then the process command line against `Exec=`. For an XWayland window KWin first looks for `_KDE_NET_WM_DESKTOP_FILE`, then the GTK application id, then `StartupWMClass == res_name` only. **verified**. For Runwind the practical rule is: ship `runwind.desktop` with `StartupWMClass=` equal to the `WM_CLASS` Avalonia sets (assembly name by default, or set it explicitly with `X11Properties.SetWmClass`). Process name vs. assembly name when launched as `dotnet Runwind.dll` is **inferred**, so set both explicitly or check with `xprop WM_CLASS` on the desktop.

## 4. Recommendation

1. **Unity `LauncherEntry` count badge** is the closest thing available: `count=1`, `count-visible=true` while recording, `count-visible=false` when it stops. It is a number pill at the icon's corner, in the accent colour, not a red dot. If a number reads wrong for "recording", this is the limit of the mechanism; there is no dot, shape or colour option.
2. Optional extras on the same signal: `urgent=true` (an attention-coloured entry frame; probably too loud for a state that lasts an hour) and `progress` (a fill bar, only meaningful if there is a known duration).
3. Ship a `.desktop` file with `StartupWMClass` and make sure the signal URI matches its id (`application://runwind.desktop`). Hold the D-Bus connection for the process lifetime. Under Plasma's Do Not Disturb the count badge is suppressed, so it cannot be the only recording indicator.
4. Do not rely on `Window.Icon` for this. If a true red-dot icon is wanted, the only reliable route is a different window title or an in-window indicator.
5. The in-app cost: Avalonia has no D-Bus emit API for this, so a small D-Bus client library (for example Tmds.DBus.Protocol) is needed; **inferred**, not investigated.

## 5. Try it on the desktop

[`kde-taskbar-recording-mark/try-taskbar-marks.py`](kde-taskbar-recording-mark/try-taskbar-marks.py) opens a Tk test window (XWayland, WM_CLASS `RunwindTaskbarTest`, the same path Avalonia takes) and emits each candidate for a fake app `runwind-taskbar-test`; it does not touch the real Runwind entry. The signal emission was checked here against a private D-Bus session with `dbus-monitor`; the window and Plasma's rendering could not be run.

```bash
sudo pacman -S --needed python-gobject tk      # if not already installed
cd docs/research/kde-taskbar-recording-mark     # from a checkout of this branch
./try-taskbar-marks.py window            # terminal A, leave open; press SPACE to toggle a red-dot window icon
./try-taskbar-marks.py install-desktop   # terminal B; then close and reopen the window; press SPACE again
./try-taskbar-marks.py badge 1           # then: badge 3, badge 0, progress 0.6, urgent, all  (Ctrl+C clears each)
./try-taskbar-marks.py remove-desktop    # cleanup
```

What to look for: (a) does SPACE change the entry icon before `install-desktop`, and not after (expected from source); (b) what `badge 1` looks like at the panel's icon size, with the entry running and pinned; (c) the effect with Do Not Disturb on (expected: no badge, from source).
