---
name: code-review
description: >-
  Points a MedLink LIS code review at the combined code-security-reviewer agent.
  Do not start a separate code-only review.
---

# Code review

Run agent `code-security-reviewer` (`.cursor/agents/code-security-reviewer.md`). One pass covers code, security, and `dotnet test MedLink.LIS.sln`. The worker writes the tests. A missing or failing test is Critical. Do not launch a second reviewer.
