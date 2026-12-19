using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/code-mode T5 (R5.10): see IActivePromptResults. Listens to both sessions' stores and forwards
// only the active one's changes, so a run finishing in the other mode changes nothing here.
public sealed class ActivePromptResults : ObservableObject, IActivePromptResults
{
    private static readonly string[] StoreProperties =
    [
        nameof(IPromptResultStore.Tutorial),
        nameof(IPromptResultStore.WorkingDirectoryPath),
        nameof(IPromptResultStore.SessionId),
        nameof(IPromptResultStore.CompletedTasks),
        nameof(IPromptResultStore.Target),
    ];

    private readonly AgentSessions _sessions;
    private readonly MirrorCollection _files = new();

    public ActivePromptResults(AgentSessions sessions)
    {
        _sessions = sessions;
        Mode = sessions.Active.Mode;
        _files.ReplaceAll(Store.Files);

        foreach (var store in new[] { sessions.Spec.Results, sessions.Code.Results })
        {
            store.Files.CollectionChanged += (sender, e) => OnStoreFilesChanged(store, e);
            store.PropertyChanged += (_, e) => OnStorePropertyChanged(store, e);
        }

        sessions.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AgentSessions.Active) && sessions.Active.Mode != Mode)
            {
                OnSwitched();
            }
        };
    }

    public WorkMode Mode { get; private set; }

    public IPromptResultStore Store => _sessions.For(Mode).Results;

    public event EventHandler? Switched;

    public string Tutorial => Store.Tutorial;

    public string WorkingDirectoryPath => Store.WorkingDirectoryPath;

    public string? SessionId => Store.SessionId;

    public ObservableCollection<ProposedFileChangeViewModel> Files => _files;

    public IReadOnlyList<string> CompletedTasks => Store.CompletedTasks;

    public BuildTarget? Target => Store.Target;

    public void SetResult(string tutorial, IReadOnlyList<ProposedFileChangeViewModel> files, string workingDirectoryPath, string? sessionId = null,
        IReadOnlyList<string>? completedTasks = null, BuildTarget? target = null) =>
        Store.SetResult(tutorial, files, workingDirectoryPath, sessionId, completedTasks, target);

    private void OnSwitched()
    {
        Mode = _sessions.Active.Mode;
        _files.ReplaceAll(Store.Files);
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(Store));
        foreach (var name in StoreProperties)
        {
            OnPropertyChanged(name);
        }

        Switched?.Invoke(this, EventArgs.Empty);
    }

    private void OnStoreFilesChanged(IPromptResultStore store, NotifyCollectionChangedEventArgs e)
    {
        if (!ReferenceEquals(store, Store))
        {
            return;
        }

        _files.Mirror(store.Files, e);
    }

    private void OnStorePropertyChanged(IPromptResultStore store, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(store, Store))
        {
            OnPropertyChanged(e.PropertyName);
        }
    }

    // Follows the forwarded store's changes one for one, and swaps its contents with a single Reset.
    private sealed class MirrorCollection : ObservableCollection<ProposedFileChangeViewModel>
    {
        public void ReplaceAll(IEnumerable<ProposedFileChangeViewModel> items)
        {
            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }

        public void Mirror(IList<ProposedFileChangeViewModel> source, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add when e.NewItems is not null && e.NewStartingIndex >= 0:
                    for (var i = 0; i < e.NewItems.Count; i++)
                    {
                        Insert(e.NewStartingIndex + i, (ProposedFileChangeViewModel)e.NewItems[i]!);
                    }

                    break;
                case NotifyCollectionChangedAction.Remove when e.OldItems is not null && e.OldStartingIndex >= 0:
                    for (var i = 0; i < e.OldItems.Count; i++)
                    {
                        RemoveAt(e.OldStartingIndex);
                    }

                    break;
                default:
                    ReplaceAll(source);
                    break;
            }
        }
    }
}
