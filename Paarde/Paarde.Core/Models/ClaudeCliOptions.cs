namespace Paarde.Core.Models;

// Arguments is split on whitespace when building the process's argument list - there's no
// quoting support, so an argument value that itself needs to contain a space isn't representable.
//
// AgentToolsEnabled gates whether RunPromptAsync appends --allowedTools/
// --permission-mode - off by default, since this changes what the model can *do* mid-run, not
// just how it's invoked.
//
// AnthropicBaseUrl, when set, is passed to the CLI as ANTHROPIC_BASE_URL so its API calls go
// through that endpoint instead - the Headroom proxy when "Route all prompts through Headroom" is on
// (specs/headroom-setup-flow R3).
public record ClaudeCliOptions(string ExecutablePath, string Arguments, bool AgentToolsEnabled = false, string? AnthropicBaseUrl = null)
{
    public static readonly ClaudeCliOptions Default = new("claude", "-p", false);
}
