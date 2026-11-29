---
name: git-worktree
description: >-
  Ask where to edit before the first MedLink LIS change: current checkout,
  recreate the branch from origin/feedback, or laboratory-wt.
---

# Git worktree

Before the first file edit, planner, or worker, ask. Do not pick the folder yourself.

## Ask first

AskQuestion. Title: `Где делать задачу`. Do not ask in chat text.

Prompt: `git branch --show-current`, the branch you would create, and whether `git status --porcelain` is dirty.

| id | label |
| --- | --- |
| `current` | `Сделать в текущей ветке` |
| `recreate` | `Пересоздать ветку` |
| `worktree` | `Сделать в laboratory-wt` |

- `current` — edit this checkout. No checkout and no worktree.
- `recreate` — on the primary clone, create a branch from `origin/feedback`. This card allows `checkout -b`. If the tree is dirty, stop. Do not discard changes and do not delete the old branch.
- `worktree` — `C:\Users\Bridge\source\repos\laboratory-wt\<branch>`. Pass `WORKTREE_ROOT` into every subagent. Do not add that folder as a second workspace root unless they picked this option.

Skip the card when this chat already answered it for this task, or the user named the place («в этой ветке», «пересоздай ветку», «в laboratory-wt»).

`current` on `feedback` or `main` is a place to edit, not a place to commit. The committer creates a working branch before the commit.

## Branch names

- Jira ticket: `ML-7040` with no extra prefix.
- Bugfix without a ticket: `bugfix/DD_MM_YYYY`.
- Do not create `release/*` from evomis `phrm-prod` in this repo.

## Layout

```text
C:\Users\Bridge\source\repos\laboratory                 # primary
C:\Users\Bridge\source\repos\laboratory-wt\<branch>    # one folder per task
```

Sanitize `/` in folder names to `-`.

Reuse a worktree that already has this ticket. Otherwise:

```powershell
git worktree add -b ML-7040 "C:\Users\Bridge\source\repos\laboratory-wt\ML-7040" origin/feedback
```

After add, copy the ignore file so the worktree does not index seed dumps:

```powershell
Copy-Item "C:\Users\Bridge\source\repos\laboratory\.cursorignore" "C:\Users\Bridge\source\repos\laboratory-wt\ML-7040\.cursorignore" -Force
```

Do not delete `.cursorignore`. Do not commit on `feedback` or `main` inside the worktree either. Start the task branch from `origin/feedback`.

## Who edits where

| Role | Duty |
| --- | --- |
| Parent | Ask, then create the worktree only after `worktree`. |
| worker | Edit only the place named. Stop if the prompt has no choice. |
| planner, reviewer | Read and `git -C` that tree. |
| qa | On a worktree, return `SKIPPED`. Port 8085 is the primary checkout. |
| committer | `git -C <WORKTREE_ROOT>`. The card shows that path. |
| database | Migrations go in that tree's `src/MedLink.LIS.Api/Migrations`. |
