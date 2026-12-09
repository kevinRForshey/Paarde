# 6. Error handling: filtered catches, guarded `async void`, warnings as errors

**Status:** Accepted, 2026-12-08

## Context

Paarde runs external processes (Claude Code, git, build commands, language servers) and reads
and writes files the user can change at any time. Failures are expected, and the user needs to
see them. But a broad `catch (Exception)` also hides real bugs, and an exception escaping an
`async void` method crashes the app.

## Decision

1. **Catch what you expect, where you can act on it.** Use exception filters:
   `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)`.
   Log with `ILogger` (structured, with the path or command), then show a status on the page
   (`StatusMessage` + `NotificationSeverity`). Never swallow silently: a catch with no log needs
   a comment saying why the failure doesn't matter.
2. **Broad catches only at boundaries:** process runners, language-server sessions, and UI event
   handlers whose callee can throw platform-specific types (for example the clipboard). Each one
   logs and has a comment saying why it's broad. Everything else lets unexpected exceptions
   propagate.
3. **`async void` only for event handlers** (and `INavigationAware.OnNavigatedTo`, which is
   one). Its whole body is inside a try/catch that follows rule 1. Anything else returns `Task`.
   An event is never subscribed with an `async` lambda (that's an unguarded `async void`); a
   view that starts async work from an event uses `UiTask.Run(logger, work, "what")`, which logs
   anything the callee didn't handle.
   Fire-and-forget work goes through a tracker (for example `SpecTodoViewModel.Track`) that keeps
   the task for tests to await and logs a fault.
4. **Cancellation isn't an error.** `OperationCanceledException` from a user's Stop is handled
   as a normal outcome, not logged as a failure.
5. **Warnings fail the build** (`TreatWarningsAsErrors` in `Directory.Build.props`, with .NET
   analyzers at `latest`), WinUI included. WinUI builds only in the Windows CI job, which is
   where its warnings are caught ([ADR 3](0003-two-front-ends-winui-preview.md)).

## Enforcement

`ErrorHandlingPolicyTests` (in Paarde.Presentation.Tests) scans Core, Presentation, Avalonia and
WinUI source on every CI run: an `async void` whose body doesn't start with `try`, a
`+= async` lambda, or a broad
catch with no comment directly above it (or as its first line), fails the build. The usual
comment starts with `// Boundary:` and says what the call crosses.

## Consequences

- When something goes wrong, the page says what and the log has the details.
- Code review has a simple rule for every `catch` and every `async void`.
- New analyzer warnings from an SDK update have to be fixed (or suppressed with a reason) before
  the build passes.
