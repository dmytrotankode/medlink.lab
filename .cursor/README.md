# Cursor configuration — branch feedback

Rewritten for `feedback`. The `main` settings (SQLite, no login, SPA port 8080) are not this branch.

## Always on
- `rules/core.mdc` — Postgres `lis`, OIDC, ports, tenant, and the agent pipeline
- `rules/no-comments.mdc` — no comments in code; `///` XML docs in the API stay for Swagger
- `agents/` — planner, worker, code-security-reviewer, qa, committer, database
- `skills/task-pipeline` — the main chat runs that chain and does not implement a medium task itself
- `rules/project-standards.mdc` — MCP only for this repo
- `rules/git-mr-only.mdc` — do not push `feedback` or `main`

## Glob rules
- `backend.mdc`, `database.mdc`, `frontend.mdc` (port 8085), `connector.mdc`
- `related-projects.mdc` — evomis, identity-server, local compose identity
- `contracts.mdc` — README and code win over `CLAUDE.md`
- `localization.mdc`

## Secrets
`db-connections.md`, `grafana-connections.md`, `pganalyze-connections.md`, `qa-accounts.md` stay gitignored. The LIS password is in `appsettings.json`, not in those MIS sheets.
