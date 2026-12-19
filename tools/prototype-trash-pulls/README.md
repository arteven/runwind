# PROTOTYPE, THROWAWAY: trash Pulls and Spikes of a recorded Run

Answers the Recorder map's ticket "Trash Pulls and Spikes of a recorded Run": which rule cuts a recorded key's trash into
Pulls, what each is called, and which damage counts toward Spikes. Not app code.

- `index.html`: open it in a browser (double-click). The logic is the first `<script>` block (`PullRules`), pure and liftable.
- `runs.js`: five real keys from the sample combat logs, built by `extract.py`.
- `extract.py`: `python3 -I extract.py runs.js artifacts/combatlog/WoWCombatLog-*.txt` (logs are gitignored).
