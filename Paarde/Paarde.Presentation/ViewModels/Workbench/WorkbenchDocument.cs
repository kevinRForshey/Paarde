using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Icons;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/tool-window-shell R6: one centre tab.
public abstract partial class WorkbenchDocument : ObservableObject
{
    public abstract string Id { get; }

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string glyph = string.Empty;

    [ObservableProperty]
    private bool isDirty;

    public virtual bool CanClose => true;
}

// The current step's page (the existing navigation frame). Always the first tab and never closes
// (R6.1), so the wizard is one click away from any tab.
public sealed class StepDocument : WorkbenchDocument
{
    public const string StepId = "step";

    private readonly IFlowCoordinator _coordinator;

    public StepDocument(IFlowCoordinator coordinator)
    {
        _coordinator = coordinator;
        coordinator.StateChanged += (_, _) => Refresh();
        coordinator.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    public override string Id => StepId;

    public override bool CanClose => false;

    private void Refresh()
    {
        var step = _coordinator.ActivePage?.FlowStep ?? _coordinator.CurrentStep;
        Title = _coordinator.CurrentStep == FlowStep.Done ? "Finished" : FlowNames.Step(step);
        Glyph = GlyphFor(step);
    }

    public static string GlyphFor(FlowStep step) => step switch
    {
        FlowStep.Folder => NavIcons.Folder,
        FlowStep.Spec => NavIcons.Specs,
        FlowStep.Implement => NavIcons.Build,
        FlowStep.Test => NavIcons.Test,
        FlowStep.Git => NavIcons.Git,
        _ => NavIcons.Flow,
    };
}

// specs/code-mode T8 (R4.5): Code mode's start page, shown in the centre when no other tab is
// open. It isn't in Documents and can't be closed.
public sealed class CodeStartDocument : WorkbenchDocument
{
    public const string StartId = "code-start";

    public CodeStartDocument()
    {
        Title = "Start";
        Glyph = NavIcons.Home;
    }

    public override string Id => StartId;

    public override bool CanClose => false;
}

// A tools page (Settings, History, Terminal, …) opened as a tab instead of navigated to (R6.2).
public sealed class ToolPageDocument : WorkbenchDocument
{
    public ToolPageDocument(Type pageViewModel, string title, string glyph)
    {
        PageViewModel = pageViewModel;
        Title = title;
        Glyph = glyph;
    }

    public Type PageViewModel { get; }

    public override string Id => PageViewModel.FullName!;
}

// specs/tool-window-shell T21 (R6.3): an open file as a centre tab. The tab's editor state
// (content, unsaved edits, proposed change, diagnostics) is the OpenFileTabViewModel's; the dot for
// unsaved edits follows it.
public sealed partial class FileDocument : WorkbenchDocument
{
    public FileDocument(OpenFileTabViewModel tab, string? projectFolder)
    {
        Tab = tab;
        Title = tab.FileName;
        Glyph = NavIcons.Specs;
        IsDirty = tab.IsDirty;
        IsPinned = tab.IsPinned;
        IsInSplit = tab.TabGroup == 1;
        PathSegments = SegmentsFor(tab.FilePath, projectFolder);
        tab.PropertyChanged += OnTabPropertyChanged;
    }

    public OpenFileTabViewModel Tab { get; }

    public override string Id => "file:" + Tab.FilePath;

    // T21 follow-up: pinned tabs sit first in their group; a split tab is in the right-hand group.
    // Both mirror the tab (OpenFilesViewModel moves it between PrimaryGroupTabs/SecondaryGroupTabs),
    // and WorkbenchDocumentsViewModel moves this document to match.
    [ObservableProperty]
    private bool isPinned;

    [ObservableProperty]
    private bool isInSplit;

    // R6.4: where the file is, for the breadcrumb under the tabs: the project, its folders, the file.
    public IReadOnlyList<string> PathSegments { get; }

    public string Breadcrumb => string.Join(" › ", PathSegments);

    // The tab outlives this document only in tests, but a closed document shouldn't keep listening.
    public void Detach() => Tab.PropertyChanged -= OnTabPropertyChanged;

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(OpenFileTabViewModel.IsDirty):
                IsDirty = Tab.IsDirty;
                break;
            case nameof(OpenFileTabViewModel.IsPinned):
                IsPinned = Tab.IsPinned;
                break;
            case nameof(OpenFileTabViewModel.TabGroup):
                IsInSplit = Tab.TabGroup == 1;
                break;
        }
    }

    // A file outside the project is shown by its folder and name.
    public static IReadOnlyList<string> SegmentsFor(string filePath, string? projectFolder)
    {
        if (!string.IsNullOrWhiteSpace(projectFolder))
        {
            var relative = Path.GetRelativePath(projectFolder, filePath);
            if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative))
            {
                var project = Path.GetFileName(Path.TrimEndingDirectorySeparator(projectFolder));
                return [project, .. relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)];
            }
        }

        var folder = Path.GetFileName(Path.GetDirectoryName(filePath));
        return string.IsNullOrEmpty(folder) ? [Path.GetFileName(filePath)] : [folder, Path.GetFileName(filePath)];
    }
}
