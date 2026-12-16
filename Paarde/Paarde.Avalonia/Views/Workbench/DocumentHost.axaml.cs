using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.Logging;
using Paarde.Avalonia.Contracts.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Avalonia.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class DocumentHost : UserControl
{
    // One live view per open tab (R6.1): hidden, not torn down, while another tab shows.
    private readonly Dictionary<WorkbenchDocument, Control> _views = [];
    private WorkbenchDocumentsViewModel? _documents;

    public DocumentHost()
    {
        InitializeComponent();
        StepView = new StepDocumentView();
        ContentPanel.Children.Add(StepView);
    }

    public StepDocumentView StepView { get; }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_documents is not null)
        {
            _documents.ToolPageOpened -= OnToolPageOpened;
            _documents.DocumentClosed -= OnDocumentClosed;
            _documents.PropertyChanged -= OnDocumentsPropertyChanged;
        }

        _documents = DataContext as WorkbenchDocumentsViewModel;
        if (_documents is null)
        {
            return;
        }

        _views[_documents.Step] = StepView;
        _documents.ToolPageOpened += OnToolPageOpened;
        _documents.DocumentClosed += OnDocumentClosed;
        _documents.PropertyChanged += OnDocumentsPropertyChanged;
        ShowSelected();
    }

    private void OnDocumentsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkbenchDocumentsViewModel.Selected))
        {
            ShowSelected();
        }
    }

    private void ShowSelected()
    {
        // T21: a file tab's view is made the first time the tab is shown.
        if (_documents?.Selected is FileDocument file && !_views.ContainsKey(file))
        {
            var view = new FileDocumentView { DataContext = file };
            _views[file] = view;
            ContentPanel.Children.Add(view);
        }

        foreach (var (document, view) in _views)
        {
            view.IsVisible = ReferenceEquals(document, _documents?.Selected);
        }
    }

    // The page's view is built the way the frame builds one (its view type from the page service,
    // resolved from DI), and hears OnNavigatedTo with every open, as a frame navigation would (R6.2).
    private void OnToolPageOpened(object? sender, ToolPageOpenedEventArgs e)
    {
        if (!_views.TryGetValue(e.Document, out var view))
        {
            var viewType = Shell!.PageViewType(e.Document.PageViewModel);
            view = (Control)(((App)App.Current!).Host.Services.GetService(viewType) ?? Activator.CreateInstance(viewType)!);
            _views[e.Document] = view;
            ContentPanel.Children.Add(view);
        }

        if (PageViewModel(view) is INavigationAware aware)
        {
            aware.OnNavigatedTo(e.Parameter!);
        }

        ShowSelected();
    }

    private void OnDocumentClosed(object? sender, WorkbenchDocument document)
    {
        if (!_views.Remove(document, out var view))
        {
            return;
        }

        ContentPanel.Children.Remove(view);
        if (PageViewModel(view) is INavigationAware aware)
        {
            aware.OnNavigatedFrom();
        }
    }

    // Closing a tab with unsaved edits asks first, with the same words leaving a step page uses. A
    // file tab asks on its own (OpenFilesViewModel.CloseAsync), since its DataContext is no page.
    private async void OnCloseTabClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is not Control { DataContext: WorkbenchDocument document } || _documents is null)
            {
                return;
            }

            if (_views.TryGetValue(document, out var view)
                && PageViewModel(view) is IConfirmNavigationAway { HasUnsavedChanges: true }
                && Shell is not null
                && !await Shell.ConfirmCloseUnsavedAsync())
            {
                return;
            }

            _documents.CloseCommand.Execute(document);
        }
        // Boundary: async void click handler; a failed dialog leaves the tab open.
        catch (Exception ex)
        {
            App.GetService<ILogger<DocumentHost>>().LogError(ex, "Failed to close a tab.");
        }
    }

    // The shell's model, set by ShellView: tab views and the unsaved-edits prompt come through it.
    public ShellViewModel? Shell { get; set; }

    // R3.1: where Esc in a tool window sends the keyboard.
    public void FocusSelectedTab()
    {
        if (TabsList.ContainerFromItem(TabsList.SelectedItem!) is { } tab)
        {
            tab.Focus(NavigationMethod.Tab);
        }
    }

    private static object? PageViewModel(Control view) =>
        view.GetType().GetProperty("ViewModel")?.GetValue(view) ?? view.DataContext;
}
