using System.ComponentModel;

namespace Paarde.Presentation.Contracts.Services;

// What the app is busy with in the background (Claude thinking, git, checks), so the shell can
// show a spinner whichever page started it. Work registers with Begin and disposes the result when
// it ends; any thread may call Begin or Dispose. Property changes are raised on the UI thread.
public interface IBackgroundActivity : INotifyPropertyChanged
{
    bool IsBusy { get; }

    // The most recently started task still running ("Claude is thinking…"), "" when idle.
    string Description { get; }

    // How many tasks are running, for "and 1 more".
    int Count { get; }

    // "+1 more" when several tasks overlap; "" otherwise.
    string MoreText { get; }

    IDisposable Begin(string description);
}
