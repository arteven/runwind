## Subagents

Delegate to a subagent whenever a piece of work can run on its own: independent tasks in parallel, broad searches, reading across many files, and research. Keep in the main session only what needs the conversation's context or a decision from the user. Pick the model to fit the work:

- **`sonnet`**: the default workhorse. Use it for implementation, tests, refactors and most delegated tasks.
- **`haiku`**: easy tasks and exploration. Use it for finding files or code, quick lookups, summarising, mechanical edits, and running a series of commands (builds, test runs, `mise` tasks) that report back with a short summary of what passed and what failed.
- **`opus`**: heavy reasoning. Use it for code review (both the Standards and Spec axes), architecture and seam design, hard debugging, and judging trade-offs.

## Coding standards

[`CODING_STANDARDS.md`](CODING_STANDARDS.md) is binding for all code and is what `code-review` checks against.

## Seeing the app

[`docs/dev/snapshots.md`](docs/dev/snapshots.md): `mise run snapshot <state>` renders a screen state to a PNG headless, and every state has a golden image. Compare a UI change with its board by eye, add a state for each board state you draw, and regenerate goldens with `mise run goldens`.

## Design guidelines

[`docs/dev/designs/GUIDELINES.md`](docs/dev/designs/GUIDELINES.md) is binding for every screen, design board and UI prototype: a clean desktop tool, with detail and status behind icons and tooltips.

## Landing changes

Never push to `master`. Every change, docs included, lands through a pull request from its own branch and is squash-merged by the owner once CI is green. `mise run ci` runs the same checks locally.

## Committed data

The repo is public. Anything anyone can see without an API key may be committed on any branch: character and guild names, Raider.IO responses, Log codes, Twitch/YouTube links and stream frames.

Data behind an **API key** stays out of every commit on every branch, including `research/*`, `prototype/*` and `spike/*`:
- Warcraft Logs API responses, and files built from them in bulk (event dumps, prototype data). Keep them in a gitignored folder or a scratch folder outside the repo; they re-download in the sandbox with `$WCL_TOKEN`.
- Credentials and tokens.

Test fixtures are the one exception: pseudonymised sample Runs, under the rules in `CODING_STANDARDS.md` (Tests → Fixtures).

## Agent skills

### Issue tracker

Issues are tracked in GitHub Issues for `arteven/runwind` via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Default vocabulary: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.
