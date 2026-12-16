using Paarde.Core.Models;

namespace Paarde.Core.Readiness;

// specs/ease-of-use R1.5: a failed run that's really a sign-in problem. Pure. The phrases are the
// Claude CLI's and the Anthropic API's auth errors; T0's captured output adds to them.
public static class RunFailureClassifier
{
    private static readonly string[] AuthPhrases =
    [
        "invalid api key",
        "please run /login",
        "run /login",
        "not logged in",
        "authentication_error",
        "oauth token has expired",
        "oauth token revoked",
        "x-api-key header is required",
    ];

    public static bool IsAuthFailure(LlmRunResult result)
    {
        if (result.Success)
        {
            return false;
        }

        var text = $"{result.ErrorMessage}\n{result.Output}";
        return AuthPhrases.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase));
    }
}
