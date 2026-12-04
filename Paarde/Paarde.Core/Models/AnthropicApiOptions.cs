namespace Paarde.Core.Models;

// Configuration for AnthropicApiRunner - mirrors ClaudeCliOptions' shape (a record with a
// Default), but there's no CLI executable/arguments here, just the two things a direct Messages API
// call needs that the CLI resolves for itself.
//
// AgentToolsEnabled mirrors ClaudeCliOptions.AgentToolsEnabled - same setting,
// read by whichever runner is active, gating this runner's own tool_use loop instead of a CLI flag.
//
// BaseUrl mirrors ClaudeCliOptions.AnthropicBaseUrl: null means api.anthropic.com, otherwise
// requests go to {BaseUrl}/v1/messages (the Headroom proxy, specs/headroom-setup-flow R3).
public record AnthropicApiOptions(string ApiKey, string Model, bool AgentToolsEnabled = false, string? BaseUrl = null)
{
    public static readonly AnthropicApiOptions Default = new(string.Empty, AnthropicModelCatalog.DefaultModelId, false);
}
