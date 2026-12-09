using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public sealed class PromptComposerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("paarde-composer").FullName;
    private readonly FakeLocalSettingsService _settings = new();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Build_UsesTheOverride_ThenFiles_ThenPrompt_ThenWorkingDirectory()
    {
        await _settings.SaveSettingAsync(PromptTemplateSettingsKeys.Override, "PREAMBLE");
        var file = Path.Combine(_dir, "a.txt");
        File.WriteAllText(file, "file body");
        var sut = new PromptComposer(_settings, new PromptTemplateProvider());

        var prompt = await sut.BuildAsync("do it", "/work", default(PromptPreset), default(TutorialDepth), [file]);

        Assert.StartsWith("PREAMBLE", prompt, StringComparison.Ordinal);
        var filesAt = prompt.IndexOf("Additional context files:", StringComparison.Ordinal);
        var promptAt = prompt.IndexOf("do it", StringComparison.Ordinal);
        Assert.InRange(filesAt, 0, promptAt);
        Assert.Contains($"--- {file} ---\nfile body", prompt, StringComparison.Ordinal);
        Assert.EndsWith("The working directory is: /work", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void ContextFilesBlock_ExpandsAFolder_AndIsEmptyWhenNothingIsReadable()
    {
        File.WriteAllText(Path.Combine(_dir, "one.txt"), "1");
        Directory.CreateDirectory(Path.Combine(_dir, "nested"));
        File.WriteAllText(Path.Combine(_dir, "nested", "deep.txt"), "deep");

        var block = PromptComposer.ContextFilesBlock([_dir]);

        Assert.Contains("one.txt ---\n1", block, StringComparison.Ordinal);
        Assert.DoesNotContain("deep", block, StringComparison.Ordinal);
        Assert.Equal(string.Empty, PromptComposer.ContextFilesBlock([Path.Combine(_dir, "missing.txt")]));
    }

    [Fact]
    public void RetryPrompt_AppendsTheValidationError()
    {
        var retry = PromptComposer.RetryPrompt("FULL", "missing field");

        Assert.StartsWith("FULL", retry, StringComparison.Ordinal);
        Assert.Contains("could not be parsed: missing field", retry, StringComparison.Ordinal);
    }
}
