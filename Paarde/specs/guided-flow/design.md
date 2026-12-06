# Design — Guided flow

Companion to `requirements.md` in this directory. Implements R1–R7. Builds on Epic 34's
`SpecFlowCoordinator`, `SpecFlowSession`, `ImplementationRequest` and `ImplementViewModel`
(`specs/spec-driven-flow/design.md`). This design extends them instead of adding parallel
types.

## Summary

| Layer | New / changed pieces |
| --- | --- |
| `Paarde.Core` | `FlowStep`; `FlowOutcomeEvaluator`; `FlowFindings` / `Finding`; `FailureExcerpt`; `FlowCheck` / `CheckRunResult`; `IGitService` / `GitService` + `GitRepositoryState` / `GitChange`; `CommitMessageTemplate`; `GhCli` helper; presets `PresetSpecAuthorV1.txt`, `PresetCommitMessageV1.txt`; `ImplementationRequest.CheckFailures`. |
| `Paarde.Presentation` | `SpecFlowCoordinator` gains step navigation, gating, persistence and outcomes; `FlowRailViewModel` (replaces Epic 34's `FlowBarViewModel`); `IFlowStepPage` + `FlowFooterViewModel`; `TestViewModel` (+ `CheckRowViewModel`, `TimelineRowViewModel`); `GitViewModel` (+ `GitChangeRowViewModel`); `FindingsPanelViewModel`; `SpecsViewModel` "What's next?" card; `MainViewModel` Resume card; `FlowSettingsKeys`; `SpecFlowSessionStore`; nav and palette changes. |
| Front ends | `FlowRail` and `FlowFooter` controls; `TestView`; `GitView`; Findings panel; Home Resume card; nav groups; slide transitions; status-bar flow chip. Same UI in Avalonia and WinUI. |

## Flow model

```csharp
public enum FlowStep { Folder, Spec, Implement, Test, Git, Done }

public enum StepState { Done, Current, Upcoming, Blocked }
```

Epic 34's `SpecFlowSession.Step` (Folder, Spec, ToDo, Implement, Verify, Done) changes to
`FlowStep`. Epic 34's ToDo state becomes part of Spec, and Verify becomes part of Test.

**Gating** (`SpecFlowCoordinator.GetStepState(FlowStep)`, pure, tested):

| Step | Blocked when | Reason text |
| --- | --- | --- |
| Spec | no working directory | "Open a folder first" |
| Implement | no active spec | "Choose a spec first" |
| Test | no applied run in this session **and** no checks configured | "Apply a run first" |
| Git | no working directory | "Open a folder first" |

Git is never blocked by the loop, because the user may commit at any time (R5.5). A step is
**Done** if the session has moved past it at least once and it isn't the current step.

**Navigation API** (added to `ISpecFlowCoordinator`):

```csharp
FlowStep CurrentStep { get; }
StepState GetStepState(FlowStep step);
string? GetBlockedReason(FlowStep step);
void GoTo(FlowStep step, FlowEntryReason reason = FlowEntryReason.User);   // Rework, AfterApply, Resume, …
void CompleteStep(FlowStep step);                                         // drives auto-advance (R2.6)
```

- `GoTo` resolves the step to a page: Spec → Specs, or → ToDo if ToDo has a pending selection,
  or if the user was last on ToDo. It navigates through `INavigationService` with a
  `FlowNavigationParameter(reason)`, so the page knows how it was reached. For example, Test with
  `AfterApply` starts its checks, and Specs with `Rework` opens the Findings panel.
- `CompleteStep` is called by the pages: `MainViewModel` after a folder opens, `TutorialViewModel`'s
  `Applied` event (through the coordinator), and `GitViewModel` after a commit. If
  `FlowSettingsKeys.AutoAdvance` is on, it calls `GoTo(next)` and raises `AdvancedAutomatically`.
  The rail turns that event into the "Moved to Test · Undo" InfoBar. Undo calls `GoTo(previous)`.

## Flow chrome

### `IFlowStepPage`

```csharp
public interface IFlowStepPage
{
    FlowStep Step { get; }
    IRelayCommand? PrimaryCommand { get; }
    string PrimaryLabel { get; }
    string? FooterStatus { get; }                 // "why disabled" / "what it will do"
    bool PrimaryIsNavigationOnly { get; }         // R2.4 — Flow: Next Step only fires these
}
```

These view models implement it: `MainViewModel`, `SpecsViewModel`, `SpecTodoViewModel`,
`ImplementViewModel`, `TestViewModel` and `GitViewModel`. Each raises `PropertyChanged` when its
primary action changes. Epic 34's per-page primary buttons (ToDo R3.4, Implement R4.6) move from
the command bars to here.

### Rail and footer

- `FlowRailViewModel` (singleton): steps with their state, tooltip and click command, the loop
  marker text ("Run 3"), the context strip, and the auto-advance InfoBar. It is computed from the
  coordinator, `IWorkingDirectoryContext` and `ISpecWorkingSet.Active`, and recomputed on their
  `Changed` events.
- `FlowFooterViewModel` (singleton): binds to the **current page's** `IFlowStepPage`. The shell
  sets `FlowFooterViewModel.Page` on navigation; pages that don't implement it hide the footer.
  Back is `GoTo(previous step)`, where previous is the step before the page's own step.
- **Front ends:** one `FlowRail` and one `FlowFooter` control per front end. They are placed **in
  the shell**, around the frame, and shown only when the current page implements
  `IFlowStepPage`. Placing them in the shell rather than in each view means the slide animation
  (R2.5) moves only the page content while the rail stays put. That's the main thing that makes
  it feel like one flow rather than separate pages.
- **Transitions:**
  - Avalonia: `Frame` with `PageSlide` (horizontal; direction from step order). WinUI:
    `SlideNavigationTransitionInfo` with `Effect = FromRight / FromLeft`.
  - The direction comes from comparing `FlowStep` values. Tools pages use the default
    (entrance) transition.
  - Skipped when `UISettings.AnimationsEnabled` (WinUI) or the platform reduce-motion setting
    (Avalonia, where available) is off.
- **Flow chip (R2.7):** `StatusBarViewModel.FlowChipText` / `ReturnToFlowCommand`. It is visible
  when the current page isn't an `IFlowStepPage` and `CurrentStep` is between Spec and Git.

### Nav (R1.2)

- **Avalonia (FluentAvalonia)** and **WinUI** `NavigationView`: `NavigationViewItemHeader`
  "Flow" followed by the six items, then "Tools" followed by three. Both modes declare the same
  items in XAML. `InsertFlowWizardMenuItemsIfNeededAsync` is deleted, and the startup page is the
  only mode-dependent code left. Headers collapse to `NavigationViewItemSeparator` when the pane
  is compact (handled by the control templates in both libraries).
- `NavIcons.Test = fact_check`, `NavIcons.Git = commit`. Add both to `nav-icons.txt`,
  regenerate the subset, and update `.codepoints`. `NavIconsTests` covers them. If `commit` is
  missing at the pinned revision, use `account_tree` and note it next to the constant.
- Palette:
  - **Go to Test**, **Go to Git**, **Test: Run Checks**, **Git: Commit**, **Flow: Next Step**,
    **Flow: Previous Step**.
  - Key bindings in both shells' existing `KeyBindings` tables.

## Spec step

- `SpecsViewModel.NextActions`: an ordered list of `NextActionViewModel` (label, description,
  command, `IsRecommended`), rebuilt when the active entry's progress changes. Ordering:
  - open items > 0 → Implement remaining, Choose items, Revise with agent, Edit spec;
  - no open items → Go to Git, Revise with agent, Edit spec, New spec.
- **Agent spec authoring (R4.2, R4.3):** `ImplementationRequest` gets a `Kind`:
  `Implementation` or `SpecAuthoring`. A `SpecAuthoring` request carries:
  - `TargetFolder`;
  - `Description` (new) or `Instruction` + `Findings` (revise);
  - the template shape: Epic 33's `SpecTemplates`, rendered empty as an example.

  `ImplementationPromptBuilder` selects `PresetSpecAuthorV1.txt` for this kind. The reply is the
  usual `ClaudeJsonResponse`, without `completedItems`.
  - **Review (R4.4):** `TutorialViewModel` receives an `ExpectedRoot` from the active request
    (`PromptResultStore.ActiveRequest`). Proposed files outside it get `IsSelected = false` and an
    `OutsideExpectedRoot` warning badge. This only affects the default selection. The existing
    path-containment safety checks are unchanged.
  - **After apply:** the coordinator adds the new files to the working list (new spec) or reloads
    (revise), activates `tasks.md`, records a `SpecRevision` timeline entry without bumping
    `RunNumber`, and calls `GoTo(Spec)` so the user sees the result in ToDo.
- **Findings panel (R4.5):** `FindingsPanelViewModel` is built from `SpecFlowSession.Findings`.
  **Add as task** calls `SpecEditor.AddItem(parentKey, text)` (from Epic 32) through the editor
  pane's document, or directly through `ISpecFileService` if the editor isn't open. Both go
  through the existing conflict-checked save. The parent picker lists the spec's top-level
  headings and epics.

## Test step

### Checks

```csharp
public sealed record FlowCheck(string Name, string Command, bool IsBuiltIn);
public sealed record CheckRunResult(FlowCheck Check, CheckState State, CommandResult? Result,
                                    string? FailureExcerpt);
public enum CheckState { Pending, Running, Passed, Failed, TimedOut, Skipped, Cancelled }
```

- `TestViewModel.LoadChecksAsync()` builds the list in this order: Build (`BuildTestSettingsKeys.BuildCommand`)
  if set, then Test (`TestCommand`) if set, then `FlowSettingsKeys.AdditionalChecks` (a JSON list
  per working directory).
- `RunChecksCommand` runs them in sequence through `IBuildTestRunner.RunAsync` with
  `CancellationTokenSource(timeout)` linked to a page-level token, which is what Cancel uses.
  The timeout is `FlowSettingsKeys.CheckTimeoutSeconds`, default 300. After a failure, the
  remaining checks are `Skipped` unless `KeepGoingAfterFailure` is set.
- `FailureExcerpt.From(CommandResult)` (Core, pure, tested): the stdout and stderr tail
  (40 lines) together with lines matching `\b(error|fail(ed|ure)?|exception)\b` (case-insensitive,
  at most 40), deduplicated and in order. The result is capped at 8 KB.
- **Avoiding double runs (R5.3):** `TutorialViewModel`'s post-apply build/test checks
  `IFlowContext.IsFlowRequestActive` (a small interface implemented by the coordinator and
  injected into `TutorialViewModel`, to avoid a reference cycle). If it's true, it skips its own
  run, and the coordinator's `GoTo(Test, AfterApply)` starts the checks instead. The existing
  "Send build/test errors to Claude" remains for the non-flow path.
- **Detect (R5.3a):** `IRunConfigurationDetector.Detect(workingDirectory)` → the build commands
  of the first configuration, plus the conventional test command for its project type
  (`dotnet test`, `npm test`, `pytest`). These are proposed in a confirm dialog, then written to
  Settings.

### Verify items

- `TestViewModel.Verification` exposes `SpecTodoViewModel`'s verify-mode state (a singleton)
  through a filtered `ThisRunItems` view and the existing commands (Accept, Discard Claims, Needs
  More Work, toggle check). There's no second copy of item state: checking an item on Test is the
  same pending edit as in ToDo.
- The front ends reuse the ToDo item template (`SpecTodoItemTemplate`, extracted into a shared
  resource dictionary if it isn't one already) inside a plain `ItemsControl`, without the
  tree/hierarchy chrome.

### Findings and outcome

```csharp
public sealed record Finding(FindingKind Kind, string Title, string Detail, string? ItemId,
                             bool IsSpecProblem);
public enum FindingKind { CheckFailed, NeedsMoreWork, AgentNote, ClaimNoLongerInSpec }

public enum FlowOutcome { FixAndReimplement, NextRun, ReworkSpec, ContinueToGit }

public static class FlowOutcomeEvaluator
{
    public static (FlowOutcome Recommended, string Reason) Evaluate(OutcomeInputs inputs);
}

public sealed record OutcomeInputs(bool AnyCheckFailed, bool ClaimsResolved, int NeedsMoreWork,
                                   int OpenItems, bool AnySpecProblem,
                                   IReadOnlyList<string> RepeatedNeedsMoreWorkItemIds);
```

- `Evaluate` applies R5.5's table in priority order: ReworkSpec, then FixAndReimplement, then
  NextRun, then ContinueToGit. It is pure and covered by a table-driven test.
- "Repeated needs more work" means: the item ID was in `NeedsMoreWork` in both of the last two
  implementation timeline entries.
- `FlowFindings` is rebuilt after checks finish, after each verify edit, and on Accept. It is
  stored in the session.
- `CheckFailures` on the next `ImplementationRequest` hold the `CheckFailed` findings' excerpts,
  capped at 8 KB per check and 16 KB in total. The oldest are dropped first, with a
  `[truncated]` marker. `ImplementationPromptBuilder` adds this section:

  ```
  These checks failed after the previous run. Fix them as part of this run:
  ### <name> (`<command>`, exit <code>)
  ```text
  <excerpt>
  ```
  ```

### Timeline

`SpecFlowSession.Timeline: List<TimelineEntry>`, where:

```csharp
TimelineEntry(int? RunNumber, TimelineKind Kind /*Implementation|SpecRevision*/,
              int Requested, int Claimed, int Accepted, CheckSummary? Checks,
              IReadOnlyList<string> FilesApplied, string? RunSessionId, DateTimeOffset At)
```

- An entry is appended when a run is applied, and updated on check completion and on Accept.
- `RunSessionId` links to `IRunSessionStore`. Clicking a row navigates to History with that
  session selected (History already supports selection by ID through its navigation parameter;
  add it if it doesn't).

## Git step

### `IGitService` (Core)

`IGitService` is new and async. `GitStatusService` stays for the status bar and the post-apply
staging. Internally, `GitStatusService` can delegate to the same `GitCli` runner.

```csharp
public interface IGitService
{
    Task<GitAvailability> GetAvailabilityAsync(string dir, CancellationToken ct = default); // NoGit / NotARepo / Repo
    Task<GitRepositoryState> GetStateAsync(string dir, CancellationToken ct = default);
    Task<GitResult<string>> GetHeadContentAsync(string dir, string relativePath, CancellationToken ct = default);
    Task<GitResult> StageAsync(string dir, IReadOnlyList<string> paths, CancellationToken ct = default);
    Task<GitResult> UnstageAsync(string dir, IReadOnlyList<string> paths, CancellationToken ct = default);
    Task<GitResult<string>> GetStagedStatAsync(string dir, CancellationToken ct = default);
    Task<GitResult> InitAsync(string dir, CancellationToken ct = default);
    Task<GitResult> CreateBranchAsync(string dir, string name, CancellationToken ct = default);
    Task<GitResult<GitCommitInfo>> CommitAsync(string dir, string message, CancellationToken ct = default);
    Task<GitResult> PushAsync(string dir, string branch, bool setUpstream, CancellationToken ct = default);
    Task<string?> GetDefaultBranchAsync(string dir, CancellationToken ct = default);
}

public sealed record GitRepositoryState(string? Branch, string? Upstream, int Ahead, int Behind,
                                        bool IsDetached, IReadOnlyList<GitChange> Changes);
public sealed record GitChange(string Path, string? OriginalPath, GitChangeKind Index,
                               GitChangeKind WorkTree);   // Modified/Added/Deleted/Renamed/Untracked/Conflicted
public sealed record GitResult(bool Succeeded, string? Error, string Output);
```

**Commands** (every call goes through `GitCli.RunAsync(dir, args, timeout, stdin?)`):

| Operation | Command |
| --- | --- |
| State | `git status --porcelain=v2 --branch -z --untracked-files=all` (parser in `GitStatusV2Parser`, pure, tested with captured fixtures: renames, spaces, unicode, detached, no upstream) |
| HEAD content | `git show HEAD:<path>`. Empty if the path is new or HEAD doesn't exist. |
| Stage / unstage | `git add -- <paths>` / `git restore --staged -- <paths>`. With no HEAD yet (fresh repo): `git rm --cached -- <paths>`. |
| Staged stat | `git diff --staged --stat` |
| Branch | `git check-ref-format --branch <name>` to validate, then `git switch -c <name>` |
| Commit | `git commit -F -` (message on stdin), then `git log -1 --format=%h%x00%s` |
| Push | `git push [-u] origin <branch>`. The remote is the branch's configured remote, or `origin`. |
| Default branch | `git symbolic-ref --short refs/remotes/origin/HEAD`, falling back to whichever of `main` / `master` exists |

- **Environment:** `GIT_TERMINAL_PROMPT=0`, `GIT_OPTIONAL_LOCKS=0` (status only), `LC_ALL=C`
  (stable messages). Timeouts per NFR-2. `GitCli` captures stderr into `GitResult.Error`.
- **Guard test (NFR-3):** `GitServiceArgumentsTests` records every argument list `GitService`
  builds, using a fake `IGitCli`, across all methods. It asserts that none contain `reset`,
  `clean`, `stash`, `checkout`, `--force`, `-f`, `--amend` or `rebase`.

### `GitViewModel`

- **Refresh:**
  - `RefreshAsync` combines `GetStateAsync` with the session's `AppliedFiles` (normalized
    forward-slash relative paths) to group rows (R6.3).
  - Auto-refresh is `ISpecFileWatcher`-style: a `FileSystemWatcher` on the working directory,
    ignoring `.git/objects`, debounced 750 ms. It is active only while the page is shown.
- **Initial staging (R6.3):** on the first refresh after entering the Git step, flow files that
  aren't staged are staged. "Other changes" are left alone. After that, the user's checkbox
  changes are respected (nothing is re-staged automatically).
- **Diff:** the selected row loads `GetHeadContentAsync` and the working-tree file, and passes
  them through `DiffBuilder` to the same diff control Review uses
  (`ReviewFileDetailControl`'s diff part, extracted as `FileDiffView` if it isn't separate
  already). Deleted files show HEAD against empty. Binary files show "Binary file".
- **Branch suggestion (R6.4):**
  - `CommitMessageTemplate.BranchName(pattern, spec)` substitutes `{slug}`, `{date}` and
    `{run}`. The result is validated with `check-ref-format`, and `-2`, `-3`, … is appended if
    the branch exists.
  - Shown when `Branch == default branch`, or when detached.
- **Commit message (R6.5):**
  - `CommitMessageTemplate.Build(session, specTitle)` (Core, pure).
  - **Draft with agent** sends a one-shot prompt through `ILlmRunner` using
    `PresetCommitMessageV1.txt`, which expects `{"subject": "...", "body": "..."}`. It doesn't go
    through Implement or Review, because no files are produced.
  - The runner is the same one Compose uses (`LlmRunnerSelector`, so it goes through Headroom
    if enabled). A cancelled or failed draft leaves the fields unchanged.
- **Push (R6.7):** `IDialogService.ConfirmAsync("Push <branch> to <remote>?")` → `PushAsync`.
  On an authentication-style error (stderr contains `could not read Username`, `Authentication
  failed`, `Permission denied`), the message suggests the Terminal page and offers **Open
  Terminal**.
- **PR (R6.8):**
  - `GhCli.IsAvailableAsync()` (`gh --version`) and `GhCli.CreatePrAsync(dir, title, bodyFile)`.
    The body is written to a temp file and deleted afterwards. The PR URL is parsed from stdout.
  - Visible when `gh` is available, the remote URL matches `github.com`, and `Upstream != null`.
- **Footer (R6.10):** `PrimaryCommand` is Commit (`staged > 0 && subject != ""`), else Push
  (`Ahead > 0`), else Finish flow. Push and PR also stay as secondary buttons in the header.

### Completion view (R6.9)

`CompletionViewModel` is a section of the Git page, shown after Finish. It isn't a separate nav
page. It gets its summary from the session timeline. `Next spec` and `Remove from working
list` use Epic 34's existing commands. Finish calls `coordinator.FinishSession()`, which archives
the session (R7.3) and sets `CurrentStep = Done`. On the rail, all steps show ✓ until a new
request starts a new session.

## Persistence (R7)

- `SpecFlowSessionStore` (Presentation) serializes `SpecFlowSessionSnapshot`, a DTO without
  pending claims, to JSON through `ILocalSettingsService`:
  - key `SpecFlow.Session.<hash(workingDirectory)>`;
  - archive key `SpecFlow.Archive.<hash>`, capped at 20 entries.
- **When it saves:** on every coordinator state change, debounced 500 ms, and on app shutdown
  through the existing shutdown hook.
- **When it loads:** on `IWorkingDirectoryContext.Changed`. An entry whose `SpecPath` no longer
  exists is dropped, with a notice on Home.
- **Versioning:** the snapshot has `Version = 1`. An unknown version is ignored, not migrated.
- Epic 34's `SpecFlowSession` stays the in-memory model. The store maps to and from it.

## Settings (`FlowSettingsKeys`, Settings ▸ Flow section)

| Key | Type | Default | Scope |
| --- | --- | --- | --- |
| `AutoAdvance` | bool | per interface mode (R1.4) | global |
| `RunChecksOnArrival` | bool | true | global |
| `CheckTimeoutSeconds` | int | 300 | global |
| `KeepGoingAfterFailure` | bool | false | per working directory |
| `AdditionalChecks` | `List<FlowCheck>` | empty | per working directory |
| `BranchNamePattern` | string | `spec/{slug}` | global |

Epic 34's `AutoSendFollowUps` stays where it is (per working directory). The Settings ▸ Flow
section also shows it.

## Testing

- **Core:**
  - `FlowOutcomeEvaluatorTests` (table-driven, R5.5);
  - `FailureExcerptTests`;
  - `GitStatusV2ParserTests` (fixtures);
  - `GitServiceArgumentsTests` (fake CLI, argument lists + NFR-3 guard);
  - `GitServiceIntegrationTests`: a real `git` against a temp repo — init, stage, unstage,
    commit, branch, HEAD content, and push to a local bare remote. Skipped if git is missing;
  - `CommitMessageTemplateTests` (message + branch name);
  - `ImplementationPromptBuilder` check-failure section and spec-authoring preset.
- **Presentation:**
  - `SpecFlowCoordinator` gating, `GoTo`/`CompleteStep`/auto-advance and undo, session
    save/restore, and archive;
  - `FlowRailViewModelTests`; `FlowFooterViewModelTests` (Next Step only fires navigation-only
    primaries);
  - `TestViewModelTests`: order, stop on failure, keep going, cancel, timeout, run on arrival,
    no double run with Tutorial, Detect;
  - `GitViewModelTests`: grouping, initial staging only once, branch suggestion, commit
    enable/disable, push confirm, auth-error hint, PR visibility, non-repo, no git;
  - `SpecsViewModel` next-action ordering and Findings → Add as task;
  - `MainViewModel` Resume card.
- **WinUI UI tests:** nav groups in both modes; Test page with fake checks (AC-2); Git page
  against a temp repo (AC-5, AC-7); Resume (AC-6).
- **Manual (Avalonia, real CLI):** AC-1 to AC-7 against a throwaway repo with a local bare
  remote, and one pass with a real GitHub remote for push / PR.

## Risks

- **This piles on top of two unfinished epics.** Epic 34's flow bar and its per-page primary
  buttons would be built and then replaced. Mitigation: build Epic 34 **without** its R2 flow bar
  and ToDo verify banner, and build Epic 35's rail, footer and Test page in their place (see the
  sequencing in `tasks.md`).
- **Long test suites make the loop feel slow.** Checks run in the background, with live output,
  and the user can verify items while they run. Cancel is always available, and Run checks on
  arrival can be turned off.
- **Git edge cases** (detached HEAD, merges in progress, submodules, huge numbers of untracked
  files): the page handles detached HEAD and simply lists the files. For an in-progress merge or
  rebase (`.git/MERGE_HEAD`, `rebase-merge/`), it shows a banner saying to finish it in the
  Terminal and disables Commit.
- **Auto-advance can surprise people.** There's an Undo toast, it's off by default in
  Editor-focused mode, and it only ever changes pages.
- **The agent rewrites the spec badly.** Spec-authoring runs go through Review like any code run.
  Files outside the spec folder are unselected by default, and the spec is plain Markdown under
  git, so it's easy to inspect.
