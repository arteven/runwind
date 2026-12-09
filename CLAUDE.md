## Subagents

Delegate to a subagent whenever a piece of work can run on its own: independent tasks in parallel, broad searches, reading across many files, and research. Keep in the main session only what needs the conversation's context or a decision from the user. Pick the model to fit the work:

- **`sonnet`**: the default workhorse. Use it for implementation, tests, refactors and most delegated tasks.
- **`haiku`**: easy tasks and exploration. Use it for finding files or code, quick lookups, summarising, mechanical edits, and running a series of commands (builds, test runs, `mise` tasks) that report back with a short summary of what passed and what failed.
- **`opus`**: heavy reasoning. Use it for code review (both the Standards and Spec axes), architecture and seam design, hard debugging, and judging trade-offs.

## Coding standards

[`CODING_STANDARDS.md`](CODING_STANDARDS.md) is binding for all code and is what `code-review` checks against.

## Landing changes

Never push to `master`. Every change, docs included, lands through a pull request from its own branch and is squash-merged by the owner once CI is green. `mise run ci` runs the same checks locally.

## Committed data

The repo is public, so every commit on every branch, including `research/*`, `prototype/*` and `spike/*`, carries only **pseudonymised** or synthetic player data:
- Before committing, replace character names, Battle.net tags, guild names and Twitch/YouTube channel and video ids with stable fake values (`Healer1`, `Tank1`, …).
- Keep raw Raider.IO and Warcraft Logs responses, stream frames and credentials in a scratch folder outside the repo, and link to findings rather than to raw dumps.

Test fixtures follow the stricter rules in `CODING_STANDARDS.md` (Tests → Fixtures).

## Agent skills

### Issue tracker

Issues are tracked in GitHub Issues for `arteven/runwind` via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Default vocabulary: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.
