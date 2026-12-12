using System.ComponentModel;
using System.Text;
using Avalonia.Controls;
using Avalonia.LogicalTree;

using Paarde.Presentation.Helpers;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

public partial class SettingsView : UserControl
{
    // specs/ease-of-use R7.3: each section's searchable text (its Tag, header, labels, check box and
    // button text, watermarks), collected once when the page first loads.
    private readonly List<(Control Section, bool IsAdvanced, string Keywords)> _sections = [];
    private bool? _advancedBeforeSearch;

    public SettingsViewModel ViewModel
    {
        get;
    }

    public SettingsView()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        DataContext = ViewModel;
        InitializeComponent();
        Loaded += (_, _) => CollectSections();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        DetachedFromLogicalTree += (_, _) => ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        AttachedToLogicalTree += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.SearchText))
        {
            ApplySearch();
        }
    }

    private void CollectSections()
    {
        if (_sections.Count > 0)
        {
            return;
        }

        var advanced = this.FindControl<Expander>("Advanced")!;
        foreach (var section in this.GetLogicalDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("settings-section")))
        {
            var isAdvanced = section.GetLogicalAncestors().Contains(advanced);
            _sections.Add((section, isAdvanced, Keywords(section)));
        }

        ApplySearch();
    }

    private static string Keywords(Control section)
    {
        var text = new StringBuilder(section.Tag as string ?? string.Empty);
        foreach (var control in section.GetLogicalDescendants())
        {
            var piece = control switch
            {
                TextBlock block => block.Text,
                TextBox box => box.Watermark,
                ContentControl { Content: string content } => content,
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(piece))
            {
                text.Append(" · ").Append(piece);
            }
        }

        return text.ToString();
    }

    private void ApplySearch()
    {
        if (_sections.Count == 0)
        {
            return;
        }

        var query = ViewModel.SearchText;
        var searching = !string.IsNullOrWhiteSpace(query);
        var anyAdvanced = false;
        var any = false;
        foreach (var (section, isAdvanced, keywords) in _sections)
        {
            var match = SettingsSearch.Matches(keywords, query);
            section.IsVisible = match;
            any |= match;
            anyAdvanced |= match && isAdvanced;
        }

        // While searching, Advanced opens by itself when it holds a match, and goes back to how the
        // user left it once the search is cleared.
        var advanced = this.FindControl<Expander>("Advanced")!;
        if (searching)
        {
            _advancedBeforeSearch ??= advanced.IsExpanded;
            advanced.IsExpanded = anyAdvanced;
        }
        else if (_advancedBeforeSearch is { } before)
        {
            advanced.IsExpanded = before;
            _advancedBeforeSearch = null;
        }

        advanced.IsVisible = !searching || anyAdvanced;
        this.FindControl<TextBlock>("NoMatch")!.IsVisible = searching && !any;
    }
}
