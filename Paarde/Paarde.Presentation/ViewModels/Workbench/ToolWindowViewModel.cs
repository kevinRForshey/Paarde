using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R2.4/R2.5: one strip icon and the window it opens. IsOpen is set by
// WorkbenchLayoutViewModel only, which keeps one window open per side (R2.3).
public sealed partial class ToolWindowViewModel : ObservableObject
{
    private readonly Func<Type, object> _resolve;
    private object? _content;

    public ToolWindowViewModel(ToolWindowDescriptor descriptor, Func<Type, object> resolve, Action<string> toggle)
    {
        Descriptor = descriptor;
        _resolve = resolve;
        ToggleCommand = new RelayCommand(() => toggle(descriptor.Id));
    }

    public ToolWindowDescriptor Descriptor { get; }

    public string Id => Descriptor.Id;

    public string Title => Descriptor.Title;

    public string Glyph => Descriptor.Glyph;

    public IRelayCommand ToggleCommand { get; }

    [ObservableProperty]
    private bool isOpen;

    // "2", "•" or null: a count or a dot on the strip icon (R2.5).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    private string? badgeText;

    // What the badge means, in words, for the tooltip and screen readers ("2 errors").
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolTip), nameof(AccessibleName))]
    private string? badgeDescription;

    public bool HasBadge => !string.IsNullOrEmpty(BadgeText);

    // "Problems (Alt+9) · 2 errors"
    public string ToolTip
    {
        get
        {
            var text = Descriptor.Shortcut is { } s ? $"{Title} ({s})" : Title;
            return string.IsNullOrEmpty(BadgeDescription) ? text : $"{text} · {BadgeDescription}";
        }
    }

    public string AccessibleName => string.IsNullOrEmpty(BadgeDescription) ? Title : $"{Title}, {BadgeDescription}";

    // Resolved on first use, so a window that's never opened never builds its view model.
    public object Content => _content ??= _resolve(Descriptor.ContentViewModel);
}
