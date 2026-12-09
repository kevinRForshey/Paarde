namespace Paarde.Presentation.Helpers;

// Keeps only the newest of a stream of requests of one kind (completion, hover, outline): Start
// cancels the one before, so a slow answer to an old request can't overwrite a newer one. Not
// thread-safe; requests start on the UI thread.
public sealed class LatestRequest
{
    private CancellationTokenSource? _current;

    public CancellationToken Start()
    {
        _current?.Cancel();
        _current = new CancellationTokenSource();
        return _current.Token;
    }

    public void Cancel() => _current?.Cancel();
}
