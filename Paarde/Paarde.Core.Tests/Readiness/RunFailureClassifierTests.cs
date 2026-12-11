using Paarde.Core.Models;
using Paarde.Core.Readiness;

namespace Paarde.Core.Tests.Readiness;

// specs/ease-of-use T11 (R1.5).
public class RunFailureClassifierTests
{
    [Theory]
    [InlineData("Invalid API key · Please run /login", "")]
    [InlineData("", "{\"type\":\"result\",\"is_error\":true,\"result\":\"Invalid API key · Fix external API key\"}")]
    [InlineData("API Error: 401 {\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"invalid x-api-key\"}}", "")]
    [InlineData("OAuth token has expired. Please obtain a new token or refresh your existing token.", "")]
    [InlineData("Not logged in · Please run /login", "")]
    public void AuthErrors_AreSignInFailures(string error, string output) =>
        Assert.True(RunFailureClassifier.IsAuthFailure(new LlmRunResult { Success = false, ErrorMessage = error, Output = output }));

    [Theory]
    [InlineData("The claude CLI exited with code 1.")]
    [InlineData("Overloaded")]
    [InlineData("")]
    public void OtherErrors_AreNot(string error) =>
        Assert.False(RunFailureClassifier.IsAuthFailure(new LlmRunResult { Success = false, ErrorMessage = error }));

    [Fact]
    public void ASuccessfulRun_IsNever() =>
        Assert.False(RunFailureClassifier.IsAuthFailure(new LlmRunResult { Success = true, Output = "talking about /login pages" }));
}
