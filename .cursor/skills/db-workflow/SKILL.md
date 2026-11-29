---
name: db-workflow
description: >-
  Local MedLink LIS database lis on localhost:5434. SELECT without asking.
  Schema changes are EF migrations for LisDbContext. Writes need a yes.
---

# Database workflow

Runtime database: PostgreSQL `lis`, host `localhost`, port `5434`.

Read `ConnectionStrings:DefaultConnection` from `src/MedLink.LIS.Api/appsettings.json` in the shell. Do not print the password. Client: `C:\Program Files\PostgreSQL\18\bin\psql.exe`.

- `SELECT`, `EXPLAIN`, `\d`: run them. Do not ask.
- INSERT, UPDATE, DELETE, DDL: show the statement and wait for yes. Agent: `database`.
- A product schema change is an EF migration under `src/MedLink.LIS.Api/Migrations` for `LisDbContext`. `dotnet ef` needs `--context LisDbContext` because `GuideDbContext` is also discovered.
- Do not read whole `*.Designer.cs` files or `LisDbContextModelSnapshot.cs`.
- Do not use the evomis-test or prod connection for a LIS question. Those strings live in `.cursor/db-connections.md` for MIS questions only.
