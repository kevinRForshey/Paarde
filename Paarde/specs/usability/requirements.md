# Requirements — Usability

## Context

Paarde wraps the Claude Code CLI in a guided, spec-driven flow (Project → Spec → Build → Test →
Save). Today it is built for one developer working alone on one machine:

- Settings are stored per user in `%AppData%/Paarde/ApplicationData`. The only baseline a team can
  share is the code review policy (`.paarde/review-policy.json`, enforced-code-review R8).
- The agent runs either with the CLI's own login or with an Anthropic API key typed into Settings.
  There is no way to use an endpoint the organization provides, limit which models can be used, or
  cap spending.
- Agent tools are a single read-only on/off switch. A project can't say which files may never be
  sent to the model or changed by it.
- Each run reports its cost, tokens and duration, but these aren't kept, added up or limited.
- Apply history and review records exist only on the local machine, and in no form that answers
  who asked for what, what was applied and who reviewed it.
- The Save step commits to a branch and can push it. It doesn't follow a team's branch naming,
  protect shared branches or open a pull request.
- New specs start from built-in template headings. A team can't supply its own templates or coding
  conventions.

This spec is for three groups: developers building applications inside a company, team leads who
set the rules for a repository, and IT administrators who install and manage Paarde on many
machines. The ease-of-use spec (`specs/ease-of-use/`) covers first-run friction for a single user.
This spec covers what changes when that user works in a team, in an organization that has rules.

## Requirements

### R1 — Team settings in the repository

- **R1.1** A project can commit a shared settings file to its repository that sets that project's
  defaults for the build command, test command, run configuration, spec folder and spec templates.
- **R1.2** When a project with a shared settings file is opened, Paarde uses the file's values
  unless the user has overridden them locally for that project.
- **R1.3** Settings marks each value that comes from the shared file, naming the file it comes
  from.
- **R1.4** The user can reset a locally overridden value to the project's value with one action.
- **R1.5** A malformed shared settings file doesn't stop the project from opening. Paarde shows a
  warning naming the file and the problem, and uses its own defaults for any values it can't read.
- **R1.6** Paarde writes the shared settings file only when the user explicitly asks it to create
  or update the file, and only after a confirmation.

### R2 — Organization policy

- **R2.1** An administrator can set a machine-wide policy that lives outside every repository and
  outside the user's settings folder. A standard (non-administrator) user can't change it from
  inside Paarde.
- **R2.2** The organization policy can set a minimum code review mode, require the commit trailer,
  turn agent tools off, and limit which LLM endpoints and which models may be used.
- **R2.3** When the organization policy, the project policy and the user's settings disagree, the
  strictest value wins.
- **R2.4** Every Settings option that a policy rules out is shown disabled, with a reason that names
  where the rule comes from (organization or project).
- **R2.5** One view lists every policy-controlled setting, with its effective value and the source
  that set it.
- **R2.6** If the organization policy is malformed or can't be read, every field it could control
  takes its most restrictive value (fail closed), and the user is told which file failed and why.

### R3 — Accounts, credentials and network

- **R3.1** Credentials that Paarde stores, such as an API key, are kept in the operating system's
  credential store, never in plain-text settings files.
- **R3.2** No credential appears in logs, exported records, error messages or copied diagnostics.
- **R3.3** When policy allows, the user can point Paarde at an LLM endpoint the organization
  provides, such as a gateway or a cloud-hosted model, instead of the public Anthropic endpoint.
- **R3.4** Paarde works through an HTTP(S) proxy that the user or a policy configures, including
  proxies that need a corporate root certificate trusted by the operating system.
- **R3.5** The Project step's ready check reports two separate items, each with a fix: whether the
  configured endpoint can be reached, and whether the credentials are accepted.
- **R3.6** Signing out removes every credential Paarde stored for that account.

### R4 — What the agent may see and change

- **R4.1** A project can list paths that must never be sent to the model (excluded paths).
- **R4.2** Files under excluded paths never reach the model by any route: prompt context,
  @-mentions, search results or agent tool output.
- **R4.3** A project can list paths the agent may not change (protected paths).
- **R4.4** A proposed change to a protected path still appears in review but can't be applied, and
  the file shows why.
- **R4.5** Paarde ships default excluded paths for common secret files (for example `.env`, private
  keys and credential files). They apply unless the project removes them, and a policy can stop
  projects from removing them.
- **R4.6** Before a prompt is sent, the user can see the list of files that will be sent with it.
- **R4.7** If the text about to be sent contains something that looks like a secret (an API key, a
  private key, or a connection string with a password), Paarde warns and lets the user remove it
  or cancel before anything is sent.

### R5 — Cost and usage

- **R5.1** Paarde records the cost, tokens and duration of every agent run, along with the project
  and spec it belongs to.
- **R5.2** The user can see total cost and tokens for today, for this month, for the open project
  and for the open spec.
- **R5.3** The user or a policy can set a spending limit per day and per month.
- **R5.4** Once a limit has been reached, Paarde won't start another run. It says which limit was
  reached and when it resets. The user can raise a limit they set themselves, but not one set by
  a policy.
- **R5.5** Paarde warns once when spending reaches 80% of a limit.
- **R5.6** The usage record can be exported as CSV.

### R6 — Audit trail

- **R6.1** For each Build run, Paarde records: when it ran, who ran it, the project, spec and tasks,
  the model, the cost, the files proposed, the files applied and the review outcome.
- **R6.2** The full prompt and response are recorded only if the user or a policy turns that on.
  It's off by default.
- **R6.3** The audit record for a chosen date range can be exported in a documented,
  machine-readable format.
- **R6.4** Commits made from the Save step can carry a trailer that links the commit to the spec and
  tasks it implements, and a policy can make the trailer required.
- **R6.5** Audit entries can't be edited or deleted from inside Paarde.

### R7 — Team workflow on Save

- **R7.1** A project or policy can set a branch naming pattern. The Save step then suggests a
  branch name, built from the spec name, that matches the pattern.
- **R7.2** The Save step won't commit directly to a branch the project marks as protected. It
  offers to create a new branch instead.
- **R7.3** After a push to a supported git host, the user can open a pull request from the Save
  step, with a title and description drafted from the spec and the tasks that were completed.
- **R7.4** If the git host isn't supported, or the user isn't signed in to it, the Save step shows
  a link or command for opening the pull request by hand instead of failing.
- **R7.5** If one of the project's commit hooks fails, the work stays uncommitted and the Save step
  shows the hook's output.

### R8 — Team spec templates and conventions

- **R8.1** A project can supply its own templates for requirements, design and tasks. They replace
  the built-in template headings for that project.
- **R8.2** When a project supplies a template, agent drafts of that phase use its headings.
- **R8.3** A project can supply standing instructions, such as coding conventions or architecture
  rules, that are included in every agent run for that project. The user can view them before a
  run starts.
- **R8.4** The spec list can be filtered by status (draft, approved, in progress, done) and
  searched by spec name or requirement text.
- **R8.5** Each spec phase shows who approved it and when, using the approver's git identity.

### R9 — Large, real-world codebases

- **R9.1** On the agreed reference hardware, a repository with 100,000 files opens to a usable
  Project step and explorer in 10 seconds or less.
- **R9.2** Indexing, search and agent context all respect `.gitignore`.
- **R9.3** A subfolder of a monorepo can be opened as a project, and its specs, commands and git
  operations then apply to that subfolder.
- **R9.4** The user can switch between recent projects without restarting, and each project keeps
  its own flow step and open spec.

### R10 — Installation and management

- **R10.1** An administrator can install Paarde for all users of a machine without any prompts
  (silent install) on Windows, macOS and Linux.
- **R10.2** After installation, Paarde runs without administrator rights.
- **R10.3** A policy can turn off every network request that Paarde makes on its own, such as
  update checks and downloads, as opposed to requests made because the user started a run.
- **R10.4** The About page shows the Paarde version, the Claude Code CLI version and the active
  policy sources. It can copy these as a diagnostics report that contains no credentials and no
  file contents.

### R11 — Accessibility and language

- **R11.1** Every action in the flow can be performed with the keyboard alone.
- **R11.2** Every interactive control has a name that screen readers can announce.
- **R11.3** Text and controls meet WCAG 2.1 AA contrast in the light, dark and high-contrast
  themes.
- **R11.4** The UI can be shown in a language other than English without code changes. English is
  the default.

### R12 — Errors and recovery in managed environments

- **R12.1** When a run fails because of the network, the proxy, a certificate, the credentials, a
  policy or a spending limit, the error message says which one it was and what to do next.
- **R12.2** No failure loses spec text or unapplied review edits, and both are still there after a
  restart.

## Acceptance criteria

- **AC-1** A team lead commits a shared settings file containing build and test commands. A
  teammate who clones the repository and opens it in Paarde runs those checks on the Test step
  without setting anything up.
- **AC-2** With an organization policy that turns agent tools off and sets the review mode to
  Required, a user can't turn either setting back in Settings, and each disabled control names
  the organization policy as the reason.
- **AC-3** A corrupted organization policy file leaves Paarde at its most restrictive settings and
  shows a warning that names the file.
- **AC-4** After the user enters an API key, no Paarde settings file, log or diagnostics report
  contains the key.
- **AC-5** With `.env` in a project, no prompt, @-mention, search result or agent tool result sent
  to the model includes the file's contents.
- **AC-6** A proposed change to a protected path can be reviewed but can't be applied.
- **AC-7** With a daily limit of $1.00 reached, starting a Build run is refused with a message
  that names the limit and when it resets.
- **AC-8** After three Build runs, exporting the audit record for today gives three entries, each
  with the time, user, spec, tasks, model, cost, and the files proposed and applied.
- **AC-9** With the branch pattern `feature/{spec}`, the Save step suggests `feature/usability` for
  this spec and won't commit to a branch marked as protected.
- **AC-10** After a push to a supported host, the Save step opens a pull request whose title and
  description come from the spec, and on an unsupported host it shows a manual link instead.
- **AC-11** A project with its own requirements template produces agent drafts that use the
  template's headings.
- **AC-12** The whole flow, from opening a project to saving a commit, can be completed using only
  the keyboard.
- **AC-13** A silent install for all users succeeds on Windows, macOS and Linux, and a standard
  user can then start Paarde.

## Non-goals

- A central server, web admin console or cloud service run by Paarde. Policy and records stay on
  the machine and in the repository.
- Real-time collaboration, such as two people editing the same spec at once. Teams share work
  through git.
- Paarde user accounts or single sign-on into Paarde itself. Identity comes from the operating
  system, git and the LLM provider.
- Billing, invoicing or charging costs back to departments. Usage export (R5.6) is the input for
  that.
- Replacing the git host's own code review or merge rules.
- Changing the approval gates, review modes or quiz rules defined in the sdd-workflow and
  enforced-code-review specs. This spec only lets policy set minimums for them.

## Open questions

1. Which management mechanisms must the organization policy (R2.1) support: a file only, or also
   Windows Group Policy/Intune and macOS configuration profiles?
2. Which git hosts must R7.3 support first (GitHub, Azure DevOps, GitLab, Bitbucket)?
3. Which organization-provided endpoints must R3.3 support first (an internal gateway, Amazon
   Bedrock, Google Vertex AI)?
4. Should audit records only be exported locally (R6.3), or also sent to a central collector such
   as a SIEM?
5. In R6.1 and R8.5, when the operating system user and the git identity differ, which one counts
   as who?
6. Should specs be able to link to issue-tracker items (Jira, Azure Boards, GitHub Issues)?
7. What is the reference hardware for R9.1?
8. Does Paarde make any network requests on its own today, such as update checks, that R10.3
   would need to cover?
