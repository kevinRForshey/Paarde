using System.Collections.Specialized;
using System.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Icons;
using Paarde.Presentation.ViewModels.Workbench;
using Paarde.WinUI.Helpers;
using Paarde.WinUI.ViewModels;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class DocumentHost : UserControl
{
    // One live view per open tab (R6.1): hidden, not torn down, while another tab shows.
    private readonly Dictionary<WorkbenchDocument, FrameworkElement> _views = [];

    // One strip tab per open document, kept across rebuilds of the strips.
    private readonly Dictionary<WorkbenchDocument, TabViewItem> _tabs = [];

    private WorkbenchDocumentsViewModel? _documents;
    private bool _syncing;

    public DocumentHost()
    {
        InitializeComponent();
        StepView = new StepDocumentView();
        ContentPanel.Children.Add(StepView);
    }

    public StepDocumentView StepView
    {
        get;
    }

    // The shell's model, set by ShellView: tab views and the unsaved-edits prompt come through it.
    public ShellViewModel? Shell
    {
        get; set;
    }

    public WorkbenchDocumentsViewModel? Documents
    {
        get => _documents;
        set
        {
            if (_documents is not null)
            {
                _documents.ToolPageOpened -= OnToolPageOpened;
                _documents.DocumentClosed -= OnDocumentClosed;
                _documents.PropertyChanged -= OnDocumentsPropertyChanged;
                _documents.Documents.CollectionChanged -= OnDocumentsCollectionChanged;
                _documents.SplitDocuments.CollectionChanged -= OnDocumentsCollectionChanged;
            }

            _documents = value;
            if (_documents is null)
            {
                return;
            }

            _views[_documents.Step] = StepView;
            _documents.ToolPageOpened += OnToolPageOpened;
            _documents.DocumentClosed += OnDocumentClosed;
            _documents.PropertyChanged += OnDocumentsPropertyChanged;
            _documents.Documents.CollectionChanged += OnDocumentsCollectionChanged;
            _documents.SplitDocuments.CollectionChanged += OnDocumentsCollectionChanged;
            SyncTabs();
            ShowSplit();
            ShowSelected();
        }
    }

    // R3.1: where Esc in a tool window sends the keyboard.
    public void FocusSelectedTab()
    {
        if (TabsStrip.SelectedItem is TabViewItem tab)
        {
            tab.Focus(FocusState.Keyboard);
        }
    }

    private void OnDocumentsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WorkbenchDocumentsViewModel.Selected):
            case nameof(WorkbenchDocumentsViewModel.SplitSelected):
                SelectTabs();
                ShowSelected();
                break;
            case nameof(WorkbenchDocumentsViewModel.HasSplit):
                ShowSplit();
                ShowSelected();
                break;
        }
    }

    private void OnDocumentsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SyncTabs();
        ShowSelected();
    }

    // Both strips at once: a tab moving between the groups must leave one before joining the other.
    private void SyncTabs()
    {
        if (_documents is null)
        {
            return;
        }

        _syncing = true;
        try
        {
            TabsStrip.TabItems.Clear();
            SplitTabsStrip.TabItems.Clear();

            var open = _documents.Documents.Concat(_documents.SplitDocuments).ToHashSet();
            foreach (var gone in _tabs.Keys.Where(d => !open.Contains(d)).ToList())
            {
                gone.PropertyChanged -= OnDocumentPropertyChanged;
                _tabs.Remove(gone);
            }

            foreach (var document in _documents.Documents)
            {
                TabsStrip.TabItems.Add(TabFor(document));
            }

            foreach (var document in _documents.SplitDocuments)
            {
                SplitTabsStrip.TabItems.Add(TabFor(document));
            }
        }
        finally
        {
            _syncing = false;
        }

        SelectTabs();
    }

    private void SelectTabs()
    {
        if (_documents is null)
        {
            return;
        }

        _syncing = true;
        try
        {
            TabsStrip.SelectedItem = _documents.Selected is { } selected && _tabs.TryGetValue(selected, out var tab) ? tab : null;
            SplitTabsStrip.SelectedItem = _documents.SplitSelected is { } split && _tabs.TryGetValue(split, out var splitTab) ? splitTab : null;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnStripSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _documents is null || sender is not TabView { SelectedItem: TabViewItem { Tag: WorkbenchDocument document } } strip)
        {
            return;
        }

        if (ReferenceEquals(strip, SplitTabsStrip))
        {
            _documents.SplitSelected = document;
        }
        else
        {
            _documents.Selected = document;
        }
    }

    private TabViewItem TabFor(WorkbenchDocument document)
    {
        if (_tabs.TryGetValue(document, out var tab))
        {
            return tab;
        }

        tab = new TabViewItem { Tag = document, IsClosable = false };
        if (document is FileDocument file)
        {
            var menu = new MenuFlyout();
            menu.Opening += (_, _) => FillFileTabMenu(menu, file);
            tab.ContextFlyout = menu;
        }

        _tabs[document] = tab;
        UpdateTab(tab, document);
        document.PropertyChanged += OnDocumentPropertyChanged;
        return tab;
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is WorkbenchDocument document && _tabs.TryGetValue(document, out var tab))
        {
            if (DispatcherQueue.HasThreadAccess)
            {
                UpdateTab(tab, document);
            }
            else
            {
                DispatcherQueue.TryEnqueue(() => UpdateTab(tab, document));
            }
        }
    }

    // The header is built in code rather than bound, so no classic {Binding} to a .NET object is
    // needed (CsWinRT): glyph, title, the unsaved dot, then the pin (a pinned file) or close button.
    private void UpdateTab(TabViewItem tab, WorkbenchDocument document)
    {
        AutomationProperties.SetName(tab, document.Title);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.Add(new FontIcon { Style = (Style)Application.Current.Resources["SmallGlyphIconStyle"], Glyph = document.Glyph });
        header.Children.Add(new TextBlock { Text = document.Title, VerticalAlignment = VerticalAlignment.Center });
        if (document.IsDirty)
        {
            var dot = new TextBlock { Text = "●", FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(dot, "Unsaved changes");
            header.Children.Add(dot);
        }

        if (document is FileDocument { IsPinned: true } pinned)
        {
            var unpin = TabButton(NavIcons.Pin, "Unpin", $"Unpin {document.Title}");
            unpin.Command = pinned.Tab.TogglePinCommand;
            header.Children.Add(unpin);
        }
        else if (document.CanClose)
        {
            var close = TabButton(NavIcons.Close, "Close", $"Close {document.Title}");
            close.Click += (_, _) => CloseTab(document);
            header.Children.Add(close);
        }

        tab.Header = header;
    }

    private static Button TabButton(string glyph, string toolTip, string name)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["ChromeButtonStyle"],
            Width = 20,
            Height = 20,
            Padding = new Thickness(0),
            Content = new FontIcon { Style = (Style)Application.Current.Resources["SmallGlyphIconStyle"], Glyph = glyph },
        };
        ToolTipService.SetToolTip(button, toolTip);
        AutomationProperties.SetName(button, name);
        return button;
    }

    // A file's tab menu pins, splits, moves back and closes it (T21 follow-up).
    private void FillFileTabMenu(MenuFlyout menu, FileDocument file)
    {
        menu.Items.Clear();
        menu.Items.Add(new MenuFlyoutItem { Text = file.Tab.PinMenuItemLabel, Command = file.Tab.TogglePinCommand });
        menu.Items.Add(file.IsInSplit
            ? new MenuFlyoutItem { Text = "Move to left group", Command = file.Tab.RequestMoveLeftCommand }
            : new MenuFlyoutItem { Text = "Split right", Command = file.Tab.RequestSplitRightCommand });
        menu.Items.Add(new MenuFlyoutSeparator());
        var close = new MenuFlyoutItem { Text = "Close" };
        close.Click += (_, _) => CloseTab(file);
        menu.Items.Add(close);
    }

    private void ShowSelected()
    {
        if (_documents is null)
        {
            return;
        }

        // T21: a file tab's view is made the first time the tab is shown, in either group.
        foreach (var shown in new[] { _documents.Selected, _documents.SplitSelected })
        {
            if (shown is FileDocument file && !_views.ContainsKey(file))
            {
                _views[file] = new FileDocumentView(file);
            }
        }

        // A view moves with its tab between the groups' panels (T21 follow-up: split right).
        foreach (var (document, view) in _views)
        {
            var inSplit = _documents.SplitDocuments.Contains(document);
            var panel = inSplit ? SplitContentPanel : ContentPanel;
            var other = inSplit ? ContentPanel : SplitContentPanel;
            // Checked through the panels' Children, not view.Parent: comparing the projected
            // Parent with the panel by reference failed, and adding a view that already had a
            // parent threw 0x800F1000 at startup.
            if (!panel.Children.Contains(view))
            {
                other.Children.Remove(view);
                panel.Children.Add(view);
            }

            view.Visibility = ReferenceEquals(document, inSplit ? _documents.SplitSelected : _documents.Selected)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    // The right group takes half the centre while it has a tab, and none otherwise.
    private void ShowSplit()
    {
        var hasSplit = _documents?.HasSplit == true;
        GroupsGrid.ColumnDefinitions[2].Width = hasSplit ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        GroupsSplitter.Visibility = hasSplit ? Visibility.Visible : Visibility.Collapsed;
        SplitGroup.Visibility = hasSplit ? Visibility.Visible : Visibility.Collapsed;
    }

    // R6.2: the page's view is the one the frame would show for it, and hears OnNavigatedTo with
    // every open, as a frame navigation would. WinUI's views aren't in DI (only the shell is).
    private void OnToolPageOpened(object? sender, ToolPageOpenedEventArgs e)
    {
        if (!_views.TryGetValue(e.Document, out var view))
        {
            var viewType = Shell!.PageViewType(e.Document.PageViewModel);
            view = (FrameworkElement)Activator.CreateInstance(viewType)!;
            _views[e.Document] = view;
            ContentPanel.Children.Add(view);
        }

        if (view.GetPageViewModel() is INavigationAware aware)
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
        SplitContentPanel.Children.Remove(view);
        if (view.GetPageViewModel() is INavigationAware aware)
        {
            aware.OnNavigatedFrom();
        }
    }

    // Closing a tab with unsaved edits asks first, with the words leaving a step page uses. A file
    // tab asks on its own (OpenFilesViewModel.CloseAsync), since its view is no page.
    private async void CloseTab(WorkbenchDocument document)
    {
        try
        {
            if (_documents is null)
            {
                return;
            }

            if (_views.TryGetValue(document, out var view)
                && view.GetPageViewModel() is IConfirmNavigationAway { HasUnsavedChanges: true }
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
}
