using Avalonia.Controls;

using Paarde.Avalonia.Contracts.Services;
using Paarde.Avalonia.Views;

using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Services;

public class PageService : IPageService
{
    private readonly Dictionary<string, Type> _pages = new();

    public PageService()
    {
        Configure<PromptViewModel, PromptView>();
        Configure<HistoryViewModel, HistoryView>();
        Configure<ExplorerViewModel, ExplorerView>();
        Configure<TerminalViewModel, TerminalView>();
        Configure<SpecTodoViewModel, SpecTodoView>();
        Configure<SettingsViewModel, SettingsView>();

        // The flow's Project (Home) page and the standalone Review page.
        Configure<MainViewModel, MainView>();
        Configure<TutorialViewModel, ReviewView>();
        Configure<TestViewModel, TestView>();
        Configure<SpecStepViewModel, SpecStepView>();
        Configure<BuildStepViewModel, BuildStepView>();
        Configure<GitViewModel, GitView>();
    }

    public Type GetPageType(string key)
    {
        Type? pageType;
        lock (_pages)
        {
            if (!_pages.TryGetValue(key, out pageType))
            {
                throw new ArgumentException($"Page not found: {key}. Did you forget to call PageService.Configure?");
            }
        }

        return pageType;
    }

    private void Configure<VM, V>()
        where VM : ObservableObject
        where V : UserControl
    {
        lock (_pages)
        {
            var key = typeof(VM).FullName!;
            if (_pages.ContainsKey(key))
            {
                throw new ArgumentException($"The key {key} is already configured in PageService");
            }

            var type = typeof(V);
            if (_pages.ContainsValue(type))
            {
                throw new ArgumentException($"This type is already configured with key {_pages.First(p => p.Value == type).Key}");
            }

            _pages.Add(key, type);
        }
    }
}
