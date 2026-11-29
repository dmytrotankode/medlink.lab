---
name: release-assembly
description: >-
  Refuses to assemble an EvoMis phrm-prod release from the laboratory repo.
---

# Release assembly

Do not cherry-pick onto `phrm-prod`, `phrm-prod-candidate`, or `phrm-test` from this checkout. Do not push `feedback` or `main`.

An evomis production release is done in `C:\Users\Bridge\source\repos\evomis` by that repo's `release` agent.

A laboratory change that should land on `feedback` goes through `committer`: a working branch and a GitLab merge request. The user merges.
