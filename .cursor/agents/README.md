# Agent pipeline (medium / large tasks)

Use this when the request is **medium or large**. A one-file obvious fix: the main chat may edit it, then still run `code-security-reviewer` before a commit.

```
User request
    → planner                       plan + T1…Tn (no product edits)
    → worker                        implement tasks and write tests in tests/MedLink.LIS.Tests
    → code-security-reviewer        MANDATORY code + security review, then dotnet test MedLink.LIS.sln
    → qa                            local site http://localhost:8085 — primary checkout only
    → committer                     git commit, and optionally push + GitLab MR
```

`database` for SQL writes against local `lis`. `release` refuses evomis `phrm-*` assembly. Every agent may `SELECT` local `lis` on `localhost:5434`. Credentials stay in `appsettings.json`. Do not print them. Do not query evomis-test or prod for a LIS question.

Do not start `grafana` or `pganalyze`, and do not discover their MCP tools, unless the user reported an incident or explicitly asked to check Grafana or slow SQL.

## Subagent model

Do **not** pass `model` when launching Task. Subagents use the model selected in the chat panel.

## Main chat

The user states the task here. This chat orchestrates. It does not implement a medium or large task. After each subagent, one short Russian note. After the last agent, one summary. Ukrainian text a user reads comes from the resource for its assembly: `Localization/ApiText.resx` in the API, `src/i18n/locales/uk.json` in the SPA. See `localization.mdc`.

The user's requested approach is the floor. If a better way exists, open an **AskQuestion** card before planner or worker (title `Есть вариант лучше`, options `Сделать как я написал` / `Сделать лучше`). Do not ask that choice in chat text. If there is no better way, skip the card.

## Parent responsibilities

0. Before planner or worker, open AskQuestion `Где делать задачу` (skill `git-worktree`): `Сделать в текущей ветке`, `Пересоздать ветку`, or `Сделать в laboratory-wt`. Wait. Do not add `laboratory-wt` as a second workspace root unless they pick `worktree`.
1. Medium/large: call **planner** first.
2. Pass the plan to **worker**. Do not commit in the worker.
3. Then **code-security-reviewer**. One pass. Critical findings, including a planned item that is missing or only partial, go back to the worker (max 2 loops).
4. Then **qa**, only on the primary checkout, and only when the change is visible in the UI or API. AskQuestion `Где тестировать QA`: `local` (`http://localhost:8085`) or `skip`. On `laboratory-wt` offer only `skip`.
5. Then **committer**. The card has three choices: `Сделать коммит`, `Сделать коммит, пуш и merge request`, `Не коммитить`. Do not commit on `feedback` or `main`. Do not push those branches. Target MR branch is `feedback`.

## Commit message

```
<parent-keys/target-branch>: <imperative English summary>
```

When the branch is not a Jira key, the prefix is the branch name.
