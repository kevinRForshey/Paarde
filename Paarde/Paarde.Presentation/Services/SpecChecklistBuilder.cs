using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

// The plain read-only checklist the Spec step shows: headings and checkbox items in document order,
// indented by depth. Open leaf tasks are highlighted when highlightOpen is set (the spec is being
// reworked after a failed test); a traceability report adds each task's requirement references.
public static class SpecChecklistBuilder
{
    public static IReadOnlyList<SpecChecklistRow> Build(
        SpecDocument document,
        bool highlightOpen = false,
        TraceabilityReport? report = null,
        IReadOnlyList<AffectedTask>? changed = null)
    {
        var changedIds = (changed ?? []).ToDictionary<AffectedTask, SpecItem, IReadOnlyList<string>>(a => a.Task, a => a.ChangedIds, ReferenceEqualityComparer.Instance);
        var rows = new List<SpecChecklistRow>();
        var ids = TaskIdAssigner.Assign(document);
        void Walk(SpecItem item, int depth)
        {
            foreach (var child in item.ChildItems)
            {
                if (child.HasOwnCheckbox || child.IsHeading || child.IsCheckbox)
                {
                    var done = child.Status == SpecItemStatus.Done;
                    var isLeafTask = child.HasOwnCheckbox && child.CheckableItems().Count() == 1;
                    var references = report?.ReferencesOf(child) ?? [];
                    rows.Add(new SpecChecklistRow(
                        references.Count > 0 ? SpecBuildContext.WithoutReferences(child.Title) : child.Title,
                        child.HasOwnCheckbox,
                        done,
                        child.IsHeading && !child.HasOwnCheckbox,
                        depth,
                        highlightOpen && isLeafTask && !done)
                    {
                        References = references,
                        ChangedRequirements = changedIds.TryGetValue(child, out var changedForTask) ? changedForTask : [],
                        TaskId = isLeafTask ? ids.IdOf(child) : null,
                    });
                }

                Walk(child, child.IsHeading ? depth : depth + 1);
            }
        }

        Walk(document.Root, 0);
        return rows;
    }
}
