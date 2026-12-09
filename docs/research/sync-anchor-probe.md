# Sync anchor probe: where `dungeonstart` falls in the Footage

> **Raw responses removed.** `fixtures/*.ndjson` (Warcraft Logs event streams) were taken out of the branch history: they need an API key to fetch, so they are not published. Re-fetch them in the sandbox with `$WCL_TOKEN`.

Probed 2026-12-09. Question: where does the Warcraft Logs `dungeonstart` event (`CHALLENGE_MODE_START`, equal to
`fight.startTime`) land in the Footage, relative to the visible key start: loading screen, 10 s countdown, barrier.
The [Warcraft Logs probe](https://github.com/arteven/runwind/blob/research/warcraftlogs-probe/docs/research/warcraftlogs-probe.md#2-key-start-what-fightstarttime-marks)
**inferred** that the timer starts about 8.2-8.4 s after `dungeonstart`. Nobody had checked that against the video.

Samples (same as the probe):
- **A:** Den of Nalorakk +24. Log `CX2H3BzaRfc6gykG` fight 6, logged by Shadarek. Footage: Twitch `2949567253`
  (Pookiexo, Resto Shaman). Cross-check: Twitch `2949565599` (Charrend, Sub Rogue, same Run), called **C** below.
- **B:** Den of Nalorakk +24. Log `Rq8vjW6TXLaMwYPA` fight 1, logged by TomElvis. Footage: Twitch `2942510403`
  (Xhanon, Resto Shaman). The VOD was still up.

"Log time" below is ms (or s) since `dungeonstart`. "Footage time" is seconds from VOD start, the timebase of
Raider.IO's offsets. Values marked **[Inferred]** are not direct measurements.

## Answers

1. **`dungeonstart` lands right after the loading screen, on the first frame of the countdown, and ~9.0 s before the countdown hits zero.**
   In all three POVs it falls 0.08-0.21 s after the first in-world frame, within ±0.1 s of the first visible
   countdown digit ("9"; the "10" passes under the loading screen).
2. **Δ depends on which "timer start" you mean:**

   | | A | B | C (A, 2nd POV) |
   |---|---|---|---|
   | Countdown zero − `dungeonstart` (Footage) | **+8.96** (own casts) / +8.91 (server cues) | **+9.04** / +9.01 | **+9.04** / +8.93 |
   | Official timer start − `dungeonstart` (from `keystoneTime`, Log only) | **+8.202** | **+8.398** | (= A) |
   | Official start, from the Footage completion frame | +8.22 | +8.42 | - |

   - The countdown-zero offset is **the same on both Runs within ~0.1 s: 9.0 ± 0.1 s**.
   - The official clock (`keystoneTime`) is **not** the same: 8.20 vs 8.40 s. It starts **~0.6-0.75 s before the
     countdown reaches zero** on screen. The Footage confirms this independently: the frame where the tracker shows
     the final time (28:27.2 on A, 27:18.1 on B), minus the official run time, lands 0.70 s (A) and 0.72 s (B) before
     the countdown-zero frame.
3. **The cleanest cue to mark is a countdown digit change.** The red digit in the screen centre changes on a single
   frame, exactly once a second, with the same phase on every POV. So any flip gives countdown zero (flip to *k* at
   time *t* → zero at *t* + *k*), and then **`dungeonstart` ≈ zero − 9.0 s**. Why not the other cues:
   - The barrier "drop" is client-dependent. On A it is a 2-frame crossfade +0.57 s after zero. On B it is a gradual
     fade over about +0.4…+1.0 s. On C it is gone about +0.45 s after zero.
   - The digit "1" stays on screen until the barrier is gone, so "the countdown disappears" is the barrier cue again.
   - The tracker addon's `0:00 → 0:01` flip is at +8.58 s on A and +8.96 s on B. Its integer ticks jitter: on B two
     consecutive flips were 0.8 s apart.
   - The first in-world frame after the loading screen is crisp, and `dungeonstart` came 0.08-0.21 s after it here.
     But it depends on each PC's load time (A and C, same Run, differ by 65 ms), so it is a fallback.
4. **Raider.IO's offset lands 1.1-2.4 s after `dungeonstart`, during the countdown:**

   | | Rio offset | − `dungeonstart` | − countdown zero | − official start |
   |---|---|---|---|---|
   | A | 11797 | +2.44 | −6.52 | −5.76 |
   | B | 794 | +1.44 | −7.60 | −6.96 |
   | C | 11931 | +1.09 | −7.95 | - |

   It is a whole-second seed that is 1-2.5 s late for `dungeonstart`, and the error varies by POV.
5. **No Log event marks the timer or the barrier.** I read every event (`All`, friendly and hostile) from −30 s to
   +20 s on A and from report start to +20 s on B:
   - `dungeonstart` has 5 `combatantinfo` events at the same ms. B also has a `zonechange` at +0.996 s.
   - Between +8.0 and +9.7 s there are only player actions. A: Immolation Aura +8.469, Dash +8.691, Shadow Dance
     +8.836, Vengeful Retreat +9.709. B: Spirit Walk expiring +8.353 (cast at +0.352), Grappling Hook +9.015.
     These are people reacting to the barrier. Nothing is common to both Logs.
   - The batches of enemy `applybuff` events (A +18.36 s, B +15.78 s) are NPCs coming into the logger's range. They
     are not a timer signal.
6. **Drift: one constant offset holds to ±30 ms on A and ±65 ms on B over ~28 min.** A key-start anchor is
   ~0.1 s off by the end of B. A linear fit over own-cast anchors gives:
   - **A:** +24.5 ppm. Residuals 9 ms rms, max 21 ms. An anchor taken at key start is 32 ms off at the end.
   - **B:** −60.8 ppm. Residuals 13 ms rms, max 38 ms. An anchor taken at key start is **109 ms (6-7 frames) off** at
     the end.
   - Server-originated cues agree: Bloodlust buff at +34 s vs +1436 s gives −85 ms on B. The completion frames match
     the fitted line within 20 ms.
   - The cause is presumably clock skew between the logger's PC and the streamer's encoder **[Inferred]**.

### Surprises

- **Own-action cues lead server-originated cues by ~30-110 ms.** On the POV's own screen, a cast bar or GCD swipe
  starts when the key is pressed (client-predicted). The Log gets the same cast only after it goes through the server
  to the logger. Buffs, deaths and the completion banner come from the server to both clients. So Sync measured on
  own casts puts `dungeonstart` earlier than Sync measured on server events:

  | POV | Own casts | Server cues | Gap |
  |---|---|---|---|
  | A | 11794.555 | ≈11794.61 | ~55 ms |
  | B | 792.560 | ≈792.59 | ~30 ms |
  | C | 11929.91 | 11930.02 | ~110 ms |

  The gap is roughly the POV player's round trip **[Inferred]**. For a healer reviewing their own casts, own-cast
  Sync is the one that makes their cast bars line up with the Log.
- **A's playlist carries `EXT-X-PROGRAM-DATE-TIME`** (B's and C's don't). Wall clock at A's `dungeonstart` frame:
  06:51:30.141Z. The WCL wall clock of `dungeonstart` (report `startTime` + 3 847 369 ms) is 06:51:29.825Z, so they are
  0.32 s apart. Where the tag exists, it alone would give Sync to ~0.3 s. Single sample.
- **The loading screen lasts 1.70 s on both Pookiexo and Xhanon, and 1.65 s on Charrend.** The countdown "10" always
  passes during the load.

## Method

### Footage timebase

- Resolve with `yt-dlp -g` (no mpv ytdl hook) and download the 10 s TS segments named in `index-dvr.m3u8` with curl.
- Decode the concatenated segments with `ffmpeg -copyts`. **Footage time = video PTS − PTS of the first video frame
  of `0.ts`.** That first PTS is 64.066 s on A and 62.033 s on B and C, the same offsets the ytdl hook adds.
- I checked it against the second clock, the cumulative `#EXTINF` sum, at every segment used:
  - On B the sum crosses irregular segments (10.367, 10.65, … s). `742.116` cumulative = PTS `804.149` − 62.033, and
    the same holds at 1382.483, 1782.483 and 2412.766.
  - On A, 11740.000 ↔ 11804.066 − 64.066.
- Frames are 59.94 fps and TS timestamps are ms-rounded. Each Footage time below is the **first frame that shows the
  change**. The real event lies in the 16.7 ms before it.
- **[Inferred]** mpv with the direct m3u8 starts `time-pos` at the earliest stream, audio (64.034 s on A, 62.017 s
  on B and C). So its `time-pos` is VOD time **+32 ms (A) / +16 ms (B, C)**: 1-2 frames, matching the smoke test's
  0.03 / 0.016 s.

### Log → Footage anchors

Footage time − Log time (s) for an event gives a `dungeonstart` estimate, T0.

- **Own cast starts.** These are the main anchors:
  - A: Pookiexo's cast bar. The first frame showing an empty bar is a `begincast`; a bar that resets is a chained
    `begincast`.
  - B and C: no cast bar is visible on screen. I used the global cooldown swipe on the action bars instead: a spike
    in the mean absolute frame difference (`frames.py` + `match.py`). Each spike was matched to the nearest
    `begincast` or instant `cast`.
  - Periodic small spikes every 2 s at keyframe boundaries are below the threshold.
- **Server-originated cues:** the Bloodlust buff icon appearing, the POV's health bar emptying on death, and the
  completion frame (tracker shows the exact final time).

### Run A anchors (Pookiexo POV, T0 = Footage − Log)

| Log event | Log (s) | Footage (s) | T0 |
|---|---|---|---|
| Chain Heal `begincast` (cast bar appears) | 40.293 | 11834.850 | 11794.557 |
| Chain Lightning `begincast` | 41.639 | 11836.216 | 11794.577 |
| Chain Lightning `begincast` (bar restarts) | 43.043 | 11837.600 | 11794.557 |
| Chain Lightning `begincast` (bar restarts) | 44.444 | 11839.000 | 11794.556 |
| Chain Heal / Healing Wave `begincast` | 304.916 / 310.909 | 12099.466 / 12105.466 | 11794.550 / .557 |
| Healing Wave `begincast` | 602.675 | 12397.233 | 11794.558 |
| 4 casts at +1001…+1011 s | | | 11794.570….587 |
| 3 casts at +1341…+1354 s | | | 11794.573….601 |
| 5 casts at +1669…+1682 s | | | 11794.589….607 |
| **Fit (19 anchors)** | | | **11794.555 + 24.5 ppm** |
| *Server:* Bloodlust buff icon (Pookiexo's own lust) | 38.566 | 11833.216 | 11794.650 |
| *Server:* Pookiexo dies (health bar empties) | 618.839 | 12413.466 | 11794.627 |
| *Server:* Pookiexo dies again | 1490.067 | 13284.700 | 11794.633 |
| *Server:* completion, tracker shows 28:27.2 (`dungeonend`) | 1685.419 | 13480.033 | 11794.614 |

### Run A: the key start sequence

Log column uses T0 = 11794.555 (own casts). Subtract ~0.055 s for server-cue Sync.

| Moment | Footage (s) | Log (s) | Method / uncertainty |
|---|---|---|---|
| Loading screen, first frame | 11792.700 | −1.855 | hard cut, ±1 frame |
| Loading screen, last frame | 11794.383 | −0.172 | hard cut |
| First in-world frame | 11794.400 | −0.155 | hard cut |
| **`dungeonstart`** | **11794.555** | **0** | own-cast fit ±0.01; server cues say 11794.61 ± 0.04 |
| First countdown digit ("9") | 11794.550 | −0.005 | ±1 frame |
| Digit 9 → 8 | 11795.516 | +0.961 | ±1 frame; all flips at .516 |
| Rio offset | 11797 | +2.445 | - |
| `keystoneTime` start, from completion frame | 11802.816 | +8.261 (+8.22 drift-corrected) | 13480.033 − (1707.217 − 2 × 15) |
| `keystoneTime` start, Log only | - | +8.202 | `dungeonend` − `keystoneTime` + 30 s |
| Tracker `0:00 → 0:01` | 11803.133 | +8.578 | ±1 frame; addon integer tick |
| Last digit "1" appears | 11802.516 | +7.961 | from the .516 flip phase, seen on 0.5 s sheets |
| **Countdown zero** | **11803.516** | **+8.961** | digit phase; a cyan "Den of Nalorakk +24" label appears 1 frame later (11803.533) |
| Barrier gone | 11804.083-11804.116 | +9.53-9.56 | 2-frame crossfade; NPC speech bubble same moment |
| Last boss dies (`dungeonencounterend`) | ~13479.6 | 1684.997 | coarse |
| Completion (`dungeonend`, tracker shows 28:27.2) | 13480.033 | 1685.478 (fit predicts 13480.015) | ±1 frame |

The tracker's integer flips stay phase-locked over the whole Run: `0:01` at 11803.133 and `28:27` (1677 s + 30 s
penalty) at 13479.200. That is 1676.067 s of Footage for 1676 s of game time.

### Run C (Charrend POV of Run A): cross-check

| Moment | Footage (s) | − T0 own (11929.91) | − T0 server (11930.02) |
|---|---|---|---|
| Loading screen | 11928.166-11929.800 | | |
| First in-world frame | 11929.816 | −0.09 | −0.20 |
| First digit (fades in) | ~11930.03 | +0.12 | +0.01 |
| Digit 6 → 5 | 11933.950 | | |
| **Countdown zero** (label appears) | **11938.950** | **+9.04** | **+8.93** |
| Barrier haze gone | ~11939.40 | +9.5 | +9.4 |
| Rio offset | 11931 | +1.09 | +0.98 |

Anchors:
- Own GCD: Slice and Dice +7.244 → 11937.150 (during the countdown) and Sap +20.806 → 11950.716. The rest of
  Charrend's action bar is too busy for the diff method.
- Server: Pookiexo's Bloodlust buff appears on Charrend's screen at 11968.583.

C − A Footage offset, by cue:

| Cue | C − A (s) |
|---|---|
| Same Bloodlust buff on both screens | 135.367 |
| Own casts | 135.35 |
| Countdown zero | 135.434 |
| Loading end | 135.416 |

So two POVs of one Run agree on countdown zero to within ~0.07 s after mapping through the Log.

### Run B anchors and key start (Xhanon POV)

- Own GCD anchors: 37 in total, at +30…+45, +600…+612, +1000…+1008, +1433…+1440 and +1629…+1643 s. Fit
  **T0 = 792.560 − 60.8 ppm**. The 11 early anchors span 792.548-792.571.
- Server cues:

  | Cue | Footage (s) | T0 |
  |---|---|---|
  | Bloodlust buff at +34.257 | 826.850 | 792.593 |
  | Bloodlust buff at +1436.358 | 2228.866 | 792.508 (drift-corrected 792.595) |
  | Completion (tracker 27:18.1) at +1646.501 | 2438.983 | 792.482 (fit predicts 2438.961) |

Log column uses T0 = 792.560. Subtract ~0.03 s for server-cue Sync.

| Moment | Footage (s) | Log (s) | Method / uncertainty |
|---|---|---|---|
| Loading screen, first frame | 790.783 | −1.777 | hard cut |
| First in-world frame | 792.483 | −0.077 | hard cut |
| **`dungeonstart`** | **792.560** | **0** | own-cast fit ±0.01; server cues 792.59 |
| First countdown digit ("9") | 792.650 | +0.090 | ±1 frame |
| Digit 9 → 8 | 793.600 | +1.040 | ±1 frame |
| Rio offset | 794 | +1.440 | - |
| `keystoneTime` start, from completion frame | 800.880 | +8.320 (+8.42 drift-corrected) | 2438.983 − 1638.103 (0 deaths) |
| `keystoneTime` start, Log only | - | +8.398 | `dungeonend` − `keystoneTime` |
| Tracker `0:00 → 0:01` | 801.516 | +8.956 | ±1 frame; next flip 802.533 |
| **Countdown zero** | **801.600** | **+9.040** | digit phase; "Den of Nalorakk +24" label appears on this frame |
| Barrier fades | ~802.0-802.6 | +9.4…+10.0 | gradual, no clean frame |
| Completion (tracker shows 27:18.1) | 2438.983 | 1646.423 (fit predicts 2438.961) | ±1 frame |

## Figures

Each image shows the frame before and the first frame of the change, labelled with Footage time (h:mm:ss.ms).

| | |
|---|---|
| A, loading screen in/out | ![](sync-anchor-probe/A-loading-start.jpg) ![](sync-anchor-probe/A-loading-end.jpg) |
| A, first digit and the 9 → 8 flip | ![](sync-anchor-probe/A-countdown-first-9.jpg) ![](sync-anchor-probe/A-countdown-flip-9-8.jpg) |
| A, countdown zero: the "1" stays and the label appears | ![](sync-anchor-probe/A-countdown-zero.jpg) |
| A, barrier crossfade | ![](sync-anchor-probe/A-barrier-gone.jpg) |
| A, tracker `0:00 → 0:01` (0.38 s before zero) | ![](sync-anchor-probe/A-tracker-0-01.jpg) |
| A, anchor: Chain Heal cast bar first frame | ![](sync-anchor-probe/A-anchor-chainheal-castbar.jpg) |
| A, anchor: Bloodlust buff icon | ![](sync-anchor-probe/A-anchor-bloodlust-buff.jpg) |
| A, completion: 28:27 → 28:27.2 | ![](sync-anchor-probe/A-completion.jpg) |
| B, loading end; countdown zero label | ![](sync-anchor-probe/B-loading-end.jpg) ![](sync-anchor-probe/B-countdown-zero.jpg) |
| B, completion 27:18.1 | ![](sync-anchor-probe/B-completion.jpg) |
| C, 6 → 5 flip | ![](sync-anchor-probe/C-countdown-flip-6-5.jpg) |

## For the Sync ticket

- Anchor the Log side at `dungeonstart`. To place it from a visual mark, mark any **countdown digit flip** and use
  `dungeonstart = flip + k − 9.0 s`, where *k* is the digit shown after the flip. Expect ±0.1 s.
- Two fallbacks, both coarser:
  - First in-world frame after the loading screen, + 0.15 s (±0.1 s, PC-dependent).
  - Raider.IO offset − ~2 s (±1.5 s).
- The official timer starts ~0.7 s before countdown zero and varies by ~0.2 s between Logs. It is a worse anchor
  than `dungeonstart`, whose position against the countdown is stable.
- For frame accuracy, Sync from one of the POV's own casts. A cast bar or GCD swipe start equals the `begincast`
  time to ±1 frame. Server-originated cues sit 30-110 ms later.
- A single offset drifts by up to ~0.1 s over a 28 min Run (B). If Runwind ever wants frame accuracy late in a Run,
  it needs a second anchor (linear Sync) or re-anchoring per Pull.

## Reproduce

- Helpers are in [`sync-anchor-probe/scripts/`](sync-anchor-probe/scripts/):
  - `seg.py`: map VOD time to segments and download them.
  - `sheet.sh`: contact sheets labelled with VOD time.
  - `frames.py`: per-frame luma and diff of a crop.
  - `match.py`: match diff spikes to own casts.
  - `fit.py`: the drift fits, with the anchor data.
  - `ev.py`: print WCL events with names.
  - `figs.sh`: the figures above.
- They assume a work dir `/tmp/sap`. WCL queries use `wcl.sh` / `page.sh` / `q_events.graphql` from the probe branch.
- [`sync-anchor-probe/fixtures/`](sync-anchor-probe/fixtures/) holds every Log event around key start:
  - A: −30 s … +20 s.
  - B: report start … +20 s.
- Cost: about 12 WCL points. Media stayed in `/tmp`.
