# Repo security settings

Runwind is a public repo. These settings are applied with `gh api` (they are not code) and are recorded here so they can be re-applied or audited. Checked 2026-12-10.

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
