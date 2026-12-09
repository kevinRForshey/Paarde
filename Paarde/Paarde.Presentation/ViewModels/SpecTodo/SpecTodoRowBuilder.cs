using Paarde.Core.SpecTodo;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.SpecTodo;

// What the checklist shows: the view mode, the status filter (R3.5) and the search text (R3.6).
internal readonly record struct SpecTodoRowQuery(SpecTodoViewMode Mode, SpecTodoFilter Filter, string SearchText)
{
    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);
}

// Builds the ToDo page's rows from a parsed spec (R3). Specs are small, so the page rebuilds every
// row after each edit instead of diffing. Hierarchy keeps an item when it or any descendant
// matches; By kind groups matching items under one header per kind, each row showing its path.
internal sealed class SpecTodoRowBuilder
{
    private readonly Action<SpecTodoItemViewModel> _toggle;
    private readonly Action<SpecTodoItemViewModel, bool> _expandedChanged;

    public SpecTodoRowBuilder(Action<SpecTodoItemViewModel> toggle, Action<SpecTodoItemViewModel, bool> expandedChanged)
    {
        _toggle = toggle;
        _expandedChanged = expandedChanged;
    }

    // collapsed: keys of rows the user collapsed. While searching every row with children is
    // expanded (R3.6) without touching that remembered state.
    public List<SpecTodoItemViewModel> Build(SpecDocument document, SpecTodoRowQuery query, IReadOnlySet<string> collapsed) =>
        query.Mode == SpecTodoViewMode.ByKind
            ? BuildByKind(document, query, collapsed)
            : BuildHierarchy(document, query, collapsed);

    // Filter and search apply to the item itself; the builders keep the ancestors of matches.
    public static bool Matches(SpecItem item, SpecTodoRowQuery query)
    {
        var status = item.Status;
        var filterMatch = query.Filter switch
        {
            SpecTodoFilter.Open => status is SpecItemStatus.Open or SpecItemStatus.Partial,
            SpecTodoFilter.Done => status == SpecItemStatus.Done,
            _ => true,
        };
        if (!filterMatch)
        {
            return false;
        }

        var search = query.SearchText.Trim();
        return search.Length == 0
            || item.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
            || item.Kind.DisplayName().Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    // Line numbers come from the last parse, so they go stale once lines are added or removed.
    public static bool CanLocate(SpecItem item, SpecDocument document) =>
        item.SourceLine >= 0 && !document.StructureModified;

    private List<SpecTodoItemViewModel> BuildHierarchy(SpecDocument document, SpecTodoRowQuery query, IReadOnlySet<string> collapsed)
    {
        var rows = new List<SpecTodoItemViewModel>();
        foreach (var item in document.Root.ChildItems)
        {
            if (BuildRow(item, document, query, collapsed) is { } row)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    private SpecTodoItemViewModel? BuildRow(SpecItem item, SpecDocument document, SpecTodoRowQuery query, IReadOnlySet<string> collapsed)
    {
        var children = new List<SpecTodoItemViewModel>();
        foreach (var child in item.ChildItems)
        {
            if (BuildRow(child, document, query, collapsed) is { } row)
            {
                children.Add(row);
            }
        }

        if (!Matches(item, query) && children.Count == 0)
        {
            return null;
        }

        var result = SpecTodoItemViewModel.ForItem(item, showPath: false, _toggle, _expandedChanged);
        result.CanLocate = CanLocate(item, document);
        foreach (var child in children)
        {
            result.Children.Add(child);
        }

        result.SetExpandedSilently(children.Count > 0 && (query.IsSearching || !collapsed.Contains(result.Key)));
        return result;
    }

    private List<SpecTodoItemViewModel> BuildByKind(SpecDocument document, SpecTodoRowQuery query, IReadOnlySet<string> collapsed)
    {
        var rows = new List<SpecTodoItemViewModel>();
        var items = document.AllItems().ToList();
        foreach (var kind in Enum.GetValues<SpecItemKind>())
        {
            var matches = items.Where(i => i.Kind == kind && Matches(i, query)).ToList();
            if (matches.Count == 0)
            {
                continue;
            }

            var group = SpecTodoItemViewModel.ForGroup(
                kind,
                done: matches.Count(i => i.Status == SpecItemStatus.Done),
                total: matches.Count(i => i.Status != SpecItemStatus.None),
                _expandedChanged);
            foreach (var item in matches)
            {
                var row = SpecTodoItemViewModel.ForItem(item, showPath: true, _toggle, _expandedChanged);
                row.CanLocate = CanLocate(item, document);
                group.Children.Add(row);
            }

            group.SetExpandedSilently(query.IsSearching || !collapsed.Contains(group.Key));
            rows.Add(group);
        }

        return rows;
    }
}
