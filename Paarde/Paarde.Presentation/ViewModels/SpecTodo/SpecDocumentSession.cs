using Paarde.Core.Contracts.Services;
using Paarde.Core.SpecTodo;

namespace Paarde.Presentation.ViewModels.SpecTodo;

internal enum SpecWriteOutcome
{
    NothingOpen,
    Unchanged,
    Cancelled,
    Written,
}

// The open spec file (specs/spec-todo R6, R7): the snapshot read from disk, the document parsed
// from it with its editor, and the text from before the last save for Undo Save. It reads and
// writes through ISpecFileService and never overwrites a change made on disk without asking;
// I/O errors are left to the caller, which reports them.
internal sealed class SpecDocumentSession
{
    private readonly ISpecFileService _files;

    public SpecDocumentSession(ISpecFileService files) => _files = files;

    public string? Path { get; private set; }

    public SpecFileSnapshot? Snapshot { get; private set; }

    public SpecDocument? Document { get; private set; }

    public SpecEditor? Editor { get; private set; }

    // The file's text before the last save (R6.6). One level only.
    public string? UndoText { get; private set; }

    // The document's text as it stands, unsaved edits included; empty when nothing is open.
    public string CurrentText =>
        Document is null || Snapshot is null ? string.Empty
        : Document.IsModified ? SpecSerializer.Serialize(Document)
        : Snapshot.Text;

    // Compared by text, so toggling an item back and forth leaves nothing pending.
    public bool IsPending(string currentText) =>
        Document is { IsModified: true } && Snapshot is not null && currentText != Snapshot.Text;

    public bool IsOpen(string path) => Document is not null && SpecPaths.Same(path, Path);

    // Makes path the open spec and loads snapshot into it. True when this switched specs (the
    // undo text from the previous one is dropped).
    public bool Open(string path, SpecFileSnapshot snapshot)
    {
        var switching = !SpecPaths.Same(path, Path);
        Path = path;
        if (switching)
        {
            UndoText = null;
        }

        Load(snapshot);
        return switching;
    }

    // Replaces the document with a fresh parse of snapshot, dropping unsaved edits.
    public void Load(SpecFileSnapshot snapshot)
    {
        Snapshot = snapshot;
        Document = SpecParser.Parse(snapshot.Text);
        Editor = new SpecEditor(Document);
    }

    public void Close()
    {
        Path = null;
        Snapshot = null;
        Document = null;
        Editor = null;
        UndoText = null;
    }

    public void ForgetUndo() => UndoText = null;

    // A re-read of the file after a change on disk. Our own writes come back with the snapshot's
    // text: the newer timestamp is kept and false returned. True when someone else changed it.
    public bool ChangedOnDisk(SpecFileSnapshot current)
    {
        if (Snapshot is null)
        {
            return false;
        }

        if (current.Text == Snapshot.Text)
        {
            Snapshot = current;
            return false;
        }

        return true;
    }

    // Writes the document. When the file changed on disk since it was read, confirmOverwrite is
    // asked first (R7.3). On Written, keepEdits decides whether the document is re-read from
    // what was written or kept (another edit arrived during the write); either way the snapshot
    // moves to what was written.
    public async Task<SpecWriteOutcome> WriteAsync(Func<Task<bool>> confirmOverwrite, Func<bool> keepEdits)
    {
        if (Document is null || Snapshot is null || Path is null)
        {
            return SpecWriteOutcome.NothingOpen;
        }

        var text = SpecSerializer.Serialize(Document);
        if (text == Snapshot.Text)
        {
            return SpecWriteOutcome.Unchanged;
        }

        var before = Snapshot;
        SpecFileSnapshot written;
        try
        {
            written = await _files.WriteAsync(before, text);
        }
        catch (SpecFileConflictException conflict)
        {
            if (!await confirmOverwrite())
            {
                return SpecWriteOutcome.Cancelled;
            }

            before = conflict.Current;
            written = await _files.WriteAsync(before, text);
        }

        if (keepEdits())
        {
            Snapshot = written;
        }
        else
        {
            Load(written);
        }

        UndoText = before.Text;
        return SpecWriteOutcome.Written;
    }

    // Writes back the text from before the last save and re-reads it. False when there is nothing
    // to undo. Throws SpecFileConflictException (and drops the undo) when the file changed on disk.
    public async Task<bool> UndoSaveAsync()
    {
        if (UndoText is null || Snapshot is null)
        {
            return false;
        }

        SpecFileSnapshot written;
        try
        {
            written = await _files.WriteAsync(Snapshot, UndoText);
        }
        catch (SpecFileConflictException)
        {
            UndoText = null;
            throw;
        }

        UndoText = null;
        Load(written);
        return true;
    }
}
