using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests;

// AddPaardePresentation plus the few services each host (Avalonia, WinUI) supplies must resolve
// every registration - a missing or mistyped one only shows up at startup otherwise.
public class ServiceCollectionExtensionsTests : IDisposable
{
    private readonly string _appData = Path.Combine(Path.GetTempPath(), "paarde-di-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_appData))
        {
            Directory.Delete(_appData, recursive: true);
        }
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<LocalSettingsOptions>(o => o.ApplicationDataFolder = _appData);

        // What a host registers itself.
        services.AddSingleton<INavigationService, FakeNavigationService>();
        services.AddSingleton<IDialogService, FakeDialogService>();
        services.AddSingleton<IUiDispatcher, FakeUiDispatcher>();
        services.AddSingleton<IFolderPickerService, FakeFolderPickerService>();
        services.AddSingleton<IFilePickerService, FakeFilePickerService>();
        services.AddSingleton<IFileSavePickerService, FakeFileSavePickerService>();
        services.AddSingleton<IThemeSelectorService, FakeThemeSelectorService>();
        services.AddSingleton<IWindowAppearanceService, FakeWindowAppearanceService>();

        services.AddPaardePresentation();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false });
    }

    [Fact]
    public void EveryRegistrationResolves()
    {
        var services = new ServiceCollection();
        services.AddPaardePresentation();
        using var provider = BuildProvider();

        foreach (var descriptor in services)
        {
            var resolved = descriptor.IsKeyedService
                ? provider.GetRequiredKeyedService(descriptor.ServiceType, descriptor.ServiceKey)
                : provider.GetRequiredService(descriptor.ServiceType);

            Assert.NotNull(resolved);
        }
    }

    [Fact]
    public void FlowServicesShareOneCoordinator()
    {
        using var provider = BuildProvider();

        Assert.Same(provider.GetRequiredService<Paarde.Presentation.Services.FlowCoordinator>(), provider.GetRequiredService<IFlowCoordinator>());
        Assert.Same(provider.GetRequiredService<SpecTodoViewModel>(), provider.GetRequiredService<IFlowSpecSource>());
        Assert.Same(provider.GetRequiredService<PromptViewModel>(), provider.GetRequiredService<IPromptLauncher>());
        Assert.NotNull(provider.GetRequiredService<FlowGuideViewModel>());
    }
}
