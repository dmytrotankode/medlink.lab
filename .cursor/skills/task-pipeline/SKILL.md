---
name: task-pipeline
description: >-
  MedLink LIS pipeline for medium or large tasks: planner, worker,
  code-security-reviewer, qa on localhost:8085, committer. Ask current checkout,
  recreate from origin/feedback, or laboratory-wt first, then whether to test QA.
---

# Task Pipeline Orchestration

The main chat runs this pipeline. It does not implement a medium or large task itself.

## When to use it

- **Medium / large** (always): several layers, an EF migration, a non-trivial bug, a new endpoint, a refactor.
- **Small** (no planner): a typo or an obvious one-file edit. Still run `code-security-reviewer` before a commit. If the change is visible, ask `Где тестировать QA`.

`grafana` and `pganalyze` start only when the user reported an incident or asked for Grafana or slow SQL. Do not start them next to the planner on an ordinary task.

## Main chat

After each subagent, one short Russian note: the agent name and what it did. After the last agent, one summary (files, what changed, risks, how to test on API 5055, SPA 8085, identity 5001, database `lis` on 5434).

If a better way exists, AskQuestion `Есть вариант лучше` before the planner. Options: `as_asked` — `Сделать как я написал`; `better` — `Сделать лучше (Recommended)`. Wait. If there is no better way, do not open the card.

Do **not** set `model` on Task.

## Pipeline

```
User request
    → planner
    → worker
    → code-security-reviewer
    → qa (local or skip)
    → committer
```

## Step 0: Where to edit

AskQuestion `Где делать задачу` before planner or worker. Skill `git-worktree`.

1. `git branch --show-current` goes in the card.
2. `current` → primary checkout. No worktree.
3. `recreate` → new branch from `origin/feedback` on the primary clone. Do not discard a dirty tree.
4. `worktree` → `C:\Users\Bridge\source\repos\laboratory-wt\<branch>`. Put `WORKTREE_ROOT` in every subagent prompt.

Skip the card when this chat already has an answer, or the user already named the place.

## Step 1: Planner

```
Task: planner
Prompt:
"Goal: <user request>
WORKTREE_ROOT: <absolute path or primary checkout>
Produce T1…Tn according to .cursor/agents/planner.md.
Stack: .NET 8, Vue 2, Quasar 1.15.3, PostgreSQL lis on localhost:5434, OIDC https://localhost:5001, SPA 8085.
Ukrainian text a user reads comes from the resource for its assembly: `ApiText` over `Localization/ApiText.resx` in the API, `$t()` over `src/i18n/locales/uk.json` in the SPA. A file in the diff moves its literals in the same change; see `localization.mdc`.
SELECT on local lis without asking. Do not query evomis-test or prod.
Do not edit files. Do not commit."
```

## Step 2: Worker

```
Task: worker
Prompt:
"Execute T1…Tn in order. Do not commit.
WORKTREE_ROOT: <absolute path or primary checkout>
Plan:
<paste planner output>
dotnet build of MedLink.LIS.sln is allowed. Do not start a second API on 5055.
You write the tests in tests/MedLink.LIS.Tests for every behavior change. A task is not done without that test. API tests that need a user send X-Test-User. Do not leave tests for the reviewer. The reviewer runs dotnet test MedLink.LIS.sln.
No comments in code: no //, /* */, or <!-- -->, none in tests either. Remove plain comments in the files you touch. Keep /// XML docs in src/MedLink.LIS.Api for Swagger.
Ukrainian text goes to the assembly resource (ApiText for the API, uk.json for the SPA), and every edited file loses its literals. Run node tools/i18n/refresh-baseline.mjs after extracting.
Schema changes are EF migrations for LisDbContext only."
```

The worker ends with `Ready for code-security-reviewer`.

## Step 3: Review

One `code-security-reviewer`. Do not launch a separate code or security agent.

```
Task: code-security-reviewer
Prompt:
"Review the diff in one pass per .cursor/agents/code-security-reviewer.md.
A behavior change without a new or updated test in tests/MedLink.LIS.Tests is Critical. You do not write the test; send it back to the worker.
A comment added in the diff is Important. A commented-out block is Critical. Do not flag /// XML docs in src/MedLink.LIS.Api.
Run dotnet test MedLink.LIS.sln. A failure is Critical. Skip the run only for comments, .cursor, or docs, and say Тесты: не запускались.
Then mark each plan item done, partial, or missing. A partial or missing item is Critical.
Plan:
<T1…Tn or 'no plan'>
WORKTREE_ROOT: <path or primary>
Report in Russian: Critical / Important / Nice to have, test result, plan coverage, verdict."
```

Critical findings go back to `worker`, then review again. Maximum 2 loops, then ask the user. The verdict must be **Готово к коммиту** before QA and the committer, unless the user said to commit without review.

## Step 4: QA

AskQuestion `Где тестировать QA` unless this task already has an answer.

| id | label | meaning |
| --- | --- | --- |
| `local` | `На локалке (http://localhost:8085)` | this working tree |
| `skip` | `Не тестировать` | go to committer |

On `laboratory-wt` offer only `skip`. There is no LIS stand to test instead.

Skip QA without launching it when the user chose `skip`, the place is a worktree, or the diff is not user-visible.

Before `local`, one short request each to `http://localhost:8085` and `http://localhost:5055`. If one does not answer, say which and do not start QA.

```
Task: qa
Prompt:
"Follow .cursor/agents/qa.md.
QA_TARGET: local
API_RESTART: <confirmed | not_needed | ask>
LOGIN: lab.admin@medlink.local
ROUTE: <path from the diff>
LABEL: <Ukrainian control>
ESOZ: <yes | no>
Plan done_when:
<paste>
Do not edit code. Do not commit. Return one STATUS.
Read .cursor/agents/qa-ehealth.md only when ESOZ is yes."
```

Frontend-only diffs (`src/MedLink.LIS.Web` only) pass `API_RESTART: not_needed`.

| QA returns | Parent does |
| --- | --- |
| `NEED_API_RESTART` | Wait until the user writes `перезапустил`. Resume the same QA. |
| `NEED_2FA` | Wait until the user writes `прошел`. Resume. |
| `PASSED` | Note, then committer. |
| `FIX_IN_THIS_TASK` | Worker, reviewer, QA again. Max 2 loops. |
| `OTHER_TASK` | Show it. Do not call worker. Continue to committer. |
| `BLOCKED` | Stop. Do not commit. |
| `SKIPPED` | Committer. |

Do not copy the demo password into the prompt or the chat.

## Step 5: Committer

```
Task: committer
Prompt:
"Follow .cursor/agents/committer.md and .cursor/skills/git-commit/SKILL.md.
Do not commit on feedback or main. Create a working branch first if that is the current branch.
Open AskQuestion Подтверждение коммита and wait.
commit_push_mr pushes only the working branch and opens a GitLab MR into feedback.
Do not push feedback, main, or evomis phrm-* branches."
```

## Guardrails

1. Chat in Russian. Code and commit subjects in English. UI text in Ukrainian.
2. `dotnet test` and `dotnet build` of this solution are allowed. Do not build evomis. Do not start a second API on 5055.
3. `SELECT` on local `lis` does not need a question. Writes do. Do not point LIS queries at evomis-test or prod.
4. Never push `feedback` or `main`. The user merges the MR.
5. A request to assemble `phrm-prod` is agent `release`, which refuses and points at the evomis repo.
6. Git inspection: `origin/feedback`, the current branch, and its parent. Never `--all`.
