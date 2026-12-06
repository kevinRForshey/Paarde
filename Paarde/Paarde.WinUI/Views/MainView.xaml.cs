using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// The guided flow's Project step - port of Paarde.Avalonia's MainView.
public sealed partial class MainView : Page
{
    public MainViewModel ViewModel
    {
        get;
    }

    public MainView()
    {
        ViewModel = App.GetService<MainViewModel>();
        InitializeComponent();
    }

    // A recent project's button (x:Bind in an item template can't reach the page's command).
    private void OnRecentProjectClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path })
        {
            ViewModel.OpenRecentProjectCommand.Execute(path);
        }
    }
}
