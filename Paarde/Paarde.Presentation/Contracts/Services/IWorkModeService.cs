using System.ComponentModel;
using Paarde.Core.Models;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Contracts.Services;

// specs/code-mode design §3: the one owner of Spec | Code. Shell-level view models read Current or
// listen to ModeChanged; pages never branch on it (NFR-3).
public interface IWorkModeService : INotifyPropertyChanged
{
    // R1.1: exactly one mode is active. Spec until a project's saved mode is loaded.
    WorkMode Current { get; }

    // Binding convenience: Current == Code.
    bool IsCode { get; }

    // Raised synchronously, only when Current actually changes.
    event EventHandler<WorkModeChangedEventArgs>? ModeChanged;

    // R1.3: a no-op when mode is already active. R2.1: saves the mode for the open project folder.
    void Set(WorkMode mode);

    // Ctrl+Shift+M (R1.4).
    void Toggle();

    // R2.2: restores the folder's saved mode, or Spec if it has none. Null or empty = no project
    // open: the current mode stays, and switching works but isn't saved (R2.3).
    Task LoadForFolderAsync(string? folder);

    // R7.2: true once the Code mode intro info bar has been dismissed.
    bool HasSeenCodeIntro { get; }

    Task DismissCodeIntroAsync();
}
