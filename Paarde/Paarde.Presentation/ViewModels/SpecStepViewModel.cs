using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Helpers;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// The guided flow's Spec step: one simple screen. With no specs yet it asks for a few sentences
// and has the agent draft a checklist spec; otherwise it's a picker, a plain read-only checklist
// of the chosen spec, New spec, and Edit spec (the full ToDo editor). Its big button builds the
// open items.
public sealed partial class SpecStepViewModel : ObservableObject, IFlowStepPage, INavigationAware
{
    private readonly IFlowCoordinator _coordinator;
    private readonly SpecTodoViewModel _spec;
    private readonly PromptViewModel _prompt;
    private readonly IPromptResultStore _results;
    private readonly BuildStepViewModel _build;
    private bool _syncingSelection;
    private bool _justDrafted;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPicker))]
    private bool hasSpecs;

    [ObservableProperty]
    private SpecFileOption? selectedSpec;

    // "Describe the feature" panel: shown when there are no specs, or after New spec.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPicker), nameof(ShowChecklist))]
    private bool showDescribe;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DraftSpecCommand), nameof(WriteSpecMyselfCommand))]
    private string featureDescription = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPicker), nameof(ShowChecklist))]
    [NotifyCanExecuteChangedFor(nameof(DraftSpecCommand), nameof(WriteSpecMyselfCommand))]
    private bool isDrafting;

    [ObservableProperty]
    private string draftError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChecklist))]
    private bool hasChecklist;

    [ObservableProperty]
    private string progressText = string.Empty;

    [ObservableProperty]
    private string flowPrimaryLabel = string.Empty;

    [ObservableProperty]
    private ICommand? flowPrimaryCommand;

    [ObservableProperty]
    private bool flowPrimaryIsNavigationOnly;

    [ObservableProperty]
    private string? flowStatus;

    [ObservableProperty]
    private string? flowInstruction;

    [ObservableProperty]
    private string? flowHelp;

    [ObservableProperty]
    private bool flowPrimaryPulse;

    public SpecStepViewModel(
        IFlowCoordinator coordinator,
        SpecTodoViewModel spec,
        PromptViewModel prompt,
        IPromptResultStore results,
        BuildStepViewModel build)
    {
        _coordinator = coordinator;
        _spec = spec;
        _prompt = prompt;
        _results = results;
        _build = build;
        _spec.PropertyChanged += OnSpecPropertyChanged;
        _coordinator.StateChanged += (_, _) => UpdatePrimary();
        UpdatePrimary();
    }

    public FlowStep FlowStep => FlowStep.Spec;

    // The agent's live output while it drafts a spec.
    public PromptViewModel Prompt => _prompt;

    public ObservableCollection<SpecFileOption> Specs { get; } = new();

    public ObservableCollection<SpecChecklistRow> Checklist { get; } = new();

    public bool ShowPicker => HasSpecs && !ShowDescribe && !IsDrafting;

    public bool ShowChecklist => HasChecklist && !ShowDescribe && !IsDrafting;

    public bool IsReworking => _coordinator.LastEntryReason == FlowEntryReason.Rework && _coordinator.CurrentStep == FlowStep.Spec;

    public async void OnNavigatedTo(object parameter)
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            DraftError = $"Couldn't read the specs: {ex.Message}";
        }
    }

    public void OnNavigatedFrom()
    {
    }

    public async Task RefreshAsync()
    {
        await _spec.RefreshAsync();
        RefreshSpecList();
        if (!HasSpecs)
        {
            ShowDescribe = true;
        }
        else if (_spec.OpenSpecPath is null && Specs.FirstOrDefault() is { } first)
        {
            await _spec.OpenSpecFileAsync(first.FullPath);
        }

        SyncSelection();
        RefreshChecklist();
    }

    private void RefreshSpecList()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        var found = string.IsNullOrWhiteSpace(folder) ? [] : SpecFileDiscovery.Discover(folder);
        if (_spec.OpenSpecPath is { } open && File.Exists(open) && !found.Contains(open))
        {
            found = [.. found, open];
        }

        Specs.Clear();
        foreach (var path in found)
        {
            Specs.Add(new SpecFileOption(path, DisplayName(path, folder)));
        }

        HasSpecs = Specs.Count > 0;
    }

    private static string DisplayName(string path, string folder)
    {
        var relative = string.IsNullOrWhiteSpace(folder) ? path : Path.GetRelativePath(folder, path);
        var parts = relative.Replace('\\', '/').Split('/');
        // specs/<name>/tasks.md reads best as "<name>"; anything else as its relative path.
        return parts.Length == 3 && parts[0] == "specs" && parts[2] is "tasks.md" ? parts[1] : relative.Replace('\\', '/');
    }

    private void SyncSelection()
    {
        _syncingSelection = true;
        try
        {
            SelectedSpec = Specs.FirstOrDefault(s => string.Equals(s.FullPath, _spec.OpenSpecPath, StringComparison.Ordinal));
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    partial void OnSelectedSpecChanged(SpecFileOption? value)
    {
        if (_syncingSelection || value is null)
        {
            return;
        }

        _ = OpenAsync(value.FullPath);
    }

    private async Task OpenAsync(string path)
    {
        _justDrafted = false;
        await _spec.OpenSpecFileAsync(path);
        SyncSelection();
        RefreshChecklist();
    }

    private void OnSpecPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpecTodoViewModel.DocumentText) or nameof(SpecTodoViewModel.IsLoaded)
            or nameof(SpecTodoViewModel.DoneCount) or nameof(SpecTodoViewModel.TotalCount))
        {
            RefreshChecklist();
        }
    }

    private void RefreshChecklist()
    {
        Checklist.Clear();
        foreach (var row in _spec.GetChecklist(highlightOpen: IsReworking))
        {
            Checklist.Add(row);
        }

        HasChecklist = _spec.IsLoaded && Checklist.Count > 0;
        ProgressText = _spec.IsLoaded ? $"{_spec.DoneCount} of {_spec.TotalCount} done" : string.Empty;
        UpdatePrimary();
    }

    [RelayCommand]
    private void NewSpec()
    {
        DraftError = string.Empty;
        ShowDescribe = true;
        UpdatePrimary();
    }

    [RelayCommand]
    private void CancelNewSpec()
    {
        DraftError = string.Empty;
        ShowDescribe = !HasSpecs;
        UpdatePrimary();
    }

    // The full ToDo editor, still inside the Spec step; its "Done editing" comes back here.
    [RelayCommand]
    private void EditSpec() =>
        _coordinator.GoToPage(typeof(SpecTodoViewModel).FullName!, FlowStep.Spec, FlowEntryReason.User);

    [RelayCommand]
    private void Build()
    {
        _build.PrepareFromSpec();
        _coordinator.GoTo(FlowStep.Implement, FlowEntryReason.Next);
    }

    [RelayCommand]
    private void GoToTest() => _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);

    [RelayCommand]
    private void CancelDraft()
    {
        if (_prompt.CancelPromptCommand.CanExecute(null))
        {
            _prompt.CancelPromptCommand.Execute(null);
        }
    }

    private bool CanDraft() => !IsDrafting && !_prompt.IsRunning && !string.IsNullOrWhiteSpace(FeatureDescription)
        && !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath);

    // Has the agent turn the description into specs/<name>/tasks.md, then opens it.
    [RelayCommand(CanExecute = nameof(CanDraft))]
    private async Task DraftSpecAsync()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        var target = NewSpecPath(folder, FeatureDescription);
        var relative = Path.GetRelativePath(folder, target).Replace('\\', '/');

        DraftError = string.Empty;
        IsDrafting = true;
        UpdatePrimary();
        try
        {
            _prompt.LoadLaunchRequest(new PromptLaunchRequest(DraftPrompt(FeatureDescription, relative), folder, AutoRun: false));
            await _prompt.RunPromptCommand.ExecuteAsync(null);

            var file = _results.Files.FirstOrDefault(f => f.FilePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase));
            if (file is null || string.IsNullOrWhiteSpace(file.ProposedContent))
            {
                DraftError = string.IsNullOrWhiteSpace(_prompt.StatusMessage) || _prompt.StatusSeverity != NotificationSeverity.Error
                    ? "The agent didn't write a spec. Try describing the feature again, or click Write it myself."
                    : _prompt.StatusMessage;
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, file.ProposedContent);
            FeatureDescription = string.Empty;
            ShowDescribe = false;
            _justDrafted = true;
            await OpenNewSpecAsync(target);
        }
        catch (Exception ex)
        {
            DraftError = $"Couldn't draft the spec: {ex.Message}";
        }
        finally
        {
            // The draft isn't something to review or build: clear it so the Build step starts fresh.
            _prompt.LoadLaunchRequest(new PromptLaunchRequest(string.Empty, folder, AutoRun: false));
            _results.SetResult(string.Empty, [], folder);
            IsDrafting = false;
            UpdatePrimary();
        }
    }

    // A blank checklist spec named after the description, opened in the full editor.
    [RelayCommand(CanExecute = nameof(CanWriteMyself))]
    private async Task WriteSpecMyselfAsync()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        var target = NewSpecPath(folder, FeatureDescription);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, BlankSpec(FeatureDescription));
            FeatureDescription = string.Empty;
            ShowDescribe = false;
            await OpenNewSpecAsync(target);
            EditSpec();
        }
        catch (Exception ex)
        {
            DraftError = $"Couldn't create the spec: {ex.Message}";
        }
    }

    private bool CanWriteMyself() => !IsDrafting && !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath);

    private async Task OpenNewSpecAsync(string path)
    {
        await _spec.OpenSpecFileAsync(path);
        RefreshSpecList();
        SyncSelection();
        RefreshChecklist();
    }

    // specs/<slug>/tasks.md, with -2, -3… when the folder already exists.
    public static string NewSpecPath(string workingDirectory, string description)
    {
        var slug = Slug(description);
        var path = Path.Combine(workingDirectory, "specs", slug, "tasks.md");
        for (var i = 2; Directory.Exists(Path.GetDirectoryName(path)); i++)
        {
            path = Path.Combine(workingDirectory, "specs", $"{slug}-{i}", "tasks.md");
        }

        return path;
    }

    // The first few words, lower-case, joined by dashes ("Add a login page" → "add-a-login-page").
    public static string Slug(string text)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }

            if (words.Count == 5)
            {
                break;
            }
        }

        if (current.Length > 0 && words.Count < 5)
        {
            words.Add(current.ToString());
        }

        return words.Count == 0 ? "new-feature" : string.Join('-', words);
    }

    public static string DraftPrompt(string description, string relativePath) =>
        $"""
        Write a spec for the feature described below, as one new Markdown file at {relativePath}.
        Don't change any other file.

        Format:
        - Start with "# " and a short feature name, then one paragraph saying what the feature does and why.
        - Then a "## Tasks" section: 4 to 12 small, testable checklist items written as "- [ ] ...".
          Put sub-items under an item, indented two spaces, only where they help.
        - Each item should be something an agent can build and a test can check.

        Feature:
        {description.Trim()}
        """;

    private static string BlankSpec(string description)
    {
        var title = string.IsNullOrWhiteSpace(description) ? "New feature" : description.Trim().Split('\n')[0];
        if (title.Length > 60)
        {
            title = title[..60].TrimEnd();
        }

        return $"# {title}\n\n{description.Trim()}\n\n## Tasks\n\n- [ ] First task\n";
    }

    private void UpdatePrimary()
    {
        FlowPrimaryPulse = false;
        if (IsDrafting)
        {
            Set("Writing the spec…", null, false);
            FlowInstruction = "The agent is writing your spec.";
            FlowHelp = "This usually takes a minute or two. You'll see the checklist here when it's done.";
            return;
        }

        if (ShowDescribe)
        {
            Set("Draft spec with the agent", DraftSpecCommand, false);
            FlowInstruction = HasSpecs ? "Describe the new feature." : "Describe the feature you want to build.";
            FlowHelp = "A few sentences is enough. The agent turns it into a checklist you can check and change.";
            return;
        }

        if (!_spec.IsLoaded)
        {
            Set("Choose a spec", null, false);
            FlowInstruction = "Choose what to build.";
            FlowHelp = "Pick a spec from the list, or click New spec.";
            return;
        }

        var name = _spec.OpenSpecDisplayName ?? "this spec";
        var open = _spec.GetOpenItemTitles().Count;
        if (open == 0)
        {
            Set("Test it →", GoToTestCommand, true);
            FlowInstruction = $"Every item in {name} is done.";
            FlowHelp = "Continue to test it, or pick another spec.";
            return;
        }

        Set($"Build {open} item{(open == 1 ? "" : "s")} →", BuildCommand, true);
        FlowPrimaryPulse = _justDrafted;
        if (IsReworking)
        {
            FlowInstruction = "Update the spec, then build again.";
            FlowHelp = "The highlighted items are still open. Click Edit spec to change them.";
        }
        else if (_justDrafted)
        {
            FlowInstruction = $"Here's the plan for {name}. Does it look right?";
            FlowHelp = "Click Edit spec to change anything, or Build when it looks right.";
        }
        else
        {
            FlowInstruction = $"Check the plan for {name}.";
            FlowHelp = $"{open} item{(open == 1 ? " is" : "s are")} left to build. Click Edit spec to change it, or Build when it looks right.";
        }
    }

    private void Set(string label, ICommand? command, bool navigationOnly)
    {
        FlowPrimaryLabel = label;
        FlowPrimaryCommand = command;
        FlowPrimaryIsNavigationOnly = navigationOnly;
    }

    partial void OnFlowHelpChanged(string? value) => FlowStatus = value;
}
