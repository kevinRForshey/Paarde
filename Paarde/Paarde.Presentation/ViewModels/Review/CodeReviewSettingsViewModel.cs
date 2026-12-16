using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Review;

// One radio button of the review mode group.
public sealed partial class ReviewModeOptionViewModel(CodeReviewSettingsViewModel owner, ReviewMode mode, string label, string description) : ObservableObject
{
    public ReviewMode Mode { get; } = mode;

    public string Label { get; } = label;

    public string Description { get; } = description;

    [ObservableProperty]
    private bool _isEnabled = true;

    // R8.3: why a mode below the project's minimum can't be picked.
    [ObservableProperty]
    private string? _lockReason;

    private bool _isChecked;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value)
            {
                return;
            }

            if (value)
            {
                _ = owner.RequestModeAsync(Mode);
            }
            else
            {
                // Unticking happens when another option is picked; the owner sets the real state.
                OnPropertyChanged();
            }
        }
    }

    internal void SetChecked(bool value)
    {
        _isChecked = value;
        OnPropertyChanged(nameof(IsChecked));
    }
}

// specs/enforced-code-review T9 (R1.1, R1.2, R1.4, R7.3, R8.3, R8.7): the Code review section of
// Settings. Edits save straight away through IReviewPolicyProvider.
public sealed partial class CodeReviewSettingsViewModel : ObservableObject
{
    private readonly IReviewPolicyProvider _provider;
    private readonly IDialogService _dialog;
    private readonly IWorkingDirectoryContext _workingDirectory;
    private bool _loading;

    public CodeReviewSettingsViewModel(IReviewPolicyProvider provider, IDialogService dialog, IWorkingDirectoryContext workingDirectory)
    {
        _provider = provider;
        _dialog = dialog;
        _workingDirectory = workingDirectory;
        Modes =
        [
            new(this, ReviewMode.Off, "Off", "Apply changes without a review step."),
            new(this, ReviewMode.Required, "Required", "Tick each changed file as reviewed before applying. Spec documents also need a question answered."),
            new(this, ReviewMode.SuperStrict, "Super strict", "Answer a question about each changed file before ticking it."),
        ];
        provider.PolicyChanged += (_, _) => Load();
        Load();
    }

    public ObservableCollection<ReviewModeOptionViewModel> Modes { get; }

    [ObservableProperty]
    private ReviewMode _mode;

    [ObservableProperty]
    private int _largeFileThreshold = ReviewPolicy.DefaultLargeFileThreshold;

    [ObservableProperty]
    private int _largeLineThreshold = ReviewPolicy.DefaultLargeLineThreshold;

    [ObservableProperty]
    private bool _commitTrailer;

    // R8.4: what the project's policy changes, shown under the section header. Null with no policy.
    [ObservableProperty]
    private string? _projectPolicyNote;

    // R8.6.
    [ObservableProperty]
    private string? _projectPolicyProblem;

    [ObservableProperty]
    private string? _statusMessage;

    public bool HasProjectPolicyNote => ProjectPolicyNote is not null;

    public bool HasProjectPolicyProblem => ProjectPolicyProblem is not null;

    public bool CanCreateProjectPolicy => !string.IsNullOrWhiteSpace(_workingDirectory.CurrentPath);

    // R1.4: lowering enforcement asks first; cancelling puts the radio back.
    public async Task RequestModeAsync(ReviewMode mode)
    {
        if (mode == Mode)
        {
            SyncRadios();
            return;
        }

        if (mode < Mode)
        {
            var confirmed = await _dialog.ConfirmAsync(
                "Lower code review enforcement?",
                mode == ReviewMode.Off
                    ? "Changes will be applied without anyone having to review them."
                    : "Changed files will no longer need a question answered before they're ticked.",
                "Lower it",
                "Keep current");
            if (!confirmed)
            {
                SyncRadios();
                return;
            }
        }

        Mode = mode;
        SyncRadios();
        await SaveAsync();
    }

    partial void OnLargeFileThresholdChanged(int value)
    {
        if (value < 1)
        {
            LargeFileThreshold = 1;
            return;
        }

        _ = SaveAsync();
    }

    partial void OnLargeLineThresholdChanged(int value)
    {
        if (value < 1)
        {
            LargeLineThreshold = 1;
            return;
        }

        _ = SaveAsync();
    }

    partial void OnCommitTrailerChanged(bool value) => _ = SaveAsync();

    partial void OnProjectPolicyNoteChanged(string? value) => OnPropertyChanged(nameof(HasProjectPolicyNote));

    partial void OnProjectPolicyProblemChanged(string? value) => OnPropertyChanged(nameof(HasProjectPolicyProblem));

    // R8.7: the only way Paarde writes .paarde/review-policy.json.
    [RelayCommand]
    private async Task CreateProjectPolicyAsync()
    {
        var root = _workingDirectory.CurrentPath;
        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        var confirmed = await _dialog.ConfirmAsync(
            "Create project review policy?",
            $"This writes {ReviewPolicyFile.RelativePath} with your current settings as the minimum for everyone who opens this project in Paarde. Commit it to share it.",
            "Create",
            "Cancel");
        if (!confirmed)
        {
            return;
        }

        try
        {
            ReviewPolicyFile.Write(root, _provider.Local);
            StatusMessage = $"Wrote {ReviewPolicyFile.RelativePath}.";
            await _provider.RefreshAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"Couldn't write {ReviewPolicyFile.RelativePath}: {ex.Message}";
        }
    }

    private async Task SaveAsync()
    {
        if (_loading)
        {
            return;
        }

        await _provider.SaveLocalAsync(new ReviewPolicy(Mode, LargeFileThreshold, LargeLineThreshold, CommitTrailer));
    }

    private void Load()
    {
        _loading = true;
        try
        {
            var local = _provider.Local;
            Mode = local.Mode;
            LargeFileThreshold = local.LargeFileThreshold;
            LargeLineThreshold = local.LargeLineThreshold;
            CommitTrailer = local.CommitTrailer;
            var repo = _provider.Repo;
            ProjectPolicyProblem = repo?.Problem;
            ProjectPolicyNote = repo is null ? null : DescribeRepo(repo);
            foreach (var option in Modes)
            {
                var locked = repo?.MinimumMode is { } min && option.Mode < min;
                option.IsEnabled = !locked;
                option.LockReason = locked ? $"This project requires at least {ReviewRecord.ModeLabel(repo!.MinimumMode!.Value)}." : null;
            }

            SyncRadios();
            OnPropertyChanged(nameof(CanCreateProjectPolicy));
        }
        finally
        {
            _loading = false;
        }
    }

    private void SyncRadios()
    {
        var effective = ReviewPolicyFile.Merge(new ReviewPolicy(Mode, LargeFileThreshold, LargeLineThreshold, CommitTrailer), _provider.Repo).Mode;
        foreach (var option in Modes)
        {
            option.SetChecked(option.Mode == effective);
        }
    }

    private static string DescribeRepo(RepoReviewPolicy repo)
    {
        var parts = new List<string>();
        if (repo.MinimumMode is { } min && min != ReviewMode.Off)
        {
            parts.Add($"at least {ReviewRecord.ModeLabel(min)} review");
        }

        if (repo.LargeFileThreshold is { } files)
        {
            parts.Add($"large changes from {files + 1} files");
        }

        if (repo.LargeLineThreshold is { } lines)
        {
            parts.Add($"or {lines + 1} changed lines");
        }

        if (repo.CommitTrailer == true)
        {
            parts.Add("a review line in commit messages");
        }

        return parts.Count == 0
            ? $"This project has a {ReviewPolicyFile.RelativePath} with no requirements."
            : $"This project's {ReviewPolicyFile.RelativePath} asks for {string.Join(", ", parts)}. Where it's stricter than your settings, it wins.";
    }
}
