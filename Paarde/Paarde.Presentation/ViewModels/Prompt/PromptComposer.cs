using System.Text;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Prompt;

// The exact text a prompt run sends, split out of PromptViewModel. Shared by the run and the live
// token estimate so the estimate can't drift from what a run actually sends.
internal sealed class PromptComposer
{
    // The instructions prepended to every prompt live in Paarde.Core/Prompts (through
    // IPromptTemplateProvider) and can be overridden from Settings; the response contract is a
    // single JSON object (ClaudeJsonResponse) parsed by StructuredResponseParser.
    private const string RetryInstructionSuffix =
        "\n\nYour previous response could not be parsed: {0}\n\nRespond again with ONLY a single corrected JSON object matching the schema above - no markdown fences, no commentary.";

    private readonly ILocalSettingsService _localSettingsService;
    private readonly IPromptTemplateProvider _promptTemplateProvider;

    public PromptComposer(ILocalSettingsService localSettingsService, IPromptTemplateProvider promptTemplateProvider)
    {
        _localSettingsService = localSettingsService;
        _promptTemplateProvider = promptTemplateProvider;
    }

    public static string RetryPrompt(string fullPrompt, string validationError) =>
        fullPrompt + string.Format(RetryInstructionSuffix, validationError);

    public async Task<string> BuildAsync(string promptText, string workingDirectory, PromptPreset preset, TutorialDepth depth, IEnumerable<string> attachedPaths)
    {
        // Read fresh on every call so a change made on the Settings page takes effect immediately.
        var instructionTemplateOverride = await _localSettingsService.ReadSettingAsync<string>(PromptTemplateSettingsKeys.Override);
        var instructionTemplate = string.IsNullOrWhiteSpace(instructionTemplateOverride)
            ? _promptTemplateProvider.GetTutorialInstructionPrompt()
            : instructionTemplateOverride;

        // Preset/depth guidance is extra instruction text, not schema, so it's added the same way
        // whether the preamble is the default or the user's override.
        var presetInstruction = _promptTemplateProvider.GetPresetInstruction(preset);
        var depthInstruction = _promptTemplateProvider.GetDepthInstruction(depth);
        var extraInstructions = string.Concat(
            string.IsNullOrEmpty(presetInstruction) ? string.Empty : "\n\n" + presetInstruction,
            string.IsNullOrEmpty(depthInstruction) ? string.Empty : "\n\n" + depthInstruction);

        // Attached files go ahead of the user's own text so the model has their content before
        // reading what to do with it.
        var fullPrompt = instructionTemplate + extraInstructions + ContextFilesBlock(attachedPaths) + "\n\n" + promptText;

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            fullPrompt += $"\n\nThe working directory is: {workingDirectory}";
        }

        return fullPrompt;
    }

    // A folder attachment is expanded to the files directly inside it (non-recursive, so it can't
    // sweep in .git/bin/obj); a file attachment is used as-is. A file that can't be read as text
    // (binary, permissions, deleted since) is skipped rather than failing the run. "" (no header)
    // when nothing could be read.
    internal static string ContextFilesBlock(IEnumerable<string> attachedPaths)
    {
        var filePaths = attachedPaths.SelectMany(path => Directory.Exists(path)
            ? Directory.EnumerateFiles(path)
            : File.Exists(path) ? [path] : Enumerable.Empty<string>());

        var block = new StringBuilder();
        foreach (var filePath in filePaths)
        {
            string content;
            try
            {
                content = File.ReadAllText(filePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Skipped on purpose (see above): one unreadable file mustn't fail the run.
                continue;
            }

            block.Append($"\n\n--- {filePath} ---\n{content}");
        }

        return block.Length > 0 ? "\n\nAdditional context files:" + block : string.Empty;
    }
}
