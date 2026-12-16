using System.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels.Workbench;

using Windows.ApplicationModel.DataTransfer;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class MainToolbar : UserControl
{
    // Step titles currently realized, so a density change can show or hide them (R1.6). x:Bind in
    // the step template can't reach the toolbar's ShowStepTitles.
    private readonly List<FrameworkElement> _stepTitles = [];

    public MainToolbar()
    {
        ViewModel = App.GetService<MainToolbarViewModel>();
        InitializeComponent();
        SizeChanged += (_, e) => ViewModel.UpdateWidth(e.NewSize.Width);
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    public MainToolbarViewModel ViewModel { get; }

    // The band's buttons and stepper; MainWindow keeps these out of the title bar's drag region.
    public IEnumerable<FrameworkElement> InteractiveRegions => [ToolbarStart, ToolbarCentre, ToolbarEnd];

    // Room for the system's minimize/maximize/close buttons over the band's right end (R1.1).
    public double CaptionInset
    {
        set => ToolbarGrid.Margin = new Thickness(8, 0, 8 + value, 0);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainToolbarViewModel.ShowStepTitles))
        {
            foreach (var titles in _stepTitles)
            {
                ApplyStepTitles(titles);
            }
        }
    }

    private void OnStepTitlesLoaded(object sender, RoutedEventArgs e)
    {
        var titles = (FrameworkElement)sender;
        _stepTitles.Add(titles);
        ApplyStepTitles(titles);
    }

    private void OnStepTitlesUnloaded(object sender, RoutedEventArgs e) => _stepTitles.Remove((FrameworkElement)sender);

    private void ApplyStepTitles(FrameworkElement titles) =>
        titles.Visibility = ViewModel.ShowStepTitles ? Visibility.Visible : Visibility.Collapsed;

    // R1.3.3: the branch opens the Changes (Git) tool window.
    private void OnBranchClick(object sender, RoutedEventArgs e) =>
        App.GetService<WorkbenchLayoutViewModel>().Open(ToolWindowCatalog.Git);

    // R1.3.2: recent projects, Open folder… and the project's path (copyable), built when the menu
    // opens so the list is current.
    private void OnProjectMenuOpening(object? sender, object e)
    {
        var vm = ViewModel;
        vm.RefreshRecentProjectsCommand.Execute(null);
        ProjectMenu.Items.Clear();
        foreach (var path in vm.RecentProjects)
        {
            var item = new MenuFlyoutItem
            {
                Text = MainToolbarViewModel.FolderName(path),
                Command = vm.OpenRecentProjectCommand,
                CommandParameter = path,
            };
            ToolTipService.SetToolTip(item, path);
            ProjectMenu.Items.Add(item);
        }

        if (ProjectMenu.Items.Count > 0)
        {
            ProjectMenu.Items.Add(new MenuFlyoutSeparator());
        }

        ProjectMenu.Items.Add(new MenuFlyoutItem { Text = "Open folder…", Command = vm.OpenFolderCommand });
        if (vm.HasProject)
        {
            var copy = new MenuFlyoutItem { Text = $"Copy path: {vm.ProjectPath}" };
            copy.Click += OnCopyPathClick;
            ProjectMenu.Items.Add(new MenuFlyoutSeparator());
            ProjectMenu.Items.Add(copy);
        }
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(ViewModel.ProjectPath);
            Clipboard.SetContent(package);
        }
        // Boundary: click handler; a failed copy leaves the clipboard as it was.
        catch (Exception ex)
        {
            App.GetService<ILogger<MainToolbar>>().LogError(ex, "Failed to copy the project path.");
        }
    }
}
