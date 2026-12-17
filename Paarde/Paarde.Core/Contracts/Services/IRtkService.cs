using Paarde.Core.Models;

namespace Paarde.Core.Contracts.Services;

// specs/token-optimization R3: RTK (github.com/rtk-ai/rtk) is a CLI proxy that condenses command
// output before it reaches the model. Claude Code picks it up through a global PreToolUse hook on
// Bash that `rtk init -g` writes into ~/.claude/settings.json, so every `claude` run Paarde starts
// benefits without any per-run flag.
public interface IRtkService
{
    // Whether `rtk` resolves on PATH or in one of the usual install folders (~/.local/bin,
    // ~/.cargo/bin, Homebrew, WinGet's Links folder): a GUI launch often has a shorter PATH.
    bool IsInstalled();

    // The command InstallAsync would run here, or null when none of winget/brew/curl is available.
    string? InstallCommand { get; }

    // Whether Claude Code's global settings already have RTK's Bash hook. Never throws.
    Task<bool> IsConfiguredAsync();

    Task<CommandResult> InstallAsync(CancellationToken cancellationToken = default);

    // `rtk init -g --agent claude --auto-patch --no-trust-filters`: non-interactive.
    Task<CommandResult> ConfigureAsync(CancellationToken cancellationToken = default);

    // `rtk init -g --uninstall`: removes the hook, RTK.md and its @RTK.md line. Leaves the binary.
    Task<CommandResult> RemoveConfigurationAsync(CancellationToken cancellationToken = default);
}
