using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Readiness;

namespace Paarde.Presentation.ViewModels.Readiness;

// One row of the Ready to go card (specs/ease-of-use R1.1, R1.2): glyph, title, one status line,
// and at most one action when the row isn't ✓.
public sealed partial class ReadinessRowViewModel(ReadinessCheckKind kind, string title) : ObservableObject
{
    public ReadinessCheckKind Kind { get; } = kind;

    public string Title { get; } = title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Glyph), nameof(IsChecking), nameof(IsVisible), nameof(IsOk), nameof(IsWarning), nameof(IsFailed), nameof(AccessibleName))]
    private ReadinessState state = ReadinessState.Checking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string status = "Checking…";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail))]
    private string? detail;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction))]
    private string? actionLabel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCommand))]
    private ICommand? actionCommand;

    // A link the view opens (How to install), shown beside the action.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLink))]
    private string? linkUrl;

    [ObservableProperty]
    private string? linkLabel;

    // Text the view copies to the clipboard (Copy login command).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCopyText))]
    private string? copyText;

    public string Glyph => State switch
    {
        ReadinessState.Ok => "✓",
        ReadinessState.Warning => "⚠",
        ReadinessState.Failed => "✕",
        _ => "…",
    };

    public bool IsChecking => State == ReadinessState.Checking;

    public bool IsOk => State == ReadinessState.Ok;

    public bool IsWarning => State == ReadinessState.Warning;

    public bool IsFailed => State == ReadinessState.Failed;

    public bool IsVisible => State != ReadinessState.NotApplicable;

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    public bool HasAction => ActionLabel is not null;

    public bool HasCommand => ActionCommand is not null;

    public bool HasLink => LinkUrl is not null;

    public bool HasCopyText => CopyText is not null;

    public string AccessibleName => $"{Title}: {Status}";

    public void Show(ReadinessResult result)
    {
        State = result.State;
        Status = result.Status;
        Detail = result.Detail;
    }

    public void ClearActions()
    {
        ActionLabel = null;
        ActionCommand = null;
        LinkUrl = null;
        LinkLabel = null;
        CopyText = null;
    }
}
