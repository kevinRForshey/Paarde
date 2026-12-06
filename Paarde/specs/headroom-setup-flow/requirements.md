# Requirements — Headroom setup flow and prompt routing

## Status

Implemented 2026-12-04. Extends the existing Headroom integration (`IHeadroomService`,
`HeadroomCoordinator`, Settings > Headroom).

## Decisions (from the user)

- **Proxy down while routing is on:** start it, else stop. Paarde starts `headroom proxy` in the
  background and waits for it to become ready. If that fails, the run fails with a clear error.
  Prompts never silently bypass Headroom.
- **UI:** an inline steps panel in Settings > Headroom, not a dialog or wizard.

## R1 — Setup panel

- R1.1 **Check Headroom status now** opens the panel and refreshes every step. The startup check
  (`HeadroomCoordinator`, gated by **Automatically check Headroom on startup**) is unchanged.
- R1.2 Steps, each with a status line and, only when it's the next thing to do, one action:
  1. **uv**: found, or not found with a link to uv's installation page (no action; Paarde doesn't
     install uv itself).
  2. **Headroom CLI**: installed (with version), or **Install with uv**
     (`uv tool install "headroom-ai[all]"`), which is only offered when uv is present.
  3. **Local proxy** on `127.0.0.1:8787` (the CLI's default port): running, or **Start proxy**.
  4. **This project**: wired, or **Wire project** (`headroom init claude`). This step needs an open
     project.
- R1.3 Panel actions:
  - **Refresh** and **Close**.
  - While a step runs, a busy line shows and all actions are disabled.
  - A failed step shows its output (stderr, else stdout, truncated).
- R1.4 The panel's one-line summary feeds the existing status InfoBar and `IHeadroomStatusStore`.

## R2 — Proxy manager

- R2.1 `IHeadroomProxyManager.EnsureRunningAsync()`:
  - returns at once when `/readyz` answers 200;
  - otherwise starts `headroom proxy --port 8787` and polls for up to 30 s;
  - returns null on success, or a user-facing reason on failure.
- R2.2 It is a singleton and serialised, so concurrent runs share one start.
- R2.3 A proxy that never becomes ready is killed. One that does keeps running after Paarde exits.

## R3 — Route all prompts through Headroom

- R3.1 The setting is `Headroom.RouteAllPrompts`, off by default, and lives in the panel.
- R3.2 When the setting is on:
  - the Claude CLI runner sets `ANTHROPIC_BASE_URL=http://127.0.0.1:8787` on the process;
  - the Anthropic API runner posts to `http://127.0.0.1:8787/v1/messages`.
- R3.3 `HeadroomRoutingRunner` wraps the runner selector. When routing is on, it calls
  `EnsureRunningAsync` before each prompt. On failure it returns a failed `LlmRunResult` with the
  reason and never sends the prompt.
