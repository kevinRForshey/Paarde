# Design — Spec-driven development workflow

Implements `requirements.md` (Epic 36). Read that first.

## Summary

Three layers, one per project:

| Layer | New / changed | Responsibility |
|---|---|---|
| `Paarde.Core/Specs/` (new) | `SpecPhase`, `SpecFolder`, `SpecFolderDiscovery`, `SpecStatusFile`, `SpecContentHash`, `SpecGate`, `RequirementIndex`, `TraceabilityReport`, `TaskIdAssigner` | Pure, UI-free model of a spec as three phase documents, its approval state, and traceability. Fully unit-tested. |
| `Paarde.Core` (changed) | `ClaudeJsonResponse.CompletedTasks`, parser, `TutorialInstructionPromptV1.txt` | The agent's completion report. |
| `Paarde.Presentation` (new/changed) | `SpecWorkspaceViewModel`, `SpecPhaseViewModel`, `SpecPrompts`, `CompletionClaimsViewModel`; `SpecStepViewModel`, `BuildStepViewModel`, `TestViewModel`, `FlowGuideViewModel`, `FlowRailViewModel`, `FlowCoordinator`; delete `InterfaceMode` | Gate state machine on screen, drafting, Build/Test integration, single shell. |
| `Paarde.Avalonia` (changed) | `SpecStepView` (rewrite), `ShellView`, `TestView`, `BuildStepView`, `ExplorerView`, `App.axaml.cs` | Views only. |

The Epic 35 flow coordinator, rail and footer stay as they are. Spec's phases are a *sub-state of
the Spec step*, not new `FlowStep` values, so `FlowStep`, the rail and the persisted settings keys
don't change shape.

## Core: the spec model (`Paarde.Core/Specs`)

```csharp
public enum SpecPhase { Requirements, Design, Tasks }

public enum PhaseStatus { Missing, Draft, Approved, Changed, Skipped }

public enum SpecKind { Full, Quick, SingleDocument }

public sealed record SpecFolder(
    string Name,              // "todo-cli"; for a single document, its relative path
    string? FolderPath,       // null for a SingleDocument (ROADMAP.md etc.)
    string RequirementsPath,  // where the phase document lives *or will live* (existence is
    string DesignPath,        //   checked when the gate is evaluated, so a watcher-reported
    string TasksPath)         //   new file needs no new SpecFolder); empty for a SingleDocument
{
    public string? PathFor(SpecPhase phase);   // null for a SingleDocument's missing phases
}
```

### `SpecFolderDiscovery.Group(string root, IReadOnlyList<string> discovered)`

Takes `SpecFileDiscovery.Discover(root)`'s output (NFR-3: no second walk) and:

1. Buckets each file under `specs/<name>/` or `.kiro/specs/<name>/` (direct children only) by
   folder. A bucket holding at least one of `requirements.md` / `design.md` / `tasks.md` becomes a
   `SpecFolder`. The match is case-insensitive.
2. Every other discovered file (root `ROADMAP.md`, `specs/notes.md`, deeper files) becomes a
   `SpecKind.SingleDocument` whose only phase is Tasks.
3. Order: folder specs by name, then single documents in discovery order.

`SpecFileDiscovery` is unchanged. `SpecStepViewModel` stops calling it directly.

### `SpecContentHash.Compute(string text)`

Normalizes `\r\n` and `\r` to `\n`, trims trailing whitespace at the end of the file, then
SHA-256s the UTF-8 text and returns lower-case hex (R7.2).

### `SpecStatusFile`

```csharp
public sealed class SpecStatus
{
    public int Version { get; set; } = 1;
    public SpecKind Kind { get; set; } = SpecKind.Full;   // serialized "full" | "quick"
    public Dictionary<string, PhaseApproval?> Phases { get; set; } = new();
}
public sealed record PhaseApproval(DateTimeOffset ApprovedAt, string Sha256);

public static class SpecStatusFile
{
    public const string FileName = "spec.json";
    public static SpecStatus Read(string folderPath);          // never throws; missing/corrupt → new()
    public static void Write(string folderPath, SpecStatus s); // temp file + File.Move(overwrite)
}
```

System.Text.Json with camelCase and `JsonStringEnumConverter(JsonNamingPolicy.CamelCase)`. An
unknown `version` reads best effort (R7.3). Nothing writes `spec.json` except Approve, Unapprove
and Quick spec (R2.8).

### `SpecGate`: the state machine

A pure function from (spec, status file, file contents) to everything the UI needs:

```csharp
public sealed record PhaseState(SpecPhase Phase, PhaseStatus Status, bool IsLocked,
                                string? LockedReason, bool NeedsReview);

public sealed record GateResult(
    IReadOnlyList<PhaseState> Phases,
    SpecPhase SuggestedPhase,   // R3.2
    bool CanBuild,              // R2.4: Tasks Approved or Changed (Changed warns)
    string? BuildBlockedReason);

public static class SpecGate
{
    public static GateResult Evaluate(SpecFolder spec, SpecStatus status, Func<string, string?> readFile);
}
```

Rules:
- **Kind:** a single document is `SingleDocument`. With a `spec.json`, its `kind`. *Without* one, a
  folder holding only `tasks.md` is treated as `Quick`, so task lists made before Epic 36 (and by
  Epic 33's Draft spec) need one approval, not three, to build (R2.8). Approve writes
  `GateResult.Kind` into the new `spec.json`.
- **Status:** file missing → `Missing`; quick spec and phase ≠ Tasks → `Skipped`; no approval →
  `Draft`; approval hash == current hash → `Approved`; otherwise `Changed`.
  The Tasks hash (`SpecContentHash.ComputeFor`) treats `[x]` as `[ ]`, so ticking tasks off
  during Build doesn't un-approve the task list; adding, removing or rewording a task does.
- **Locked** (R2.3): Design is locked unless Requirements is Approved / Changed / Skipped. Tasks is
  locked unless Design is Approved / Changed / Skipped. A *locked* phase whose file already exists
  can still be *viewed and edited* (existing specs, R2.8). Lock only disables **Draft with agent**
  and **Approve**. `LockedReason` = "Approve the requirements first."
- **NeedsReview** (R2.6): an Approved phase where an upstream phase is `Changed`, or was approved
  *after* this phase (`approvedAt` ordering).
- **SingleDocument** specs: only Tasks exists. It's never locked, and `CanBuild` is true when it has
  open items. Approval isn't offered: single documents behave exactly as today. This keeps
  `ROADMAP.md`-style use working.
- **SuggestedPhase**: the first phase that isn't Approved / Skipped; otherwise Tasks.
- **CanBuild** also needs at least one open leaf task. `BuildBlockedReason` is one of "Write the
  tasks first.", the lock reason, "Approve the tasks first.", "The task list has no tasks yet." or
  "Every task is done.". `GateResult` also carries `Kind`, `OpenTaskCount` and `TaskCount` (rail
  sub-text and the Build button label), and each `PhaseState` its `Approval`.

`SpecGate` is a few dozen lines of logic that drive every button label. It gets the densest tests
(every status combination).

### `RequirementIndex` and `TraceabilityReport` (R5)

- `RequirementIndex.Parse(string requirementsMarkdown)` scans each line for IDs in the *defining*
  positions: a heading (`### R5 — Traceability`) or the start of a list item's bold/plain label
  (`- **R5.1** …`, `- R5.1 …`). Pattern: `\b(R\d+(?:\.\d+)*|NFR-\d+|AC-\d+)\b`. It returns an
  ordered set of IDs with parent links (`R5.1` → `R5`).
- `TraceabilityReport.Build(RequirementIndex, SpecDocument tasks)`: for each task item, it collects
  references in the item's title. These are any IDs matching the same pattern inside `_( … )_`,
  `( … )` or `[ … ]` groups at the end of the title, or a full-text match when the group is absent.
  If the trailing group is followed by notes (`_(R2.1)_ — done 2026-10-23`), the last `_( … )_`
  group is used. Ranges (`R2.3–R2.6`, `AC-1–AC-3`) expand. A reference to a child of a defined
  requirement whose items aren't labelled (`### R2` over an EARS numbered list, cited as `R2.2`)
  is known and covers `R2`. The wrapped continuation lines of a task count as its text; note
  bullets under it don't.
  It returns `Covered`, `Uncovered` (leaf requirement IDs with no reference to themselves or an
  ancestor, R5.4; `AC-`/`NFR-` are excluded from "uncovered" because they aren't implemented by a
  task) and `UnknownReferences` (with the task that made each one). It also returns a per-task
  `IReadOnlyList<string> References` for the chips.

### `TaskIdAssigner` (R6.1)

For each open leaf task: if the title starts with an ID token (`T3`, `T10a`, `3.2`), use it.
Otherwise use `#<1-based index among all leaf tasks>`, which is stable for a given document. It
returns `IReadOnlyList<(string Id, SpecItem Item)>` and `SpecItem? Find(string id)`.

## Core: completion report (R6.2)

- `ClaudeJsonResponse.CompletedTasks: List<string>?`, mapped through to
  `ClaudeParsedResponse.CompletedTasks: IReadOnlyList<string>` (empty when absent).
- `TutorialInstructionPromptV1.txt`, development shape: add
  `"completedTasks": ["<IDs of the spec tasks this change fully completes, if the request listed task IDs; otherwise omit>"]`.
  The field is optional, so existing responses and fakes are unaffected.
- `IPromptResultStore` gains `CompletedTasks` alongside `Files`, set by the same
  `SetResult` call (with a default parameter so existing callers compile).

## Presentation

### Spec step

`SpecStepViewModel` keeps its role as the flow page (`IFlowStepPage`: headline, footer), and
moves spec state into two new view models:

- **`SpecWorkspaceViewModel`**: one per open spec. It holds the `SpecFolder`, `SpecStatus`, the
  current `GateResult`, `ObservableCollection<SpecPhaseViewModel> Phases`, `SelectedPhase`, and a
  `FileSystemWatcher` on the folder (the 300 ms debounce pattern from `SpecTodoViewModel`) that
  re-evaluates the gate, so Explorer edits show up as Changed (AC-2).
  Commands: `Approve(phase)`, `Unapprove(phase)`, `ConvertToFull()` (Quick → Full).
- **`SpecPhaseViewModel`**: per phase. `Status`, `StatusText`, `Purpose` (R3.5 sentence),
  `DocumentText`, `IsEditing`, `EditText`, `IsLocked`, `LockedReason`, `NeedsReview`.
  Commands: `Edit`, `SaveEdit`, `CancelEdit`, `Draft`, `Revise(instruction)`, `AcceptRevision`,
  `DiscardRevision`. For the Tasks phase it also exposes `Checklist` (existing `SpecChecklistRow`
  plus `References`), `Coverage` (summary text plus the uncovered and unknown lists) and
  `OpenEditor` (the existing ToDo page).

`SpecStepViewModel.UpdatePrimary()` becomes a switch over `(workspace.SelectedPhase, its state,
IsDrafting)`:

| State | Headline | Primary |
|---|---|---|
| No specs / New spec | "Describe the feature you want to build." | Draft requirements with agent → (secondary in the panel: Write it myself, Quick spec) |
| Drafting | "The agent is writing the {phase}…" | Stop |
| Proposal to review | "Check the agent's changes to the {phase} for {name}." | Accept the changes ✓ (the card also has Discard) |
| Editing a phase | "Editing the {phase} for {name}." | Save the {phase} |
| Phase locked | (phase headline) | Approve the {phase} ✓, disabled; `FlowHelp` = `LockedReason` |
| Phase Missing, unlocked | "Write the {phase} for {name}." | Draft the {phase} with agent → (Try again after a failed draft, with the error in `FlowHelp`; without a project folder, Write the {phase} →, which starts from the template) |
| Phase Draft / Changed | "Review the {phase} for {name}." | Approve {phase} ✓ |
| Phase Approved, needs review | "Review the {phase} for {name}." | Approve {phase} again ✓ |
| Phase Approved, next phase exists | "{Phase} approved." | Draft the {next} with agent → when it's Missing (selects it and drafts, R3.6); otherwise {Next phase} → |
| Tasks Approved (or Changed), open items | "Ready to build {name}." | Build N tasks → (Changed tasks still build; `FlowHelp` warns) |
| Tasks all done | "Every task in {name} is done." | Test it → |
| Tasks can't build | (phase headline) | Build, disabled; `FlowHelp` = `BuildBlockedReason` |

A single document (no folder) skips approval: Draft tasks go straight to the build rows. The picker
lists `SpecPickerOption`s (name plus a one-line phase summary such as
"Requirements ● · Design ○ · Tasks ● 0/1"), and the last spec open in each project folder is
remembered in `FlowSettingsKeys.LastSpecByFolder`.

`FlowHelp` (the line under a disabled primary, R9.3) carries `LockedReason` /
`BuildBlockedReason`.

### Drafting (`SpecPrompts`, R4)

`SpecPrompts.Requirements(name, description, path)`, `.Design(name, requirementsText, path)`,
`.Tasks(name, requirementsText?, designText?, path)`, `.QuickTasks(description, path)` (Quick spec)
and `.Revise(phase, name, currentText, instruction, upstream, path)`. Each asks for **one file** at a given relative path, and each embeds the template
skeleton from R9.5 (`SpecTemplates`), so drafts and hand-written specs share a shape. Upstream
documents are included in full up to 60 KB each, and truncated with a marker beyond that.

The draft path reuses `SpecStepViewModel.DraftSpecAsync`'s mechanism: a `PromptLaunchRequest` with
`AutoRun: false`, run, take the first `.md` proposal from `IPromptResultStore`, then clear the
store and prompt (R4.4). It's extracted into `SpecDraftRunner.RunAsync(prompt, folder, targetPath) → SpecDraftResult(Content,
Error, Cancelled)` so all three phases, Revise and Quick spec share it. It prefers the proposal for
the target path and falls back to the first `.md` one. A run whose proposal targets an existing
file returns that file's *proposed full content*: `edits` are applied in memory through the
existing `ProposedFileChange` content, never written by the runner. `SpecWorkspaceViewModel.DraftAsync`
runs one draft at a time (`DraftingPhase`); while it runs the phase bar is disabled. Stop cancels
without an error; a failed draft shows its reason with Try again (R4.5). A revision that comes back
unchanged says so instead of showing an empty diff.

- File missing → write it and show it as Draft.
- File exists (a re-draft) or Revise → show a diff (the existing `DiffBuilder` with the inline diff
  control) with Accept / Discard. Accept writes the file.

History: draft runs are recorded with a `Kind = SpecDraft` flag on `RunSession` so History can
label them "Spec draft" and Re-run/Fork still work (R4.4). Older sessions deserialize with
`Kind = Build`.

### Build step (R5.5, R6.1)

`Paarde.Core/Specs/SpecBuildContext` gathers what Build needs from a `tasks.md` path (or a single
document): the `SpecFolder`, the `GateResult` from `spec.json`, the open tasks as
`BuildTask(Id, Title, Covers)` (from `TaskIdAssigner` plus `TraceabilityReport.ExtractReferences`;
`DisplayTitle` strips the leading ID and trailing reference group), and the text of
`requirements.md` / `design.md` when present. `IFlowSpecSource` exposes it as
`GetBuildContext()`, plus `ResolveTasks(ids)` and `MarkTasksDoneAsync(ids)`;
`GetOpenTasks()` falls back to ID-less titles when there is no context.

`BuildStepViewModel.PrepareFromSpec()`:
- One task per run (2026-12-10): `Tasks` holds only the first open `BuildTask`, titled
  "Build T3: {title}" (`FlowPrompts.TaskTitle`), with "N more tasks after this one." below. It shows
  ID, title and requirement chips (`T3 Add item command · R1.1` in plain-text summaries).
- The prompt (`FlowPrompts.Implement`) asks for that task only (`- [T3] Add item command (covers
  R1.1)`), lists the rest under "Later tasks (for context only, don't build these now)", includes
  the requirements and design within the `SpecPrompts` cap (or points at the folder), and asks for
  the task's ID in `completedTasks`. `FlowPrompts.Fix` only fixes the failed checks and lists the
  open tasks for context.
- Applying the changes ticks the task in `tasks.md` (`MarkTasksDoneAsync`). The Applied card then
  offers **Build the next task: T4 …** (a new round, `StartNextRun`) beside **Test it →**. Test's
  NextRun primary is **Build the next task →**, with **Save this task →** under Other options (no
  confirmation, since the checks passed). After a commit with tasks still open, the Save step's
  primary is **Build the next task →**; **Finish this spec for now** stops early. Test and Save
  start the round with an empty request (`FlowPrompts.NextTaskRequest`), so Build loads the next
  task itself.
- When the gate says `!CanBuild`, `BlockedReason` is set, the card reads "Nothing to build yet"
  with a warning InfoBar, and the primary becomes **← Back to Spec** (`BackToSpecCommand`).

### Test step (R6.3–R6.6)

`CompletionClaimsViewModel` (owned by `TestViewModel`, which now takes `IPromptResultStore`):
- `Claims: ObservableCollection<ClaimRow>` (Id, Title, Covers, IsConfirmed = true), built from
  `IPromptResultStore.CompletedTasks` through `IFlowSpecSource.ResolveTasks` (`TaskIdAssigner.Find`
  on the current `tasks.md`). Unknown, duplicate and already-ticked IDs are dropped. The same
  result list isn't loaded twice, so a resolved list stays resolved when you return to Test.
- **Mark N tasks done** applies `SpecEditor.SetChecked` to each confirmed item and saves through
  `SpecTodoViewModel`'s minimal-diff write path. **Don't mark them** leaves the file alone. Either
  one sets `IsResolved` and a `ResultText`.
- `ChecksFailedWarning` is shown while pending when any check failed (R6.5).
- While claims are pending they take over the footer: primary = **Mark N tasks done** (or
  "Leave them open" when every row is unticked), instruction "The agent says it finished N
  tasks." (prefixed with the failed-check count), other option "Don't mark them" (R6.4).
- The open-items card lists tasks as `T3 Title · R1.1`.

This replaces the "Tick them off on the Spec step" text.

Known limit: `CompletedTasks` lives in the in-memory result store, not `RunSession`, so claims
from a run are lost if Paarde restarts before Test.

### Single shell (R8)

- `InterfaceMode`, `InterfaceModeSettingsKeys`, the Settings radio group and `ShellView`'s
  `InsertFlowWizardMenuItemsIfNeededAsync` are deleted. The retired key lives on only as
  `LegacySettings.InterfaceModeKey`; `LegacySettings.RemoveAsync` calls the new
  `ILocalSettingsService.RemoveSettingAsync` for each retired key on startup (R8.6).
- Startup (`App.InitializeThemeAndNavigate`) calls `IFlowCoordinator.ResumeAsync()`, which waits
  for the saved working directory to load and goes to `FlowCoordinator.StartupStep(folder,
  Directory.Exists)`: Spec if the saved folder is still on disk, otherwise Project.
  `FlowSettingsKeys.LastSpecByFolder` (a `Dictionary<string,string>`) reopens the last spec (R8.1).
- `FlowGuideViewModel`: `StartFlow` / `ExitFlow` are gone. `ShowBackToFlow` (tools pages) shows
  `"← Back to {step}"`, where the step is the one you left (Project if no folder is open, Save
  after a finished flow). `OpenToolCommand(pageKey)` backs the rail's **Tools ▾** `MenuFlyout`
  (Explorer, Task editor, Terminal, History, Settings; Help arrives with T29). The project name
  sits left of the steps.
- NavigationView: the pane stays hidden on flow pages and lists only the tools (Explorer,
  Terminal, History, Settings) on tools pages. Home/Compose/Review/ToDo/Test/Git items are gone.
  `ReviewView` stays reachable as a sub-page of Build (`GoToPage`).
- Build/Run toolbar and Output dock: `IsVisible="{Binding FlowGuide.ShowRunTools}"`, true on
  tools pages and on the Test step (R8.5).
- Wording (R8.4, AC-7): Explorer's docked panel is the **Agent** panel with **Prompt** and
  **Review** tabs; "pick one on the Prompt page" hints now point at the flow's Project step.
  `StaleWordingTests` scans both shells' XAML text attributes and the string literals in
  `Strings/Resources.cs` and the view models for "Prompt page", "Compose" and "Assistant".
- WinUI got the matching text edits (mode code removed, Back to flow, `ResumeAsync`); its Tools
  flyout, toolbar visibility and UI tests are W1–W4.

### Guidance (R9)

- `FlowGuidance` holds all the flow's explaining text as constants: `DefaultInstruction`,
  `Why(FlowStep)` (two sentences at most, R9.2), `PhasePurpose(SpecPhase)` (R3.5), the
  `HowItWorks` lines (`HowItWorksLine(Marker, Title, Text, IsPhase)`) and `SpecRailText`.
- "Why this step?": `FlowGuideViewModel.WhyText`, an `Expander` (collapsed) under the help line
  in the step header.
- How Paarde works (R9.1): `HowItWorksViewModel`, a singleton shared by `MainViewModel.HowItWorks`
  (the card above the two choices) and `FlowGuideViewModel.ShowHelpCommand` (Tools ▸ Help: How
  Paarde works). Visible = not `HowItWorksDismissed` and (asked for by Help, or not
  `HasCompletedFirstSpec`). `FlowCoordinator.FinishFlow` sets `HasCompletedFirstSpec`; Dismiss sets
  `HowItWorksDismissed`; Help clears it and goes to the Project step.
- Rail (R9.4): `SpecStepViewModel.UpdatePrimary` pushes `FlowGuidance.SpecRailText(Workspace)`
  into `IFlowCoordinator.SetSpecProgress`; `FlowRailStepViewModel.SubText` shows
  `coordinator.SpecProgress` under Spec only: "{Phase} · {n}/{visible phases}" before the task
  list, "Tasks {done}/{total}" (leaf tasks, `SpecPhaseViewModel.DoneTaskCount/TaskCount`) on it.
- `SpecTemplates.Requirements/Design/Tasks(name, description)`: the R9.5 skeletons, with
  `<!-- … -->` guidance comments that the checklist view ignores.

## Avalonia views

- **`SpecStepView`** (rewrite): picker row (ComboBox of specs with phase summary + New spec) →
  phase bar (three toggle buttons with status glyphs ✓ / ● / ! / 🔒 / –, `AutomationProperties.Name`
  "Requirements, approved") → phase body:
  - Requirements / Design: `MarkdownDocumentView` (existing) read mode, `TextBox` (monospace,
    AcceptsReturn) edit mode, Revise box (TextBox + button) in an expander, diff mode reusing the
    review diff control.
  - Tasks: existing checklist template with reference chips, coverage InfoBar
    (Informational when complete, Warning with lists when not).
  - Purpose sentence above, status line ("Approved 8 Dec, 14:03 · Changed since") below the bar.
  - Drafting overlay: progress ring, elapsed, character count, Cancel (bound to `Prompt`).
- **`TestView`**: a claims card above the checks, with checkbox rows, Mark done / Dismiss and the
  failing-checks warning.
- **`BuildStepView`**: task IDs and requirement chips in the card.
- **`ShellView`**: Tools flyout, Back-to-flow button, toolbar/output visibility, deleted mode
  code.
- **`ExplorerView`**: empty state "No project open." with an **Open a project** `InfoBar` action
  button (`ExplorerViewModel.HasNoProject` / `OpenProjectCommand` → Project step) (R8.4).
- **`MainView`**: the How Paarde works card (numbered steps, the three phases indented under
  Spec, Dismiss).

## Testing

- **Core** (`Paarde.Core.Tests/Specs/`): discovery grouping (folders, case, `.kiro`, loose files,
  ordering); hash normalization; status file round-trip, corrupt, missing, unknown-version and
  atomic-write cases; `SpecGate` with a table-driven test over every status × lock ×
  needs-review combination plus quick and single-document specs; `RequirementIndex` (headings,
  bold labels, nested, `NFR-`/`AC-`); `TraceabilityReport` (parent coverage, unknown refs, AC
  exclusion); `TaskIdAssigner` (leading IDs, fallback `#n`, stability); parser `completedTasks`
  present/absent/garbage.
- **Presentation**: `SpecStepViewModel` primary/headline for every row of the table above;
  `SpecWorkspaceViewModel` approve/unapprove writes and watcher-driven re-evaluation (temp
  folders); draft runner with `FakeLlmRunner` (new file, existing file → diff, empty response →
  error); `BuildStepViewModel` gate refusal and prompt contents; `CompletionClaimsViewModel`
  mapping, MarkDone writes, dismiss; `FlowGuideViewModel` Back-to-flow label; startup navigation
  target; `InterfaceMode` removal.
- **Avalonia**: a headless render smoke test per flow page in each main state (the approach used
  to audit the app for this spec: `Avalonia.Headless` + Skia, `CaptureRenderedFrame`) asserting
  no binding errors and that key controls exist. Built as its own project,
  `Paarde.Avalonia.RenderTests`: Avalonia allows one UI thread per process, and the unit tests in
  `Paarde.Avalonia.Tests` already claim it. It starts the real app (DI, settings, shell) headless
  on a temp demo project and walks every flow page in one test.
- **Manual**: AC-1 with the real CLI on a throwaway folder; AC-3 on this repo.

## Risks

- **Agent ignores the one-file / template instructions.** Mitigation: the draft runner takes the
  first `.md` proposal whatever its path, and the user always reviews before approving.
- **Reference parsing false positives** (e.g. "R2" in prose). Mitigation: only the trailing
  reference group counts when one is present, and coverage only ever warns (R5.3).
- **Removing Editor-focused mode upsets existing users.** Mitigation: every tool page is still one
  click away from any step, and Explorer keeps its full editor, Assistant-free.
- **`spec.json` merge conflicts** in teams. It's small and line-oriented (pretty-printed), and a
  conflict resolves by re-approving.
