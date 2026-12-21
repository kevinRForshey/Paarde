using System.Collections.ObjectModel;

using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Services;

// specs/code-mode T17 (R8.1, R8.2): what "Turn chat into a spec" reads from the Code session - each
// prompt sent, in order, and the files its applies changed (an undone apply's files are dropped).
public sealed class AgentChatLog
{
    private readonly List<IReadOnlyList<string>> _applies = [];

    public ObservableCollection<string> Prompts { get; } = [];

    public IReadOnlyList<string> ChangedFiles =>
        _applies.SelectMany(a => a).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public event EventHandler? Changed;

    // A prompt is recorded when its run starts (IsRunning turns true), with the text as sent.
    public void Watch(PromptViewModel prompt) => prompt.PropertyChanged += (_, e) =>
    {
        if (e.PropertyName == nameof(PromptViewModel.IsRunning) && prompt.IsRunning && !string.IsNullOrWhiteSpace(prompt.PromptText))
        {
            Prompts.Add(prompt.PromptText.Trim());
            Changed?.Invoke(this, EventArgs.Empty);
        }
    };

    public void RecordApplied(IReadOnlyList<string> files)
    {
        if (files.Count > 0)
        {
            _applies.Add(files);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Undo pops the shared stack's newest apply; it's this session's only if its files match.
    public void RecordUndone(IReadOnlyList<string> files)
    {
        if (_applies.Count > 0 && _applies[^1].Intersect(files, StringComparer.OrdinalIgnoreCase).Any())
        {
            _applies.RemoveAt(_applies.Count - 1);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RecordRevertedAll()
    {
        _applies.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
