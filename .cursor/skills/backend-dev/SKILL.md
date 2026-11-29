---
name: backend-dev
description: >-
  MedLink LIS API conventions for the worker: .NET 8, tenant scope, DTOs,
  record_state, Ukrainian messages, tests in MedLink.LIS.Tests.
---

# Backend

- Project: `src/MedLink.LIS.Api`. Shared rules: `src/MedLink.LIS.Core`. Guide data: `src/MedLink.Guide` (`GuideDbContext`, no migrations).
- Controllers return DTOs. A query has a tenant. Lists are paged. No query in a loop.
- `record_state` 2 is active, 4 is deleted. Match `is_deleted` only where the entity already has it.
- Auth stays. Tests that need a user send `X-Test-User`.
- Ukrainian messages come from the assembly's resource: `ApiText.Text("Key")` / `ApiText.Format("Key", ...)`, or `t('Key')` in the SPA. A literal in code is Critical.
- No comments in code. `//`, `/* */`, and commented-out blocks are not written, and the plain comments in an edited file are removed in the same pass. `///` XML docs in `src/MedLink.LIS.Api` stay: Swagger reads them.
- The worker writes a test in `tests/MedLink.LIS.Tests` for every behavior change before handoff. The code-security-reviewer runs `dotnet test MedLink.LIS.sln` and does not write the missing test.
- `dotnet build MedLink.LIS.sln` is allowed. Do not start a second process on port 5055.
- Do not log tokens, connection strings, or patient names.
