# Requirements — "Save tokens" toolbar checkbox

## Status

Implemented 2026-12-16 (Avalonia built and tested; WinUI written on Linux, not yet built). Builds
on the Headroom integration in `specs/headroom-setup-flow`.

## Decisions

- **One checkbox, a menu of options.** The top bar gets a **Save tokens** checkbox. A chevron next
  to it opens a menu where each optimization can be ticked or unticked. All are selected by default.
- **Ticking is consent to install.** Ticking the box installs whatever a selected option needs and
  configures it, with no second confirmation dialog. The menu says what each option installs.
- **Off undoes only Paarde's changes.** Installed tools stay installed. A setup the user made
  themselves is never removed.
- **Options (2026-12-16):** Headroom, RTK, and "Skip build output" (recommended addition). Not
  included: capping thinking/output tokens via environment variables (it trades answer quality for
  tokens, so it isn't a safe default), and MCP code-search servers like Serena (heavy setup, and
  their value depends on the project).

## R1 — Toolbar control

- R1.1 Avalonia: in `MainToolbar`, before Search. The label hides at Minimal density (the box stays,
  like the project name). WinUI: in the Build/Run row, before Build.
- R1.2 The menu lists each option with a title, one line on what it does and installs, and a
  status line after it's been applied (critical colour on failure).
- R1.3 Ticking the box enables every selected option in order. Unticking disables them.
- R1.4 Changing an option while the box is ticked applies just that option. While the box is
  unticked, it only saves the selection.
- R1.5 Operations run one at a time, in order. While one runs, a busy indicator shows and the box
  and the options are disabled.
- R1.6 The box's tooltip and the menu header show a summary ("On: Headroom, RTK." / "On, but 1 of 3
  couldn't be set up.").

## R2 — Headroom

- R2.1 If `headroom` is missing: install with uv (`uv tool install "headroom-ai[all]"`). Without uv,
  fail with a pointer to uv's install page.
- R2.2 Turn on `Headroom.RouteAllPrompts` and make sure the proxy is ready (`IHeadroomProxyManager`).
  If the proxy can't start, turn routing back off (so prompts don't all fail) and report why.
- R2.3 Off: turn `Headroom.RouteAllPrompts` off. A running proxy is left running (headroom-setup-flow R2.3).

## R3 — RTK

- R3.1 If `rtk` is missing, install it the way RTK documents it: `winget install rtk-ai.rtk` on Windows; on
  macOS/Linux `brew install rtk` if brew is present, else the official `install.sh` through curl.
  With none of these, fail with a link to the releases page.
- R3.2 If Claude Code's global settings (`~/.claude/settings.json`) already have RTK's Bash
  PreToolUse hook (`rtk hook claude`, or the 0.x `rtk-rewrite.sh`), do nothing more.
- R3.3 Otherwise run `rtk init -g --agent claude --auto-patch --no-trust-filters`, which doesn't
  prompt, then check the hook is there. Record that Paarde added it.
- R3.4 Off: run `rtk init -g --uninstall` only if Paarde added the hook. Otherwise leave the user's own
  setup alone and say so.

## R4 — Skip build output

- R4.1 Add `Read(./**/<folder>/**)` deny rules to the open project's `.claude/settings.local.json`
  (`permissions.deny`). Claude Code applies Read rules to Read, Grep and Glob.
- R4.2 Folders: `node_modules` always; `bin`, `obj` for .NET; `.venv`, `__pycache__` for Python
  (from `IProjectTypeDetector`). `bin` isn't excluded for other languages, where it usually holds scripts.
- R4.3 Keep every other setting in the file. Add only rules that aren't there yet, and record exactly
  those per project. With no project open, report that it applies once one opens, and apply it
  when a project opens while the box is ticked.
- R4.4 Off: remove only the recorded rules, from every project they were added to. A malformed file
  is never overwritten; the failure is reported.

## R5 — Persistence

- R5.1 Settings: `TokenOptimization.Enabled`, `.SelectedOptimizers`, `.RtkConfiguredByPaarde`,
  `.ExclusionsAddedByProject`, all in the shared settings file both apps use.
- R5.2 Restoring them on startup never installs or configures anything.

## Acceptance

- AC-1 With nothing installed and uv/curl available, ticking the box leaves `headroom` and `rtk`
  installed, prompts routed through the proxy, RTK's hook in `~/.claude/settings.json`, and deny
  rules in the project's `settings.local.json`.
- AC-2 Unticking it removes the routing, the hook (if Paarde added it) and the rules Paarde added.
  Nothing else in those files changes.
