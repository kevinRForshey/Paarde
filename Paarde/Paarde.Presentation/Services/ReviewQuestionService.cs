using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Review;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/enforced-code-review T11 (R3.2, R3.8–R3.12). Runs the question prompt through the selected
// runner as a separate, fresh run (no resumed session, nothing recorded as a Build run), validates
// what comes back, and fills any file that got no valid question with local ones.
public sealed class ReviewQuestionService(ILlmRunner runner, Random? random = null, ILogger<ReviewQuestionService>? logger = null) : IReviewQuestionService
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly ILogger _logger = logger ?? NullLogger<ReviewQuestionService>.Instance;
    private readonly ConcurrentDictionary<(string Path, string Hash, bool Whole), QuestionPool> _cache = new();
    private int _runCount;

    public int RunCount => _runCount;

    public async Task<IReadOnlyDictionary<ReviewQuestionRequest, QuestionPool>> GenerateAsync(IReadOnlyList<ReviewQuestionRequest> requests, string workingDirectory, bool refresh = false, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<ReviewQuestionRequest, QuestionPool>();
        var pending = new List<ReviewQuestionRequest>();
        foreach (var request in requests)
        {
            if (!refresh && _cache.TryGetValue(Key(request), out var cached))
            {
                result[request] = cached;
            }
            else
            {
                pending.Add(request);
            }
        }

        foreach (var group in pending.GroupBy(r => r.WholeDocument))
        {
            var batch = group.ToList();
            var (generated, failure) = await RunAsync(batch, group.Key, workingDirectory, cancellationToken);
            foreach (var request in batch)
            {
                var pool = PoolFor(request, generated, failure);
                _cache[Key(request)] = pool;
                result[request] = pool;
            }
        }

        return result;
    }

    private static (string, string, bool) Key(ReviewQuestionRequest r) => (r.Input.FilePath, r.Input.ContentHash, r.WholeDocument);

    private QuestionPool PoolFor(ReviewQuestionRequest request, IReadOnlyDictionary<string, IReadOnlyList<ReviewQuestion>> generated, string? failure)
    {
        var lineCount = request.Input.SelectedContent.Split('\n').Length;
        var mine = generated
            .Where(kv => ReviewGate.SamePath(kv.Key, request.Input.FilePath))
            .SelectMany(kv => kv.Value)
            .Select(q => q with { FilePath = request.Input.FilePath })
            .ToList();
        var (valid, dropped) = ReviewQuestionValidator.Validate(mine, lineCount);
        foreach (var reason in dropped)
        {
            _logger.LogInformation("Dropped a generated review question: {Reason}", reason);
        }

        if (valid.Count > 0)
        {
            return new QuestionPool(valid, false, null);
        }

        // R3.9: fall back to questions built from the file itself.
        var local = LocalQuestionGenerator.Generate(request.Input, request.ChangeSet, request.Phase, _random, request.WholeDocument);
        var why = failure ?? "The answer had no usable question for this file.";
        return local.Count > 0
            ? new QuestionPool(local, true, why)
            : new QuestionPool([], true, $"{why} There's too little in this file to build a question from it.");
    }

    private async Task<(IReadOnlyDictionary<string, IReadOnlyList<ReviewQuestion>> Questions, string? Failure)> RunAsync(IReadOnlyList<ReviewQuestionRequest> batch, bool wholeDocument, string workingDirectory, CancellationToken cancellationToken)
    {
        var merged = new Dictionary<string, IReadOnlyList<ReviewQuestion>>(StringComparer.Ordinal);
        string? failure = null;
        // specs/clean-flow-ui R4.6: spec documents get a bigger pool, so a quiz can replace a wrong answer.
        var specInputs = batch.Where(r => r.Phase is not null).Select(r => r.Input).ToHashSet();
        foreach (var prompt in ReviewQuestionPrompt.Build(batch.Select(r => r.Input).ToList(), wholeDocument,
            f => specInputs.Contains(f) ? ReviewQuestionCounts.SpecDocument : ReviewQuestionCounts.CodeFile))
        {
            try
            {
                Interlocked.Increment(ref _runCount);
                var run = await runner.RunPromptAsync(prompt, workingDirectory, resumeSessionId: null, cancellationToken: cancellationToken);
                if (!run.Success)
                {
                    failure = string.IsNullOrWhiteSpace(run.ErrorMessage) ? "The question run failed." : $"The question run failed: {run.ErrorMessage}";
                    continue;
                }

                foreach (var (path, questions) in ReviewQuestionParser.Parse(run.Output))
                {
                    merged[path] = merged.TryGetValue(path, out var existing) ? [.. existing, .. questions] : questions;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            // Boundary: the whole runner call (process, network, API). Any failure falls back to
            // local questions (R3.9) instead of reaching the page.
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Generating review questions failed.");
                failure = $"The question run failed: {ex.Message}";
            }
        }

        return (merged, failure);
    }
}
