using System.Collections.Specialized;
using System.ComponentModel;

using Paarde.Core.Services;
using Paarde.Core.ViewModels;

namespace Paarde.Core.Tests.Services;

public class PromptResultStoreTests
{
    [Fact]
    public void SetResult_StoresTutorialFilesAndWorkingDirectory()
    {
        var store = new PromptResultStore();
        var files = new[] { new ProposedFileChangeViewModel("a.cs", "content") };

        store.SetResult("tutorial text", files, "/working/dir");

        Assert.Equal("tutorial text", store.Tutorial);
        Assert.Equal("/working/dir", store.WorkingDirectoryPath);
        Assert.Single(store.Files);
        Assert.Same(files[0], store.Files[0]);
    }

    [Fact]
    public void SetResult_RaisesPropertyChangedForTutorialAndWorkingDirectoryPath()
    {
        var store = new PromptResultStore();
        var raisedProperties = new List<string?>();
        ((INotifyPropertyChanged)store).PropertyChanged += (_, e) => raisedProperties.Add(e.PropertyName);

        store.SetResult("tutorial text", Array.Empty<ProposedFileChangeViewModel>(), "/working/dir");

        Assert.Contains(nameof(PromptResultStore.Tutorial), raisedProperties);
        Assert.Contains(nameof(PromptResultStore.WorkingDirectoryPath), raisedProperties);
    }

    // TutorialViewModel reloads its files when Tutorial changes, so they must be in place by then.
    [Fact]
    public void SetResult_ChangesTutorialAfterTheFiles()
    {
        var store = new PromptResultStore();
        var filesWhenTutorialChanged = -1;
        store.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PromptResultStore.Tutorial))
            {
                filesWhenTutorialChanged = store.Files.Count;
            }
        };

        store.SetResult("tutorial", [new ProposedFileChangeViewModel("a.cs", "x"), new ProposedFileChangeViewModel("b.cs", "y")], "/dir");

        Assert.Equal(2, filesWhenTutorialChanged);
    }

    [Fact]
    public void SetResult_RaisesCollectionChangedOnFiles()
    {
        var store = new PromptResultStore();
        var raiseCount = 0;
        ((INotifyCollectionChanged)store.Files).CollectionChanged += (_, _) => raiseCount++;

        store.SetResult("tutorial text", new[] { new ProposedFileChangeViewModel("a.cs", "content") }, "/working/dir");

        Assert.True(raiseCount > 0);
    }

    [Fact]
    public void SetResult_CalledTwice_MutatesTheSameFilesInstanceInPlace()
    {
        // Files is a fixed ObservableCollection instance (not reassigned) so anything that subscribed to
        // store.Files.CollectionChanged - rather than re-reading the Files reference - keeps seeing updates
        // across repeated prompt runs.
        var store = new PromptResultStore();
        var filesReference = store.Files;

        store.SetResult("first", new[] { new ProposedFileChangeViewModel("a.cs", "content") }, "/dir");
        store.SetResult("second", new[] { new ProposedFileChangeViewModel("b.cs", "content") }, "/dir");

        Assert.Same(filesReference, store.Files);
        Assert.Single(store.Files);
        Assert.Equal("b.cs", store.Files[0].FilePath);
    }

    [Fact]
    public void SetResult_WithSessionId_StoresIt()
    {
        var store = new PromptResultStore();

        store.SetResult("tutorial", Array.Empty<ProposedFileChangeViewModel>(), "/dir", "session-1");

        Assert.Equal("session-1", store.SessionId);
    }

    [Fact]
    public void SetResult_WithNullSessionId_LeavesPreviouslyTrackedSessionIdUnchanged()
    {
        // T7.3.1's mid-stream partial-result call has no session id yet - passing null there must not
        // clobber the id a prior completed run already captured.
        var store = new PromptResultStore();
        store.SetResult("first", Array.Empty<ProposedFileChangeViewModel>(), "/dir", "session-1");

        store.SetResult("second", Array.Empty<ProposedFileChangeViewModel>(), "/dir");

        Assert.Equal("session-1", store.SessionId);
    }

    // specs/sdd-workflow T19: the agent's completedTasks are kept with the result and replaced by the next one.
    [Fact]
    public void SetResult_StoresCompletedTasksAndClearsThemNextTime()
    {
        var store = new PromptResultStore();

        store.SetResult("t", [], "/w", completedTasks: ["T1", "T2"]);
        Assert.Equal(["T1", "T2"], store.CompletedTasks);

        store.SetResult("t", [], "/w");
        Assert.Empty(store.CompletedTasks);
    }
}
