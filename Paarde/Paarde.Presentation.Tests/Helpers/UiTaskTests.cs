using System.Diagnostics;

using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.Tests.Helpers;

// Trace listeners are process-wide, so these don't run alongside other trace-reading tests.
[Collection(nameof(UiTaskTests))]
public sealed class UiTaskTests : IDisposable
{
    private readonly RecordingListener _listener = new();

    public UiTaskTests() => Trace.Listeners.Add(_listener);

    public void Dispose() => Trace.Listeners.Remove(_listener);

    [Fact]
    public async Task AFailure_IsTracedNotThrown()
    {
        var done = new TaskCompletionSource();
        UiTask.Run(async () =>
        {
            await Task.Yield();
            done.SetResult();
            throw new InvalidOperationException("boom");
        }, "Test.Event");

        await done.Task;
        await WaitForAsync(() => _listener.Text.Contains("Test.Event failed", StringComparison.Ordinal));
        Assert.Contains("boom", _listener.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancellation_IsNotAFailure()
    {
        UiTask.Run(() => Task.FromCanceled(new CancellationToken(canceled: true)), "Test.Cancel");
        UiTask.Run(() => Task.CompletedTask, "Test.Ok");
        await Task.Delay(50);

        Assert.DoesNotContain("Test.", _listener.Text, StringComparison.Ordinal);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class RecordingListener : TraceListener
    {
        private readonly System.Text.StringBuilder _text = new();

        public string Text
        {
            get
            {
                lock (_text)
                {
                    return _text.ToString();
                }
            }
        }

        public override void Write(string? message)
        {
            lock (_text)
            {
                _text.Append(message);
            }
        }

        public override void WriteLine(string? message) => Write(message + "\n");
    }
}
