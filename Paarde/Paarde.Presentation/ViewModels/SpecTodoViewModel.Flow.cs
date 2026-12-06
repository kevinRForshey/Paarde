using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels;

// Epic 35: read-only views of the open spec that the guided flow's Implement / Test / Git steps
// use to build prompts, the outcome card and the commit message.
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

    private IReadOnlyList<string> LeafItems(bool done) =>
        _document is null
            ? []
            : _document.AllItems()
                .Where(i => i.HasOwnCheckbox && i.CheckableItems().Count() == 1 && i.Checked == done)
                .Select(i => i.Title)
                .ToList();
}
