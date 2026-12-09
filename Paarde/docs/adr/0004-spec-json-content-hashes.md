# 4. Phase approvals are content hashes in `spec.json`

**Status:** Accepted, 2026-12-08 (`specs/sdd-workflow/` R7)

## Context

A spec is written in three phases (Requirements, Design, Tasks), and each must be approved
before the next one can be drafted and before anything is built. Approval has to:

- be stored with the spec, so it's committed and shared, not kept in one person's settings;
- notice when an approved file is later edited (in Paarde, another editor, or by a `git pull`);
- survive a checkout on another OS.

## Decision

Each spec folder gets a small `spec.json`:

```json
{ "version": 1, "kind": "full",
  "phases": { "requirements": { "approvedAt": "…", "sha256": "…" }, "design": null, "tasks": null } }
```

- The hash is SHA-256 of the file with line endings normalized to `\n` and trailing whitespace
  at the end of the file removed (`SpecContentHash`).
- For `tasks.md`, every `[x]` is read as `[ ]` before hashing. Ticking tasks off while building
  doesn't un-approve the plan; editing the tasks does.
- A phase whose file no longer matches its hash shows as **Changed** and has to be approved again.
- A missing, empty or unreadable `spec.json` means "nothing approved" and never crashes the app.
  Writes are atomic (temp file, then rename). An unknown `version` is read on a best-effort basis
  and isn't overwritten unless the user changes an approval.

## Alternatives considered

- **Front matter in each Markdown file:** clutters the documents and makes the hash part of the
  content it hashes.
- **Approval in local settings:** not shared, and lost on another machine.
- **Git-based (approved at a commit):** needs a repository and a commit before approving, and
  fails on uncommitted edits.

## Consequences

- Reviewers see approvals in the diff, next to the spec they cover.
- Whitespace-only edits inside a file still count as a change. That's intentional: the hash
  doesn't try to understand Markdown.
- `spec.json` must be committed with the spec; the README says so.
