namespace Paarde.Presentation.Contracts.Services;

public interface ILocalSettingsService
{
    Task<T?> ReadSettingAsync<T>(string key);

    Task SaveSettingAsync<T>(string key, T value);

    // Deletes the key; does nothing (and doesn't rewrite the file) if it isn't there.
    Task RemoveSettingAsync(string key);
}
