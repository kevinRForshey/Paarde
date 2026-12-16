using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Core.Models;
using Paarde.Presentation.ViewModels;

namespace Paarde.WinUI.Views;

// Epic 35 R5: the flow's Test step - port of Paarde.Avalonia's TestView.
public sealed partial class TestView : Page
{
    public TestViewModel ViewModel
    {
        get;
    }

    public TestView()
    {
        ViewModel = App.GetService<TestViewModel>();
        InitializeComponent();
    }

    // A detected toolchain's "Use … commands" button (x:Bind in an item template can't reach the page's command).
    private void OnUseSuggestionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SuggestedChecks suggestion })
        {
            ViewModel.UseSuggestionCommand.Execute(suggestion);
        }
    }
}
