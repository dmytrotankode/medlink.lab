# How Cursor works on branch feedback

Rules load from `.cursor/rules/*.mdc`.

Medium or large work does not stay in the main chat. Skill `.cursor/skills/task-pipeline/SKILL.md` runs `.cursor/agents/`: planner, then worker, then code-security-reviewer, then qa, then committer. A one-file fix may be edited here, and still goes through the reviewer before a commit.

## On every request
- `core.mdc`, `project-standards.mdc`, `git-mr-only.mdc`, `no-comments.mdc`
- Treat a SQLite / no-login instruction as the old `main` line. This branch is Postgres `lis` and OIDC.
- Standards MCP: `.cursor/mcp.json`, cache `.setting/config.json`.

## When the files match
- `src/**/*.cs` → `backend.mdc` and `database.mdc` on Data/Migrations
- `src/MedLink.LIS.Web/**` → `frontend.mdc`
- `src/MedLink.LabConnector/**` → `connector.mdc`

## Do not load up front
- Migration Designer files, `lis-db/`, `db/postgres/medlink_lis_schema.sql`
- `.cursor/db-connections.md` except through the shell when a MIS query needs a password
