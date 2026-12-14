---
name: commit-push
description: Commit the current changes with a message that describes them, then push to the remote. Use at the end of a turn that changed files, or when the user asks to commit and push.
---

# Commit and push

Commit everything this turn changed in the repository, with a message that describes the change, and push it.

## Steps

1. Run `git status --porcelain` and `git diff` (and `git diff --staged`). If nothing changed, stop and say so.
2. Check what is about to be committed. **Never stage** secrets or local files: `.env` (but `.env.example` is fine), `appsettings.*.local.json`, `*.pfx`, `*.key`, `bin/`, `obj/`, `node_modules/`, `.angular/`, `dist/`. If such a file shows up untracked and `.gitignore` does not cover it, add it to `.gitignore` instead of committing it.
3. Stage the relevant files by name (`git add <paths>`), not `git add -A` blindly.
4. Write the commit message from the actual diff:
   - First line in English, Conventional Commits style, at most 72 characters: `feat(catalog): add product filters endpoint`, `fix(orders): return 409 on stale rowVersion`, `docs: update work plan`, `test(orders): add bulk update tests`, `chore: ...`, `refactor: ...`.
   - The scope is the area that changed: `catalog`, `cart`, `orders`, `payments`, `admin`, `db`, `web`, `docs`.
   - If the change is not trivial, add a blank line and 1–4 short bullet lines saying what changed and why.
   - If the turn worked on a task from `docs/work-plan.html`, mention its id (for example `T-11`).
   - End the message with:
     `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`
5. `git commit`. If a pre-commit hook fails, fix the problem and commit again (a new commit, never `--amend` of a pushed commit). Never use `--no-verify`.
6. Push:
   - If the branch has an upstream: `git push`.
   - If it has none but a remote exists: `git push -u origin <current-branch>`.
   - If there is no remote at all: do not create one. Tell the user the commit is local only.
   - Never `--force`. If the push is rejected because the remote is ahead, run `git pull --rebase`, resolve only trivial conflicts, and push again; otherwise stop and tell the user.
7. Report in one line: the commit hash, its first line, and whether it was pushed.
