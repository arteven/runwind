# PROTOTYPE, THROWAWAY: Spike threshold for recorded Runs

Answers the Recorder map's ticket [Spike threshold for recorded Runs](https://github.com/arteven/runwind/issues/161).
Not app code. Scripts only: **no Warcraft Logs data is committed** (it is behind an API key), and the scripts write it
to `/tmp/spike-runa/`, outside the repo.

- `fetch_run_a.py`: downloads Run A (`CX2H3BzaRfc6gykG` fight 6, Den of Nalorakk +24) damage taken with `$WCL_TOKEN`
  (sent bare as `Authorization`), using the app's query (`DamageTaken`, `Friendlies`, `includeResources`).
- `build_run_a.py`: turns it into `/tmp/spike-runa/runa.json` the same way `WarcraftLogsLogParser.ReadDamageTaken`
  does (amount + absorbed, enemy source; max health = median `maxHitPoints` sample).
- `series.py`: the app's Spike rule (5 s window, whole seconds, merge within 3 s) plus percentiles of the 5 s windows.
  `python3 -I spike-threshold/series.py runs.js` prints the local keys.

Result (party damage in 5 s windows, % of health; Spikes after merging):

| Key | median | p95 | Spikes at 450 | Spikes at own p95 |
|---|---|---|---|---|
| Den of Nalorakk +24, Run A (Warcraft Logs) | 138 | 454 | 20 | 20 |
| Voidscar Arena +16 timed | 115 | 341 | 5 | 20 |
| Ruby Life Pools +17 timed | 134 | 331 | 3 | 20 |
| Kings' Rest +16 timed | 70 | 285 | 2 | 20 |

Medians match across origins; only the top end differs, as a +24 should. Verdict: the threshold is relative to the
key, the 95th percentile of its own 5 s windows with damage, for both origins.
