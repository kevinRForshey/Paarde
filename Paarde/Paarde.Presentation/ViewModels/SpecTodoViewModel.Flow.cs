using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// Epic 35: read-only views of the open spec that the guided flow's Spec / Build / Test / Save
// steps use to show the checklist and build prompts, the outcome card and the commit message.
public partial class SpecTodoViewModel : IFlowSpecSource
{
    // Leaf task titles (items with their own checkbox and no checkable children) that are still open.
    public IReadOnlyList<string> GetOpenItemTitles() => LeafItems(done: false);

    public IReadOnlyList<string> GetDoneItemTitles() => LeafItems(done: true);

    public SpecBuildContext? GetBuildContext() =>
        _session.Path is null ? null : SpecBuildContext.Load(_session.Path, _session.Document);

    public IReadOnlyList<BuildTask> ResolveTasks(IReadOnlyList<string> ids)
    {
        if (_session.Document is null || ids.Count == 0)
        {
            return [];
        }

        var assigner = TaskIdAssigner.Assign(_session.Document);
        var result = new List<BuildTask>();
        foreach (var id in ids)
        {
            if (assigner.Find(id) is { Checked: not true } item && !result.Any(t => ReferenceEquals(t.Item, item)))
            {
                result.Add(SpecBuildContext.BuildTaskOf(assigner.IdOf(item)!, item));
            }
        }

        return result;
    }

    public async Task<int> MarkTasksDoneAsync(IReadOnlyList<string> ids)
    {
        var tasks = ResolveTasks(ids);
        if (_session.Editor is not { } editor || tasks.Count == 0)
        {
            return 0;
        }

        var ticked = tasks.Count(t => editor.SetChecked(t.Item!, true));
        if (ticked > 0)
        {
            Checklist.Refresh();
            UpdatePendingState();
            await SaveCoreAsync();
        }

        return ticked;
    }

    public async Task<int> MarkTasksOpenAsync(IReadOnlyList<string> ids)
    {
        if (_session.Document is null || _session.Editor is not { } editor || ids.Count == 0)
        {
            return 0;
        }

        var assigner = TaskIdAssigner.Assign(_session.Document);
        var unticked = ids.Select(assigner.Find).OfType<SpecItem>().Distinct().Count(item => editor.SetChecked(item, false));
        if (unticked > 0)
        {
            Checklist.Refresh();
            UpdatePendingState();
            await SaveCoreAsync();
        }

        return unticked;
    }

    public async Task<int> ReopenTasksAsync(IReadOnlyDictionary<string, string> notesById)
    {
        if (_session.Document is null || _session.Editor is not { } editor || notesById.Count == 0)
        {
            return 0;
        }

        var assigner = TaskIdAssigner.Assign(_session.Document);
        var reopened = 0;
        foreach (var (id, note) in notesById)
        {
            if (assigner.Find(id) is { Checked: true } item && editor.SetChecked(item, false))
            {
                editor.AddNote(item, note);
                reopened++;
            }
        }

        if (reopened > 0)
        {
            Checklist.Refresh();
            UpdatePendingState();
            await SaveCoreAsync();
        }

        return reopened;
    }

    // A readable name for the open spec: its folder for the usual specs/<name>/tasks.md layout,
    // otherwise the file name without extension.
    public string? OpenSpecDisplayName
    {
        get
        {
            if (string.IsNullOrEmpty(_session.Path))
            {
                return null;
            }

            var fileName = Path.GetFileNameWithoutExtension(_session.Path);
            var folder = Path.GetFileName(Path.GetDirectoryName(_session.Path));
            return fileName is "tasks" or "requirements" or "design" && !string.IsNullOrEmpty(folder) ? folder : fileName;
        }
    }

    // The open spec as a plain checklist for the flow's Spec step: headings and checkbox items in
    // document order, indented by depth. Open items are highlighted when highlightOpen is set
    // (the spec is being reworked after a failed test).
    public IReadOnlyList<SpecChecklistRow> GetChecklist(bool highlightOpen = false) =>
        _session.Document is null ? [] : SpecChecklistBuilder.Build(_session.Document, highlightOpen);

    // Opens a spec file by path (the flow's Spec step picker and New spec), asking first when the
    // open spec has unsaved edits.
    public async Task<bool> OpenSpecFileAsync(string path)
    {
        if (_session.IsOpen(path))
        {
            return true;
        }

        if (HasUnsavedChanges && !await ConfirmDiscardAsync())
        {
            return false;
        }

        SetSelectedSpecSilently(Files.FindOrAdd(path));
        await OpenSpecAsync(path, selectKey: null);
        return _session.IsOpen(path);
    }

    private IReadOnlyList<string> LeafItems(bool done) =>
        _session.Document is null
            ? []
            : _session.Document.AllItems()
                .Where(i => i.HasOwnCheckbox && i.CheckableItems().Count() == 1 && i.Checked == done)
                .Select(i => i.Title)
                .ToList();
}
