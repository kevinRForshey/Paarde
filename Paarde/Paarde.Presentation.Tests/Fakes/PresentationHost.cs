using Microsoft.Extensions.DependencyInjection;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Tests.Fakes;

// specs/code-mode: the real Presentation service graph over fakes for what a host registers, with
// settings that load synchronously and an agent that answers at once. Used by the Code mode tests so
// a leak through a shared singleton shows up.
public sealed class PresentationHost : IDisposable
{
    public PresentationHost(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<LocalSettingsOptions>(o => o.ApplicationDataFolder = AppData);

        services.AddSingleton<INavigationService, FakeNavigationService>();
        services.AddSingleton<IDialogService>(Dialogs);
        services.AddSingleton<IUiDispatcher, FakeUiDispatcher>();
        services.AddSingleton<IFolderPickerService, FakeFolderPickerService>();
        services.AddSingleton<IFilePickerService, FakeFilePickerService>();
        services.AddSingleton<IFileSavePickerService, FakeFileSavePickerService>();
        services.AddSingleton<IThemeSelectorService, FakeThemeSelectorService>();
        services.AddSingleton<IWindowAppearanceService, FakeWindowAppearanceService>();

        services.AddPaardePresentation();

        // As the Avalonia host maps it: tool pages and files open as centre tabs.
        services.AddSingleton<IWorkbenchDocuments>(sp => sp.GetRequiredService<Paarde.Presentation.ViewModels.Workbench.WorkbenchDocumentsViewModel>());

        services.AddSingleton<ILocalSettingsService>(Settings);
        services.AddSingleton<ILlmRunner>(Runner);
        configure?.Invoke(services);
        Provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false });
    }

    public string AppData { get; } = Path.Combine(Path.GetTempPath(), "paarde-host-" + Guid.NewGuid().ToString("N"));

    public FakeLocalSettingsService Settings { get; } = new();

    public FakeLlmRunner Runner { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public ServiceProvider Provider { get; }

    public T Get<T>() where T : notnull => Provider.GetRequiredService<T>();

    // A project folder under AppData with the given files.
    public string MakeProject(params string[] files)
    {
        var folder = Path.Combine(AppData, "proj");
        Directory.CreateDirectory(folder);
        foreach (var file in files)
        {
            var path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "// " + file);
        }

        return folder;
    }

    public void Dispose()
    {
        Provider.Dispose();
        if (Directory.Exists(AppData))
        {
            Directory.Delete(AppData, recursive: true);
        }
    }
}
