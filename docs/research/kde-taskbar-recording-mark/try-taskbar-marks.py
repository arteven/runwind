#!/usr/bin/env python3
"""Throwaway: try each candidate "recording" mark on KDE Plasma's Task Manager.

Not part of Runwind. Findings: docs/research/kde-taskbar-recording-mark.md (issue #156).

Needs: python-gobject (Gio) for the Unity signals, tk (tkinter) for the test window.
  Manjaro:  sudo pacman -S --needed python-gobject tk

Everything uses one fake app, "runwind-taskbar-test", so nothing touches the real Runwind entry.
Run these in order, each in its own terminal where noted.

  1. ./try-taskbar-marks.py window            # terminal A: opens a test window, WM_CLASS "RunwindTaskbarTest",
                                              #   NO .desktop file yet. Keep it open. Press SPACE in it to toggle
                                              #   a red-dot window icon (_NET_WM_ICON, via XWayland).
                                              #   Look at its Task Manager entry: does the icon change?
  2. ./try-taskbar-marks.py install-desktop   # terminal B: writes ~/.local/share/applications/runwind-taskbar-test.desktop
                                              #   (StartupWMClass=RunwindTaskbarTest, Icon=utilities-terminal), then
                                              #   KDE re-reads it. Close and reopen the test window (step 1) so the
                                              #   entry matches the .desktop file. Press SPACE again: does the icon
                                              #   still change now that a .desktop file matches?
  3. ./try-taskbar-marks.py badge 1           # terminal B: Unity count badge "1" on the entry; Ctrl+C removes it
     ./try-taskbar-marks.py badge 3
     ./try-taskbar-marks.py badge 0           # count 0 but visible: is it a "0" pill?
     ./try-taskbar-marks.py progress 0.6      # progress bar on the entry
     ./try-taskbar-marks.py urgent            # urgent highlight on the entry
     ./try-taskbar-marks.py all               # badge + progress + urgent together
     Also try with the test window minimised, and with the entry pinned (right-click, Pin to Task Manager).
     Also try with Do Not Disturb on (System Tray, bell icon): the source says the badge is suppressed.
  4. ./try-taskbar-marks.py remove-desktop    # cleanup; also close the window and delete the pin.

The badge/progress/urgent commands keep running: Plasma drops the entry's state when the sender leaves the bus.
"""
import os
import signal
import subprocess
import sys

APP_ID = "runwind-taskbar-test"
WM_CLASS = "RunwindTaskbarTest"
DESKTOP_PATH = os.path.expanduser(f"~/.local/share/applications/{APP_ID}.desktop")
DESKTOP = f"""[Desktop Entry]
Type=Application
Name=Runwind taskbar test
Exec=python3 {os.path.abspath(__file__)} window
Icon=utilities-terminal
StartupWMClass={WM_CLASS}
Categories=Utility;
"""


def unity_update(props):
    """Emit com.canonical.Unity.LauncherEntry.Update and stay on the bus until Ctrl+C."""
    import gi
    gi.require_version("Gio", "2.0")
    from gi.repository import Gio, GLib

    bus = Gio.bus_get_sync(Gio.BusType.SESSION)
    variant_props = GLib.Variant("a{sv}", props)
    args = GLib.Variant.new_tuple(GLib.Variant("s", f"application://{APP_ID}.desktop"), variant_props)
    bus.emit_signal(None, "/com/canonical/unity/launcherentry/1",
                    "com.canonical.Unity.LauncherEntry", "Update", args)
    bus.flush_sync()
    print(f"sent {props} from {bus.get_unique_name()}; Ctrl+C to clear")
    loop = GLib.MainLoop()
    signal.signal(signal.SIGINT, lambda *_: loop.quit())
    loop.run()


def window():
    import tkinter as tk

    root = tk.Tk(className=WM_CLASS)
    root.title("Runwind taskbar test (SPACE toggles red-dot window icon)")
    root.geometry("460x120")

    def icon(dot):
        img = tk.PhotoImage(width=64, height=64)
        # grey rounded-ish square
        img.put("#8899aa", to=(4, 4, 60, 60))
        if dot:
            r, cx, cy = 16, 46, 18
            for y in range(64):
                for x in range(64):
                    if (x - cx) ** 2 + (y - cy) ** 2 <= r * r:
                        img.put("#e5192b", (x, y))
        return img

    plain, dotted = icon(False), icon(True)
    state = {"dot": False}

    def toggle(_=None):
        state["dot"] = not state["dot"]
        root.iconphoto(True, dotted if state["dot"] else plain)  # sets _NET_WM_ICON under X11/XWayland
        label.config(text=f"window icon: {'RED DOT' if state['dot'] else 'plain'}")

    label = tk.Label(root, text="window icon: plain")
    label.pack(expand=True)
    root.iconphoto(True, plain)
    root.bind("<space>", toggle)
    root.mainloop()


def main():
    cmd = sys.argv[1] if len(sys.argv) > 1 else ""
    arg = sys.argv[2] if len(sys.argv) > 2 else None
    if cmd == "window":
        window()
    elif cmd == "install-desktop":
        os.makedirs(os.path.dirname(DESKTOP_PATH), exist_ok=True)
        with open(DESKTOP_PATH, "w") as f:
            f.write(DESKTOP)
        subprocess.run(["kbuildsycoca6"], check=False)
        print(f"wrote {DESKTOP_PATH}; reopen the test window")
    elif cmd == "remove-desktop":
        if os.path.exists(DESKTOP_PATH):
            os.remove(DESKTOP_PATH)
        subprocess.run(["kbuildsycoca6"], check=False)
        print("removed")
    elif cmd in ("badge", "progress", "urgent", "all"):
        import gi
        gi.require_version("GLib", "2.0")
        from gi.repository import GLib
        if cmd == "badge":
            n = int(arg or 1)
            props = {"count": GLib.Variant("x", n), "count-visible": GLib.Variant("b", True)}
        elif cmd == "progress":
            props = {"progress": GLib.Variant("d", float(arg or 0.5)), "progress-visible": GLib.Variant("b", True)}
        elif cmd == "urgent":
            props = {"urgent": GLib.Variant("b", True)}
        else:
            props = {"count": GLib.Variant("x", 1), "count-visible": GLib.Variant("b", True),
                     "progress": GLib.Variant("d", 0.5), "progress-visible": GLib.Variant("b", True),
                     "urgent": GLib.Variant("b", True)}
        unity_update(props)
    else:
        print(__doc__)
        sys.exit(1)


if __name__ == "__main__":
    main()
