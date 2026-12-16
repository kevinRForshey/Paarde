using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.Logging;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class MainToolbar : UserControl
{
    // Windows draws its minimize/maximize/close buttons (three 46 px buttons) over the top-right
    // corner of an extended client area; macOS puts its traffic lights at the top left (R1.1).
    private const double WindowsCaptionInset = 138;
    private const double MacTrafficLightInset = 78;

    public MainToolbar()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ViewModel?.UpdateWidth(e.NewSize.Width);
    }

    private MainToolbarViewModel? ViewModel => DataContext as MainToolbarViewModel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }

        // Only an extended client area puts caption buttons over the toolbar. Where the system
        // keeps its own title bar (MainWindow's Linux fallback, design §11) there's nothing to avoid.
        void ApplyInsets()
        {
            var extended = window.IsExtendedIntoWindowDecorations;
            ToolbarGrid.Margin = new Thickness(
                8 + (extended && OperatingSystem.IsMacOS() ? MacTrafficLightInset : 0),
                0,
                8 + (extended && OperatingSystem.IsWindows() ? WindowsCaptionInset : 0),
                0);
        }

        ApplyInsets();
        window.PropertyChanged += (_, args) =>
        {
            if (args.Property == Window.IsExtendedIntoWindowDecorationsProperty)
            {
                ApplyInsets();
            }
        };
    }

    // R1.1: the band's empty parts move the window; a double-click maximizes or restores it.
    // Buttons handle their own presses, so this only sees presses on the background.
    private void OnBandPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            window.BeginMoveDrag(e);
        }

        e.Handled = true;
    }

    // R1.3.3: the branch opens the Changes (Git) tool window.
    private void OnBranchClick(object? sender, RoutedEventArgs e) =>
        App.GetService<WorkbenchLayoutViewModel>().Open(ToolWindowCatalog.Git);

    // R1.3.2: recent projects, Open folder… and the project's path (copyable), built when the menu
    // opens so the list is current.
    private void OnProjectMenuOpening(object? sender, EventArgs e)
    {
        if (sender is not MenuFlyout menu || ViewModel is not { } vm)
        {
            return;
        }

        vm.RefreshRecentProjectsCommand.Execute(null);
        var items = new List<object>();
        foreach (var path in vm.RecentProjects)
        {
            items.Add(new MenuItem
            {
                Header = MainToolbarViewModel.FolderName(path),
                Command = vm.OpenRecentProjectCommand,
                CommandParameter = path,
                [ToolTip.TipProperty] = path,
            });
        }

        if (items.Count > 0)
        {
            items.Add(new Separator());
        }

        items.Add(new MenuItem { Header = "Open folder…", Command = vm.OpenFolderCommand });
        if (vm.HasProject)
        {
            var copy = new MenuItem { Header = $"Copy path: {vm.ProjectPath}" };
            copy.Click += OnCopyPathClick;
            items.Add(new Separator());
            items.Add(copy);
        }

        menu.ItemsSource = items;
    }

    private async void OnCopyPathClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard && DataContext is MainToolbarViewModel vm)
            {
                await clipboard.SetTextAsync(vm.ProjectPath);
            }
        }
        // Boundary: async void click handler; a failed copy leaves the clipboard as it was.
        catch (Exception ex)
        {
            App.GetService<ILogger<MainToolbar>>().LogError(ex, "Failed to copy the project path.");
        }
    }
}
