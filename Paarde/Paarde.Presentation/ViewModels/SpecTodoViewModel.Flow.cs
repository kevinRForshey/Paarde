using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.ViewModels;

// Epic 35: read-only views of the open spec that the guided flow's Spec / Build / Test / Save
// steps use to show the checklist and build prompts, the outcome card and the commit message.
public partial class SpecTodoViewModel : IFlowSpecSource
{
    // Leaf task titles (items with their own checkbox and no checkable children) that are still open.
    public IReadOnlyList<string> GetOpenItemTitles() => LeafItems(done: false);

    public IReadOnlyList<string> GetDoneItemTitles() => LeafItems(done: true);

    // A readable name for the open spec: its folder for the usual specs/<name>/tasks.md layout,
    // otherwise the file name without extension.
    public string? OpenSpecDisplayName
    {
        get
        {
            if (string.IsNullOrEmpty(_specPath))
            {
                return null;
            }

            var fileName = Path.GetFileNameWithoutExtension(_specPath);
            var folder = Path.GetFileName(Path.GetDirectoryName(_specPath));
            return fileName is "tasks" or "requirements" or "design" && !string.IsNullOrEmpty(folder) ? folder : fileName;
        }
    }

    // The open spec as a plain checklist for the flow's Spec step: headings and checkbox items in
    // document order, indented by depth. Open items are highlighted when highlightOpen is set
    // (the spec is being reworked after a failed test).
    public IReadOnlyList<SpecChecklistRow> GetChecklist(bool highlightOpen = false)
    {
        if (_document is null)
        {
            return [];
        }

        var rows = new List<SpecChecklistRow>();
        void Walk(SpecItem item, int depth)
        {
            foreach (var child in item.ChildItems)
            {
                if (child.HasOwnCheckbox || child.IsHeading || child.IsCheckbox)
                {
                    var done = child.Status == SpecItemStatus.Done;
                    var isLeafTask = child.HasOwnCheckbox && child.CheckableItems().Count() == 1;
                    rows.Add(new SpecChecklistRow(
                        child.Title,
                        child.HasOwnCheckbox,
                        done,
                        child.IsHeading && !child.HasOwnCheckbox,
                        depth,
                        highlightOpen && isLeafTask && !done));
                }

                Walk(child, child.IsHeading ? depth : depth + 1);
            }
        }

        Walk(_document.Root, 0);
        return rows;
    }

    // Opens a spec file by path (the flow's Spec step picker and New spec), asking first when the
    // open spec has unsaved edits.
    public async Task<bool> OpenSpecFileAsync(string path)
    {
        if (SamePath(path, _specPath) && _document is not null)
        {
            return true;
        }

        if (HasUnsavedChanges && !await ConfirmDiscardAsync())
        {
            return false;
        }

        SetSelectedSpecSilently(FindOrAddOption(path));
        await OpenSpecAsync(path, selectKey: null);
        return SamePath(path, _specPath);
    }

    private IReadOnlyList<string> LeafItems(bool done) =>
        _document is null
            ? []
            : _document.AllItems()
                .Where(i => i.HasOwnCheckbox && i.CheckableItems().Count() == 1 && i.Checked == done)
                .Select(i => i.Title)
                .ToList();
}
