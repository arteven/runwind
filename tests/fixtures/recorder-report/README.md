# Recorder report sample

What `mise run recorder-report` is tried against in tests: a session of two keys, as the Recorder's diagnostic log and the Library would hold it.

- `recorder-20261220.log`: the Recorder's diagnostic log. Written by hand in the wording `docs/dev/recorder-smoke.md` lists, not copied from a real session. Murder Row +18 is timed, with a walk out and back in (a second start line); Voidscar Arena +16 is abandoned. Frame-rate lines come every second while a key records.
- `library/<id>/run.json`: the two Runs, in the real Library folder format, with the Sync a Recording gets from its clocks. Their Footage is `../footage/clip-30fps-2s.mp4` (name `clip-30fps-2s.mp4`), so a test passes `footage/` as the recordings folder. The Syncs put Key start 1.5 s and 0.8 s into that 2 s clip. They have no Log slice, which the report doesn't read, so `hasLog` is false.

Nothing here comes from a real player: the Run ids, the roster (`Healer1`) and the times are made up.
