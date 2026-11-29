---
name: git-commit
description: >-
  MedLink LIS git commit. AskQuestion before any git write. Do not commit on
  feedback or main. A push opens a GitLab merge request into feedback.
---

# Git commit

Launch `committer` without a `model` argument.

## Before committing

1. `code-security-reviewer` returned **Готово к коммиту**, or the user said to skip the review.
2. `qa` returned `PASSED`, `OTHER_TASK`, or `SKIPPED`, or the user chose `skip`, or the place is `laboratory-wt`. `FIX_IN_THIS_TASK`, `NEED_API_RESTART`, `NEED_2FA`, and `BLOCKED` block the commit.
3. AskQuestion `Подтверждение коммита` before `git add`. Wait. Do not ask in chat text.

## Inspect

If `WORKTREE_ROOT` is set, prefix git with `git -C <WORKTREE_ROOT>`.

```powershell
git status --short
git diff --staged
git branch --show-current
```

## Branch

Never commit on `feedback`, `main`, `master`, or `develop`. If that is the current branch, create a working branch from HEAD and say so on the card:

- Ticket the user named: `ML-7040`.
- Otherwise: `bugfix/DD_MM_YYYY`.

Creating that branch is allowed only after the card's answer is `commit` or `commit_push_mr`.

## Jira

When the branch or the user message contains `\b([A-Z][A-Z0-9]+-\d+)\b`:

1. `getAccessibleAtlassianResources` once if `cloudId` is unknown.
2. `getJiraIssue` read-only. Walk `parent.key` up to 5 levels.
3. Subject prefix is the parent chain plus the ticket: `ML-6445/ML-7040: …`. No parent → `ML-7040: …`.
4. The subject describes the diff, not the Jira title pasted whole.
5. On auth failure, call `mcp_auth` once. If it still fails, the card says `Jira: недоступна` and the subject uses the branch name.

Do not edit, transition, or create Jira issues here. After a successful push, one comment: `Что сделано` / `Как проверить`.

## Message

```
<prefix>: <imperative English summary>
```

English. Imperative (`add`, `fix`, `update`). Prefer a subject under 72 characters after the prefix.

## Stage

`git add` only the files in the card. Do not stage `.env`, `.cursor/db-connections.md`, tokens, or `bin/` / `obj/`.

## Push and MR

Only when the card answer is `commit_push_mr`.

```powershell
git push -u origin HEAD
.\.cursor\scripts\gitlab-mr.ps1 -Create -Source <branch> -Target feedback -Title "<subject>" -DescriptionFile <utf8 file>
```

Project default in the script is `it4med/laboratory/laboratory`. Reuse an open MR for this source (`-Update -Iid`) instead of creating a second one. Then `-Show` and check that Cyrillic survived.

Do not push `feedback` or `main`. Do not force-push. Do not merge the MR.

If the user asked to update from `feedback` first: `git fetch origin feedback` and `git merge origin/feedback --no-edit`. Resolve hunk by hunk. Never take a whole file with `--ours` or `--theirs`.
