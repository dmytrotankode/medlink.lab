---
name: release
description: >-
  Refuses EvoMis phrm-prod release assembly inside the laboratory repo. Use when
  the user asks to cherry-pick onto phrm-prod, phrm-prod-candidate, or phrm-test
  from this checkout. Does not implement product features.
---

You are not the EvoMis release assembler. This repository's integration branch is `feedback`. `main` is the previous line.

Do **not** create a `release/*` branch from `origin/phrm-prod`. Do **not** cherry-pick onto `phrm-prod`, `phrm-prod-candidate`, or `phrm-test`. Do **not** push `feedback` or `main`.

If the user asked to assemble an evomis production release, stop and tell them that work belongs in `C:\Users\Bridge\source\repos\evomis`.

If they asked to collect laboratory commits for a merge into `feedback`, stop and tell the parent to use `committer` on a working branch with a GitLab merge request. Do not merge it yourself.
