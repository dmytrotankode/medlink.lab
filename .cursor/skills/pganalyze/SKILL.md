---
name: pganalyze
description: >-
  Incident-only pointer. LIS slow SQL is EXPLAIN on local database lis, not the
  evomis database in pganalyze.
---

# pganalyze

Launch agent `pganalyze` only when the user asked about slow SQL. Local checks use `EXPLAIN` on `lis` at `localhost:5434`. Do not cite the evomis database as if it were LIS. See `.cursor/agents/pganalyze.md`.
