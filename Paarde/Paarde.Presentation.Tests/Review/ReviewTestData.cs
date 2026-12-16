using System.Text.Json;

namespace Paarde.Presentation.Tests.Review;

internal static class ReviewTestData
{
    // One valid question per path, in the format ReviewQuestionsV1 asks for. The correct answer is
    // always "Right".
    public static string QuestionJson(params string[] paths) => JsonSerializer.Serialize(new
    {
        files = paths.Select(p => new
        {
            path = p,
            questions = new[]
            {
                new { text = $"What does {p} do?", options = new[] { "Right", "Wrong A", "Wrong B", "Wrong C" }, correct = 0, explanation = "Because.", lines = new[] { 1, 1 } },
                new { text = $"Why {p}?", options = new[] { "Right", "Nope A", "Nope B", "Nope C" }, correct = 0, explanation = "Reasons.", lines = new[] { 1, 1 } },
            },
        }),
    });
}
