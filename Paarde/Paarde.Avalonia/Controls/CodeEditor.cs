using System;
using System.IO;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.TextMate;

using Paarde.Avalonia.Helpers;
using Paarde.Core.Models;

using TextMateSharp.Grammars;
using Paarde.Presentation.Helpers;

namespace Paarde.Avalonia.Controls;

// Raised by CodeEditor after its debounce window elapses while the caret sits in
// typed text, carrying just enough context (text immediately before/after the caret) for a host
// ViewModel to request a short completion - same shape as DiffHunkAcceptRejectEventArgs, a plain
// data-carrying EventArgs rather than a callback, so CodeEditor stays ignorant of ILlmRunner.
public sealed class GhostTextRequestedEventArgs(string textBeforeCaret, string textAfterCaret) : EventArgs
{
    public string TextBeforeCaret { get; } = textBeforeCaret;

    public string TextAfterCaret { get; } = textAfterCaret;
}

// Raised by CodeEditor on F12/Shift+F12, carrying just the caret's LSP position -
// shared by both GoToDefinitionRequested and FindReferencesRequested since neither needs anything
// beyond where the caret was when the key was pressed.
public sealed class CodeNavigationRequestedEventArgs(LspPosition position) : EventArgs
{
    public LspPosition Position { get; } = position;
}

// Raised by CodeEditor when a trigger character is typed or the
// manual-invoke shortcut is pressed - same "just the caret's LSP position" shape as
// CodeNavigationRequestedEventArgs, kept as its own type since it's a conceptually distinct event
// (completion vs. navigation) even though the payload happens to be identical today.
public sealed class CompletionRequestedEventArgs(LspPosition position) : EventArgs
{
    public LspPosition Position { get; } = position;
}

// Raised after the pointer settles over a position with no
// diagnostic (diagnostics win ties - see OnPointerMovedForHover), carrying just where to ask
// GetHoverAsync about.
public sealed class HoverRequestedEventArgs(LspPosition position) : EventArgs
{
    public LspPosition Position { get; } = position;
}

// Thin wrapper around AvaloniaEdit's TextEditor that wires up the three things a code viewer
// needs out of the box: line numbers, TextMate syntax highlighting picked from the bound file
// path's extension, and bracket matching (which AvaloniaEdit doesn't provide itself). Two-way
// editing (T2.2.2+) is intentionally not addressed here.
public class CodeEditor : TextEditor
{
    private static readonly RegistryOptions RegistryOptions = new(ThemeName.DarkPlus);

    public static readonly StyledProperty<string?> FilePathProperty =
        AvaloniaProperty.Register<CodeEditor, string?>(nameof(FilePath));

    // Null (not set) for every CodeEditor host except TutorialDetailControl's editable
    // proposal view - Explorer's read-only preview never binds these, so the renderer/margin stay
    // empty and invisible there.
    public static readonly StyledProperty<IReadOnlyList<DiffLine>?> DiffLinesProperty =
        AvaloniaProperty.Register<CodeEditor, IReadOnlyList<DiffLine>?>(nameof(DiffLines));

    public static readonly StyledProperty<IReadOnlyList<DiffHunk>?> DiffHunksProperty =
        AvaloniaProperty.Register<CodeEditor, IReadOnlyList<DiffHunk>?>(nameof(DiffHunks));

    // Set by the host ViewModel once a completion for the most recent
    // GhostTextRequested arrives (or left alone - CodeEditor ignores it as stale - if the caret has
    // since moved away from the offset the request was made at).
    public static readonly StyledProperty<string?> GhostTextSuggestionProperty =
        AvaloniaProperty.Register<CodeEditor, string?>(nameof(GhostTextSuggestion));

    // Null (not set) for every CodeEditor host except Explorer's - same
    // opt-in-by-binding convention DiffLines/DiffHunks above already use for their own
    // Explorer/Tutorial split.
    public static readonly StyledProperty<IReadOnlyList<LspDiagnostic>?> DiagnosticsProperty =
        AvaloniaProperty.Register<CodeEditor, IReadOnlyList<LspDiagnostic>?>(nameof(Diagnostics));

    // Set by the host ViewModel once a CompletionRequested round
    // trip returns (or left alone if the caret has since moved past the request's offset, same
    // staleness rule GhostTextSuggestion already uses) - null/empty means "nothing to show", not
    // an error (R1.1's "if any are returned").
    public static readonly StyledProperty<IReadOnlyList<LspCompletionItem>?> CompletionItemsProperty =
        AvaloniaProperty.Register<CodeEditor, IReadOnlyList<LspCompletionItem>?>(nameof(CompletionItems));

    // Set only from the existing TextArea.Caret.PositionChanged
    // subscription below - no host ever sets this itself, so the setter stays private and this is
    // purely an outward-facing readout for IActiveEditorContext/the status bar.
    public static readonly StyledProperty<LspPosition?> CaretPositionProperty =
        AvaloniaProperty.Register<CodeEditor, LspPosition?>(nameof(CaretPosition));

    // Set by the host ViewModel after a DocumentSymbolsRequested
    // round trip returns; a single synthetic root (design.md #3), not a list - the outline
    // TreeView/breadcrumb bar both bind to this directly.
    public static readonly StyledProperty<LspDocumentSymbol?> DocumentSymbolsProperty =
        AvaloniaProperty.Register<CodeEditor, LspDocumentSymbol?>(nameof(DocumentSymbols));

    // Set by the host ViewModel once a HoverRequested round trip
    // returns; null means "nothing to show" (LspHover's own doc comment), not an error. Same
    // staleness rule GhostTextSuggestion/CompletionItems already use - OnHoverSuggestionChanged
    // drops it if the pointer has since moved off the position it was requested for.
    public static readonly StyledProperty<LspHover?> HoverSuggestionProperty =
        AvaloniaProperty.Register<CodeEditor, LspHover?>(nameof(HoverSuggestion));

    private readonly TextMate.Installation _textMateInstallation;
    private readonly BracketHighlightRenderer _bracketHighlightRenderer;
    private readonly DiffBackgroundRenderer _diffBackgroundRenderer;
    private readonly DiffHunkGutterMargin _diffHunkGutterMargin;
    private readonly DiagnosticsRenderer _diagnosticsRenderer;
    private LspDiagnostic? _shownDiagnosticTooltip;

    // Reuses GhostTextDebouncer's class/delay rather than a third
    // timer - driven by the same _ghostTextTimer tick as _documentSymbolsDebouncer above.
    // _currentHoverOffset is -1 whenever the pointer isn't currently over any text offset
    // (outside the editor, or a diagnostic is showing instead); _pendingHoverRequestOffset is
    // whichever offset HoverRequested was last raised for, compared against _currentHoverOffset in
    // OnHoverSuggestionChanged to drop a stale answer if the pointer has since moved on.
    private readonly GhostTextDebouncer _hoverDebouncer = new(TimeSpan.FromMilliseconds(400));
    private LspHover? _shownHoverSuggestion;
    private int _currentHoverOffset = -1;
    private int _pendingHoverRequestOffset = -1;

    private readonly GhostTextRenderer _ghostTextRenderer;
    private readonly GhostTextSuggestionState _ghostTextSuggestionState = new();
    private readonly GhostTextDebouncer _ghostTextDebouncer = new(TimeSpan.FromMilliseconds(400));
    private readonly GhostTextDebouncer _documentSymbolsDebouncer = new(TimeSpan.FromMilliseconds(400));
    private readonly DispatcherTimer _ghostTextTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _isApplyingGhostTextSuggestion;

    // Text pushed in from the bound view model (a file loaded, an agent proposal landing on an open
    // file) isn't typing, so it mustn't start a ghost-text agent call. specs/code-mode T24 found every
    // Code-mode result on an open file paying for one.
    private bool _isSettingSourceText;

    public bool IsGhostTextPending => _ghostTextDebouncer.IsPending;

    // TextEditorExtensions.BindableText's source-to-editor push.
    internal void SetSourceText(string text)
    {
        _isSettingSourceText = true;
        try
        {
            Text = text;
        }
        finally
        {
            _isSettingSourceText = false;
        }
    }
    private int _pendingGhostTextRequestOffset = -1;

    // Null whenever no dropdown is currently open - checked by
    // R6's ghost-text-suppression gating (OnGhostTextTimerTick/OnCodeEditorTextChanged) and by
    // OnCompletionItemsChanged to avoid stacking a second window on top of one already showing.
    private CompletionWindow? _completionWindow;
    private int _pendingCompletionRequestOffset = -1;

    // TemplatedControl resolves its default ControlTheme via StyleKeyOverride, which defaults to
    // GetType(). Without this override Avalonia looks for a theme keyed {x:Type CodeEditor} - which
    // doesn't exist - instead of reusing TextEditor's theme, so no template (and therefore nothing:
    // no background, no text view) ever gets applied to this subclass.
    protected override Type StyleKeyOverride => typeof(TextEditor);

    public string? FilePath
    {
        get => GetValue(FilePathProperty);
        set => SetValue(FilePathProperty, value);
    }

    public IReadOnlyList<DiffLine>? DiffLines
    {
        get => GetValue(DiffLinesProperty);
        set => SetValue(DiffLinesProperty, value);
    }

    public IReadOnlyList<DiffHunk>? DiffHunks
    {
        get => GetValue(DiffHunksProperty);
        set => SetValue(DiffHunksProperty, value);
    }

    public string? GhostTextSuggestion
    {
        get => GetValue(GhostTextSuggestionProperty);
        set => SetValue(GhostTextSuggestionProperty, value);
    }

    public IReadOnlyList<LspDiagnostic>? Diagnostics
    {
        get => GetValue(DiagnosticsProperty);
        set => SetValue(DiagnosticsProperty, value);
    }

    public IReadOnlyList<LspCompletionItem>? CompletionItems
    {
        get => GetValue(CompletionItemsProperty);
        set => SetValue(CompletionItemsProperty, value);
    }

    public LspPosition? CaretPosition
    {
        get => GetValue(CaretPositionProperty);
        private set => SetValue(CaretPositionProperty, value);
    }

    public LspDocumentSymbol? DocumentSymbols
    {
        get => GetValue(DocumentSymbolsProperty);
        set => SetValue(DocumentSymbolsProperty, value);
    }

    public LspHover? HoverSuggestion
    {
        get => GetValue(HoverSuggestionProperty);
        set => SetValue(HoverSuggestionProperty, value);
    }

    // Raised when the gutter's Accept/Reject button for a hunk is clicked; the host
    // (TutorialDetailControl) is the one that knows which ProposedFileChangeViewModel owns that
    // hunk's selection, so this control just forwards which DiffHunk and which action.
    public event EventHandler<DiffHunkAcceptRejectEventArgs>? DiffHunkActionRequested;

    // Raised after the debounce window elapses while the caret sits in
    // typed text - the host ViewModel is the one that knows which ILlmRunner to ask and how, so
    // this control just forwards the surrounding text and (via GhostTextSuggestion) receives the
    // answer back.
    public event EventHandler<GhostTextRequestedEventArgs>? GhostTextRequested;

    // The host ViewModel is the one that knows how to ask ILanguageServerClient
    // and what to do with the result (jump the tree selection, show a references flyout), so this
    // control just forwards where the caret was.
    public event EventHandler<CodeNavigationRequestedEventArgs>? GoToDefinitionRequested;

    public event EventHandler<CodeNavigationRequestedEventArgs>? FindReferencesRequested;

    // Raised on a trigger character or the manual-invoke shortcut -
    // same "control forwards where the caret was, host decides what to ask and sets the result
    // back via a bindable property" split GoToDefinitionRequested/GhostTextRequested already use,
    // rather than giving CodeEditor its own ILanguageServerSessionManager dependency (Controls/ in
    // this codebase never reach into DI directly - only Views' code-behind does).
    public event EventHandler<CompletionRequestedEventArgs>? CompletionRequested;

    // Raised once when FilePath is first set (a fresh tab's initial
    // load) and again after every settled edit (same 400ms debounce window as GhostTextRequested,
    // reusing GhostTextDebouncer rather than a second timer). No payload - the host ViewModel
    // already knows which file this editor is showing.
    public event EventHandler? DocumentSymbolsRequested;

    // The host ViewModel is the one that knows how to ask
    // ILanguageServerSessionManager.GetHoverAsync and sets the answer back via HoverSuggestion -
    // same "control forwards where the pointer was, host decides what to ask" split every other
    // request-response event on this control already uses.
    public event EventHandler<HoverRequestedEventArgs>? HoverRequested;

    static CodeEditor()
    {
        FilePathProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor.ApplyGrammarForFilePath());
        FilePathProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor.DocumentSymbolsRequested?.Invoke(editor, EventArgs.Empty));
        DiffLinesProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor._diffBackgroundRenderer.UpdateDiffLines(editor.DiffLines));
        DiffHunksProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor._diffHunkGutterMargin.UpdateHunks(editor.DiffHunks));
        GhostTextSuggestionProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor.OnGhostTextSuggestionChanged());
        DiagnosticsProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor._diagnosticsRenderer.UpdateDiagnostics(editor.Diagnostics));
        CompletionItemsProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor.OnCompletionItemsChanged());
        HoverSuggestionProperty.Changed.AddClassHandler<CodeEditor>((editor, _) => editor.OnHoverSuggestionChanged());
    }

    public CodeEditor()
    {
        ShowLineNumbers = true;
        FontFamily = new FontFamily("Cascadia Mono,Consolas,monospace");
        FontSize = 14;

        // UX pass: a low-alpha neutral gray reads correctly against both the light and dark
        // TextMate backgrounds applied below, so this doesn't need the same TryGetThemeColor
        // lookup those use.
        Options.HighlightCurrentLine = true;
        TextArea.TextView.CurrentLineBackground = new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80));

        _textMateInstallation = this.InstallTextMate(RegistryOptions);
        _bracketHighlightRenderer = new BracketHighlightRenderer(TextArea.TextView);
        TextArea.Caret.PositionChanged += (_, _) =>
        {
            _bracketHighlightRenderer.UpdateHighlight(Document, CaretOffset);
            CaretPosition = ToLspPosition(CaretOffset);
        };

        _diffBackgroundRenderer = new DiffBackgroundRenderer(TextArea.TextView);

        _diffHunkGutterMargin = new DiffHunkGutterMargin();
        _diffHunkGutterMargin.HunkActionRequested += (_, e) => DiffHunkActionRequested?.Invoke(this, e);
        TextArea.LeftMargins.Add(_diffHunkGutterMargin);

        _ghostTextRenderer = new GhostTextRenderer(TextArea.TextView);
        _ghostTextTimer.Tick += (_, _) =>
        {
            OnDocumentSymbolsTimerTick();
            OnHoverTimerTick();
            OnGhostTextTimerTick();
        };
        _ghostTextTimer.Start();
        TextChanged += (_, _) => OnCodeEditorTextChanged();

        _diagnosticsRenderer = new DiagnosticsRenderer(TextArea.TextView);
        PointerMoved += OnPointerMovedForHover;
        PointerExited += (_, _) =>
        {
            HideDiagnosticTooltip();
            HideHoverTooltip();
            _hoverDebouncer.Cancel();
            _currentHoverOffset = -1;
        };
        KeyDown += OnCodeEditorKeyDownForNavigation;

        // TextEntered fires once per inserted character, after
        // it's already in the document - CaretOffset below is already past the typed ".".
        TextArea.TextEntered += OnTextAreaTextEntered;

        // Tunnel runs top-down before TextArea's own OnKeyDown override (which unconditionally
        // handles Tab when Options.AcceptsTab is set) reaches it, so this gets first look at Tab
        // while a suggestion is showing; handledEventsToo isn't needed here since we're the ones
        // marking it handled, not reacting to someone else having done so.
        TextArea.AddHandler(KeyDownEvent, OnTextAreaKeyDown, RoutingStrategies.Tunnel);

        // AvaloniaEdit.TextMate only recolors syntax - it never touches the editor's own
        // Background/Foreground, so without this the DarkPlus theme's light foreground text is drawn
        // on whatever background the app's current Fluent theme happens to default to (invisible
        // against a light background). InstallTextMate already applied the theme once by the time it
        // returns (its constructor calls SetTheme before we could ever subscribe to AppliedTheme), so
        // apply the colors directly here instead of relying on that event.
        if (_textMateInstallation.TryGetThemeColor("editor.background", out var background) && Color.TryParse(background, out var backgroundColor))
        {
            Background = new SolidColorBrush(backgroundColor);
        }

        if (_textMateInstallation.TryGetThemeColor("editor.foreground", out var foreground) && Color.TryParse(foreground, out var foregroundColor))
        {
            Foreground = new SolidColorBrush(foregroundColor);
        }
    }

    private void ApplyGrammarForFilePath()
    {
        var extension = string.IsNullOrEmpty(FilePath) ? null : Path.GetExtension(FilePath);
        var language = string.IsNullOrEmpty(extension) ? null : RegistryOptions.GetLanguageByExtension(extension);

        _textMateInstallation.SetGrammar(language is null ? null : RegistryOptions.GetScopeByLanguageId(language.Id));
    }

    // Any edit (including the one GhostTextRequested's own debounce window is about to react to)
    // invalidates whatever's currently showing - a suggestion only ever applies to the exact text
    // it was computed against - and restarts the debounce window. The suggestion just accepted via
    // Tab (below) also raises this event, which would otherwise immediately dismiss what was just
    // inserted; _isApplyingGhostTextSuggestion skips that one case.
    private void OnCodeEditorTextChanged()
    {
        if (_isApplyingGhostTextSuggestion)
        {
            return;
        }

        DismissGhostTextSuggestion();
        if (_isSettingSourceText)
        {
            _ghostTextDebouncer.Cancel();
        }
        else
        {
            _ghostTextDebouncer.NotifyInput(DateTimeOffset.UtcNow);
        }

        _documentSymbolsDebouncer.NotifyInput(DateTimeOffset.UtcNow);
    }

    private void OnDocumentSymbolsTimerTick()
    {
        if (_documentSymbolsDebouncer.ShouldFire(DateTimeOffset.UtcNow))
        {
            DocumentSymbolsRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnGhostTextTimerTick()
    {
        if (!_ghostTextDebouncer.ShouldFire(DateTimeOffset.UtcNow))
        {
            return;
        }

        // A completion dropdown already answers "what goes
        // here" with a server-verified list - don't also fire off a competing LLM guess underneath it.
        if (IsReadOnly || Document is null || GhostTextRequested is null || _completionWindow is not null)
        {
            return;
        }

        var caretOffset = CaretOffset;
        var text = Document.Text;

        // A short window around the caret, not the whole file - this runs on essentially
        // every keystroke-adjacent pause, so the prompt needs to stay cheap regardless of file size.
        const int maxBeforeLength = 4000;
        const int maxAfterLength = 1000;

        var textBeforeCaret = text[..caretOffset];
        if (textBeforeCaret.Length > maxBeforeLength)
        {
            textBeforeCaret = textBeforeCaret[^maxBeforeLength..];
        }

        var textAfterCaret = text[caretOffset..];
        if (textAfterCaret.Length > maxAfterLength)
        {
            textAfterCaret = textAfterCaret[..maxAfterLength];
        }

        _pendingGhostTextRequestOffset = caretOffset;
        GhostTextRequested.Invoke(this, new GhostTextRequestedEventArgs(textBeforeCaret, textAfterCaret));
    }

    // The host ViewModel set GhostTextSuggestion in response to the GhostTextRequested this control
    // raised earlier - but that was an async round trip, so the caret may have moved on by now. If
    // it has, this is stale and gets dropped rather than popping up a suggestion for text the user
    // isn't at anymore.
    private void OnGhostTextSuggestionChanged()
    {
        var suggestion = GhostTextSuggestion;
        if (string.IsNullOrEmpty(suggestion) || _pendingGhostTextRequestOffset != CaretOffset)
        {
            return;
        }

        _ghostTextSuggestionState.Show(_pendingGhostTextRequestOffset, suggestion);
        _ghostTextRenderer.UpdateSuggestion(_pendingGhostTextRequestOffset, suggestion);
    }

    private void OnTextAreaKeyDown(object? sender, KeyEventArgs e)
    {
        // Manual invoke works at any caret position, suggestion-showing or not - checked
        // ahead of the ghost-text-only logic below rather than folded into it.
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            TriggerCompletion();
            return;
        }

        if (!_ghostTextSuggestionState.HasSuggestion)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            DismissGhostTextSuggestion();
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Tab)
        {
            return;
        }

        var insertText = _ghostTextSuggestionState.Accept(CaretOffset);
        if (insertText is null)
        {
            return;
        }

        _isApplyingGhostTextSuggestion = true;
        try
        {
            var insertOffset = CaretOffset;
            Document!.Insert(insertOffset, insertText);
            CaretOffset = insertOffset + insertText.Length;
        }
        finally
        {
            _isApplyingGhostTextSuggestion = false;
        }

        _ghostTextRenderer.Clear();
        e.Handled = true;
    }

    private void DismissGhostTextSuggestion()
    {
        _ghostTextSuggestionState.Dismiss();
        _ghostTextRenderer.Clear();
        _ghostTextDebouncer.Cancel();
    }

    // The shared trigger character across C#, Python, and TypeScript/JavaScript/JSX (design
    // decision in specs/editor-autocomplete/design.md - not per-server triggerCharacters for v1).
    private void OnTextAreaTextEntered(object? sender, TextInputEventArgs e)
    {
        if (e.Text == ".")
        {
            TriggerCompletion();
        }
    }

    // Requests completions exactly once per trigger - CompletionRequested's subscriber sets
    // CompletionItems back once the (async, host-owned) lookup resolves; narrowing as the user
    // keeps typing is CompletionList's own built-in filtering, not a re-request here.
    private void TriggerCompletion()
    {
        if (Document is null || CompletionRequested is null)
        {
            return;
        }

        var offset = CaretOffset;
        _pendingCompletionRequestOffset = offset;
        CompletionRequested.Invoke(this, new CompletionRequestedEventArgs(ToLspPosition(offset)));
    }

    // Mirrors OnGhostTextSuggestionChanged's staleness check: the round trip to the host is async,
    // so the caret may have moved on by the time CompletionItems actually arrives.
    private void OnCompletionItemsChanged()
    {
        var items = CompletionItems;
        if (items is null || items.Count == 0 || _pendingCompletionRequestOffset != CaretOffset || Document is null)
        {
            return;
        }

        ShowCompletionWindow(items);
    }

    private void ShowCompletionWindow(IReadOnlyList<LspCompletionItem> items)
    {
        // The dropdown is server-verified and takes precedence - whatever ghost-text
        // suggestion (a guess) was showing disappears the instant this one opens.
        DismissGhostTextSuggestion();

        var window = new CompletionWindow(TextArea);
        foreach (var item in items)
        {
            window.CompletionList.CompletionData.Add(new CodeEditorCompletionData(item));
        }

        window.Closed += (_, _) => _completionWindow = null;
        _completionWindow = window;
        window.Show();
    }

    // GetPositionFromPoint (inherited from TextEditor) already translates a
    // point relative to this control into document coordinates, scroll offset included - no manual
    // ScrollOffset adjustment needed here.
    // A diagnostic at the hovered position always wins over hover
    // text (DiagnosticsRenderer doesn't itself hook TextView.PointerHovered - this handler is the
    // one place both tooltip sources are reconciled).
    private void OnPointerMovedForHover(object? sender, PointerEventArgs e)
    {
        if (Document is null || GetPositionFromPoint(e.GetPosition(this)) is not { } position)
        {
            HideDiagnosticTooltip();
            HideHoverTooltip();
            _hoverDebouncer.Cancel();
            _currentHoverOffset = -1;
            return;
        }

        var offset = Document.GetOffset(position.Location);
        var diagnostic = _diagnosticsRenderer.FindAt(Document, offset);
        if (diagnostic is not null)
        {
            HideHoverTooltip();
            _hoverDebouncer.Cancel();
            _currentHoverOffset = -1;
            ShowDiagnosticTooltip(diagnostic);
            return;
        }

        HideDiagnosticTooltip();

        if (offset != _currentHoverOffset)
        {
            // The previously-shown hover tooltip (if any) belonged to the old position.
            HideHoverTooltip();
            _currentHoverOffset = offset;
            _hoverDebouncer.NotifyInput(DateTimeOffset.UtcNow);
        }
    }

    private void ShowDiagnosticTooltip(LspDiagnostic diagnostic)
    {
        if (diagnostic.Equals(_shownDiagnosticTooltip))
        {
            return;
        }

        _shownDiagnosticTooltip = diagnostic;

        // Forcing a close/reopen (rather than just updating Tip while a tooltip is already shown)
        // guarantees the new message actually (re)displays - Avalonia's own hover-delay behavior
        // doesn't reliably refresh on content changes alone.
        ToolTip.SetIsOpen(this, false);
        ToolTip.SetTip(this, diagnostic.Message);
        ToolTip.SetIsOpen(this, true);
    }

    private void HideDiagnosticTooltip()
    {
        if (_shownDiagnosticTooltip is null)
        {
            return;
        }

        _shownDiagnosticTooltip = null;
        ToolTip.SetIsOpen(this, false);
    }

    private void OnHoverTimerTick()
    {
        if (!_hoverDebouncer.ShouldFire(DateTimeOffset.UtcNow))
        {
            return;
        }

        if (Document is null || HoverRequested is null || _currentHoverOffset < 0)
        {
            return;
        }

        _pendingHoverRequestOffset = _currentHoverOffset;
        HoverRequested.Invoke(this, new HoverRequestedEventArgs(ToLspPosition(_currentHoverOffset)));
    }

    // Mirrors OnGhostTextSuggestionChanged's/OnCompletionItemsChanged's staleness check: the round
    // trip to the host is async, so the pointer may have moved on by the time HoverSuggestion
    // actually arrives.
    private void OnHoverSuggestionChanged()
    {
        if (HoverSuggestion is not { } hover || _pendingHoverRequestOffset != _currentHoverOffset)
        {
            return;
        }

        ShowHoverTooltip(hover);
    }

    private void ShowHoverTooltip(LspHover hover)
    {
        if (hover.Equals(_shownHoverSuggestion))
        {
            return;
        }

        _shownHoverSuggestion = hover;

        ToolTip.SetIsOpen(this, false);
        ToolTip.SetTip(this, ToPlainHoverText(hover.Contents));
        ToolTip.SetIsOpen(this, true);
    }

    // Language servers send hover text as Markdown, usually with the signature in a ```lang fence.
    // This tooltip shows plain text, so the fence lines themselves are dropped rather than shown.
    internal static string ToPlainHoverText(string markdown) =>
        string.Join('\n', markdown.ReplaceLineEndings("\n").Split('\n').Where(line => !line.TrimStart().StartsWith("```", StringComparison.Ordinal))).Trim();

    private void HideHoverTooltip()
    {
        if (_shownHoverSuggestion is null)
        {
            return;
        }

        _shownHoverSuggestion = null;
        ToolTip.SetIsOpen(this, false);
    }

    // F12 (go to definition) / Shift+F12 (find references) - the same keybinds
    // most LSP-backed editors (VS Code, Visual Studio) already use for these, so no settings/
    // customization is needed for day one.
    private void OnCodeEditorKeyDownForNavigation(object? sender, KeyEventArgs e)
    {
        if (Document is null || e.Key != Key.F12)
        {
            return;
        }

        var position = ToLspPosition(CaretOffset);

        if (e.KeyModifiers == KeyModifiers.Shift)
        {
            FindReferencesRequested?.Invoke(this, new CodeNavigationRequestedEventArgs(position));
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.None)
        {
            GoToDefinitionRequested?.Invoke(this, new CodeNavigationRequestedEventArgs(position));
            e.Handled = true;
        }
    }

    private LspPosition ToLspPosition(int offset)
    {
        var location = Document!.GetLocation(offset);
        return new LspPosition(location.Line - 1, location.Column - 1);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _ghostTextTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }
}
