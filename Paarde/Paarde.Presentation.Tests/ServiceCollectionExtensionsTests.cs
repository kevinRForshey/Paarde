using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests;

// AddPaardePresentation plus the few services the host (Avalonia) supplies must resolve
// every registration - a missing or mistyped one only shows up at startup otherwise.
public class ServiceCollectionExtensionsTests : IDisposable
{
    private readonly string _appData = Path.Combine(Path.GetTempPath(), "paarde-di-" + Guid.NewGuid().ToString("N"));

    // Resolving every registration constructs view models that start settings loads/saves without
    // awaiting them, so a write can still land in _appData while it is being deleted ("Directory not
    // empty", seen on Linux CI for PR #52). Retry briefly; the test has already passed by now.
    public void Dispose()
    {
        for (var attempt = 1; Directory.Exists(_appData); attempt++)
        {
            try
            {
                Directory.Delete(_appData, recursive: true);
            }
            catch (IOException) when (attempt < 10)
            {
                Thread.Sleep(50);
            }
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
