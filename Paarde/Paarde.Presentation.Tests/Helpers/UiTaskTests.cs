using Microsoft.Extensions.Logging;

using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.Tests.Helpers;

public sealed class UiTaskTests
{
    private readonly RecordingLogger _logger = new();

    [Fact]
    public async Task AFailure_IsLoggedNotThrown()
    {
        var done = new TaskCompletionSource();
        UiTask.Run(_logger, async () =>
        {
            await Task.Yield();
            done.SetResult();
            throw new InvalidOperationException("boom");
        }, "Test.Event");

        await done.Task;
        await WaitForAsync(() => _logger.Entries.Count > 0);
        var (level, message, exception) = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, level);
        Assert.Equal("Test.Event failed.", message);
        Assert.Equal("boom", exception?.Message);
    }

    [Fact]
    public async Task ACancellation_IsNotAFailure()
    {
        UiTask.Run(_logger, () => Task.FromCanceled(new CancellationToken(canceled: true)), "Test.Cancel");
        UiTask.Run(_logger, () => Task.CompletedTask, "Test.Ok");
        await Task.Delay(50);

        Assert.Empty(_logger.Entries);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class RecordingLogger : ILogger
    {
        private readonly List<(LogLevel, string, Exception?)> _entries = [];

        public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Entries
        {
            get
            {
                lock (_entries)
                {
                    return [.. _entries];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_entries)
            {
                _entries.Add((logLevel, formatter(state, exception), exception));
            }
        }
    }
}
