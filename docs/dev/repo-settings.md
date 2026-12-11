# Repo settings

Runwind is a public repo. The security settings below and the merge rules on `master` are applied with `gh api` (they are not code) and are recorded here so they can be re-applied or audited. Checked 2026-12-10.

| Setting | Value |
|---|---|
| Secret scanning | enabled |
| Secret scanning push protection | enabled |
| Dependabot alerts | enabled |
| Actions approval for fork PR workflow runs | `all_external_contributors` (every outside collaborator, every time) |

## Apply

```bash
gh api -X PATCH repos/arteven/runwind --input - <<'JSON'
{"security_and_analysis":{"secret_scanning":{"status":"enabled"},"secret_scanning_push_protection":{"status":"enabled"}}}
JSON
gh api -X PUT repos/arteven/runwind/vulnerability-alerts
gh api -X PUT repos/arteven/runwind/actions/permissions/fork-pr-contributor-approval -f approval_policy=all_external_contributors
```

## Verify

```bash
gh api repos/arteven/runwind --jq '.security_and_analysis | {secret_scanning: .secret_scanning.status, push_protection: .secret_scanning_push_protection.status}'
gh api repos/arteven/runwind/vulnerability-alerts -i | head -1   # 204 = enabled, 404 = disabled
gh api repos/arteven/runwind/actions/permissions/fork-pr-contributor-approval
```

The `security_and_analysis` readout can lag a few seconds behind the write; re-read before assuming a setting didn't stick.

## Merge rules on `master`

A PR with green CI is the only way into `master`, and `master` history is one squashed commit per PR. Applied 2026-12-10 as ruleset `master` (id 29240197); the body is [`master-ruleset.json`](master-ruleset.json).

| Rule | Value |
|---|---|
| Pull request required | yes, 0 approvals |
| Allowed merge method | squash only |
| Required status checks | `Linux` and `Windows` (the job names in `.github/workflows/ci.yml`, from GitHub Actions app 15368), not strict |
| Force-push and deletion | blocked |
| Bypass | repository admin role, always |
| Repo merge settings | merge commits and rebase merging disabled |

The check names are the workflow's job `name:` values. Renaming a job blocks every PR until the ruleset is updated.

### Apply

```bash
gh api -X POST repos/arteven/runwind/rulesets --input docs/dev/master-ruleset.json   # to change it: PUT .../rulesets/<id>
gh api -X PATCH repos/arteven/runwind -F allow_merge_commit=false -F allow_rebase_merge=false
```

### Verify

```bash
gh api repos/arteven/runwind/rules/branches/master   # the effective rules: pull_request, required_status_checks, deletion, non_fast_forward
gh api repos/arteven/runwind --jq '{allow_squash_merge,allow_merge_commit,allow_rebase_merge}'
```

Don't test with a real push to `master`: the admin bypass would let it land. Test with a throwaway PR whose required check fails; `gh pr merge --squash` (without `--admin`) must refuse.

