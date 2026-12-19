using System.ComponentModel;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Prompt;
using Paarde.Core.Contracts.Services;

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paarde.Presentation.ViewModels;

// Composes the two existing page view models (Compose/Review) behind one docked
// "Assistant" panel living inside ExplorerView, instead of Main/Prompt/Tutorial/Diffs being
// separate navigation destinations. Registered AddSingleton (same as Compose/Review themselves,
// per design.md) so it's reachable from HistoryViewModel's Fork/Rerun without depending on
// ExplorerView ever having been constructed.
// specs/code-mode T13 (R5.3, R5.8): with AgentSessions it shows the active mode's session, so the
// Agent panel holds the Code session in Code mode. HistoryViewModel's Fork/Rerun lands there too.
public partial class AssistantPanelViewModel : ObservableObject
{
    private readonly PromptViewModel _compose;
    private readonly TutorialViewModel _review;
    private readonly IPromptResultStore _results;
    private readonly AgentSessions? _sessions;

    [ObservableProperty]
    private int selectedTabIndex; // 0 = Compose, 1 = Review

    public PromptViewModel Compose => _sessions?.Active.Prompt ?? _compose;

    public TutorialViewModel Review => _sessions?.Active.Review ?? _review;

    // The Code session's file and selection chips (T12); null in Spec mode.
    public PromptContextChipsViewModel? Context => Compose.Context;

    public AssistantPanelViewModel(PromptViewModel compose, TutorialViewModel review, IPromptResultStore promptResultStore, AgentSessions? sessions = null)
    {
        _compose = compose;
        _review = review;
        _results = promptResultStore;
        _sessions = sessions;

        // A finished run (successful or not - IPromptResultStore.Tutorial is set either way)
        // should put the narrative in front of the user without them having to click anything.
        // The docked panel lives on Explorer; a run from the flow's Build step shows its own review.
        // Both sessions' stores are watched, but only the one the panel shows flips the tab: a Spec
        // run finishing while the user is in Code mode mustn't pull them off their prompt (R5.8).
        promptResultStore.PropertyChanged += OnResultsChanged;
        if (sessions is not null)
        {
            if (!ReferenceEquals(sessions.Code.Results, promptResultStore))
            {
                sessions.Code.Results.PropertyChanged += OnResultsChanged;
            }

            sessions.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AgentSessions.Active))
                {
                    OnPropertyChanged(nameof(Compose));
                    OnPropertyChanged(nameof(Review));
                    OnPropertyChanged(nameof(Context));
                }
            };
        }
    }

    public void ShowCompose() => SelectedTabIndex = 0;

    public void ShowReview() => SelectedTabIndex = 1;

    private void OnResultsChanged(object? sender, PropertyChangedEventArgs e)
    {
        var active = _sessions?.Active.Results ?? _results;
        if (e.PropertyName == nameof(IPromptResultStore.Tutorial) && ReferenceEquals(sender, active))
        {
            ShowReview();
        }
    }
}
