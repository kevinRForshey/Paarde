using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/tool-window-shell R2.3, R3.2, R3.3, R4.4: which tool window is open on each side and
// how big each side is. One open window per side is enforced here, not in the views.
public sealed partial class WorkbenchLayoutViewModel : ObservableObject
{
    public const double MinLeftWidth = 180;
    public const double MaxLeftWidth = 600;
    public const double MinRightWidth = 220;
    public const double MaxRightWidth = 700;
    public const double MinBottomHeight = 120;
    public const double MaxBottomShare = 0.6;

    // R3.2: a splitter drag would otherwise write settings on every pixel.
    public static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

    private readonly ILocalSettingsService _settings;
    private readonly IUiTimer _saveTimer;
    private readonly Dictionary<string, ToolWindowViewModel> _byId;
    private readonly Func<IWorkbenchDocuments?> _documents;
    private readonly IWorkModeService? _workMode;
    private readonly IReadOnlyList<ToolWindowViewModel> _leftTopAll;
    private bool _restoring;

    // specs/code-mode T7 (R4.4): each mode's layout, read once at start-up so a switch never waits
    // on settings (NFR-2). Null until the restore has read them.
    private Dictionary<WorkMode, LayoutProfile>? _profiles;

    // The mode whose layout is showing, and a switch that arrived during a splitter drag.
    private WorkMode _shown = WorkMode.Spec;
    private bool _resizing;

    public WorkbenchLayoutViewModel(ILocalSettingsService settings, IUiDispatcher dispatcher, IServiceProvider services)
        : this(settings, dispatcher, type => services.GetService(type)
            ?? throw new InvalidOperationException($"{type.Name} isn't registered."),
            // Looked up when used: the documents depend on the flow, which is built after this.
            () => services.GetService(typeof(IWorkbenchDocuments)) as IWorkbenchDocuments,
            services.GetService(typeof(IWorkModeService)) as IWorkModeService)
    {
    }

    public WorkbenchLayoutViewModel(ILocalSettingsService settings, IUiDispatcher dispatcher, Func<Type, object> resolve,
        Func<IWorkbenchDocuments?>? documents = null, IWorkModeService? workMode = null)
    {
        _settings = settings;
        _documents = documents ?? (() => null);
        _workMode = workMode;
        _saveTimer = dispatcher.CreateTimer(SaveDelay, OnSaveTimerTick);
        HideBottomCommand = new RelayCommand(() => Hide(ToolWindowSide.Bottom));

        Windows = ToolWindowCatalog.All.Select(d => new ToolWindowViewModel(d, resolve, Toggle)).ToList();
        _byId = Windows.ToDictionary(w => w.Id);
        _leftTopAll = Windows.Where(w => w.Descriptor.Side == ToolWindowSide.Left).ToList();
        LeftBottom = Windows.Where(w => w.Descriptor.Side == ToolWindowSide.Bottom).ToList();
        RightStrip = Windows.Where(w => w.Descriptor.Side == ToolWindowSide.Right).ToList();

        if (workMode is not null)
        {
            _shown = workMode.Current;
            workMode.ModeChanged += (_, e) => OnModeChanged(e.NewMode);
        }

        _ = RestoreAsync();
    }

    public IReadOnlyList<ToolWindowViewModel> Windows { get; }

    // Strip contents, in catalog order. Code mode leaves Flow out (R4.3).
    public IReadOnlyList<ToolWindowViewModel> LeftTop => _shown == WorkMode.Code
        ? _leftTopAll.Where(w => IsAvailable(w.Id)).ToList()
        : _leftTopAll;

    public IReadOnlyList<ToolWindowViewModel> LeftBottom { get; }

    public IReadOnlyList<ToolWindowViewModel> RightStrip { get; }

    // specs/code-mode T7 (R4.3): the Flow window is Spec mode's.
    public bool IsAvailable(string id) => _shown != WorkMode.Code || id != ToolWindowCatalog.Flow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeftOpen))]
    private ToolWindowViewModel? left;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRightOpen))]
    private ToolWindowViewModel? right;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBottomOpen))]
    private ToolWindowViewModel? bottom;

    // The bottom window that comes back when the panel is shown without naming one.
    [ObservableProperty]
    private string lastBottomId = ToolWindowCatalog.Run;

    [ObservableProperty]
    private double leftWidth = 280;

    [ObservableProperty]
    private double rightWidth = 340;

    [ObservableProperty]
    private double bottomHeight = 240;

    // Set by the view so the bottom panel can't take more than 60% of the window (R3.2).
    [ObservableProperty]
    private double windowHeight;

    public bool IsLeftOpen => Left is not null;

    public bool IsRightOpen => Right is not null;

    public bool IsBottomOpen => Bottom is not null;

    public ToolWindowViewModel? Find(string id) => _byId.GetValueOrDefault(id);

    public ToolWindowViewModel? OpenOn(ToolWindowSide side) => side switch
    {
        ToolWindowSide.Left => Left,
        ToolWindowSide.Right => Right,
        _ => Bottom,
    };

    // Opens id on its side, closing whatever was open there (R2.3). Unknown ids are ignored.
    public void Open(string id)
    {
        if (Find(id) is not { } window || OpenedAsTab(window))
        {
            return;
        }

        // R4.6: asking for Flow in Code mode (Alt+0, the palette) goes back to Spec mode first.
        if (!IsAvailable(id))
        {
            _workMode?.Set(WorkMode.Spec);
        }

        SetSide(window.Descriptor.Side, window);
    }

    public void Toggle(string id)
    {
        if (Find(id) is not { } window || OpenedAsTab(window))
        {
            return;
        }

        if (window.IsOpen && IsAvailable(id))
        {
            Hide(window.Descriptor.Side);
        }
        else
        {
            Open(id);
        }
    }

    public void Hide(ToolWindowSide side) => SetSide(side, null);

    // The bottom panel's hide button. It is bound here rather than to Bottom.ToggleCommand, which is
    // null for a moment each time the panel closes (Code mode's layout closes it) and logged a binding
    // error (specs/code-mode T26).
    public IRelayCommand HideBottomCommand { get; }

    // A tab-opening icon opens (or selects) its page's tab. Without a documents host it docks
    // like any other window.
    private bool OpenedAsTab(ToolWindowViewModel window)
    {
        if (!window.Descriptor.OpensAsTab || _documents() is not { } documents)
        {
            return false;
        }

        documents.OpenToolPage(window.Descriptor.ContentViewModel);
        return true;
    }

    // Shows the bottom panel on the window it last had.
    public void ShowBottom() => Open(LastBottomId);

    // Also set directly (the dock's ActiveTabKey while the panel is closed), so it saves itself.
    partial void OnLastBottomIdChanged(string value) => ScheduleSave();

    private void SetSide(ToolWindowSide side, ToolWindowViewModel? window)
    {
        var current = OpenOn(side);
        if (ReferenceEquals(current, window))
        {
            return;
        }

        if (current is not null)
        {
            current.IsOpen = false;
        }

        switch (side)
        {
            case ToolWindowSide.Left:
                Left = window;
                break;
            case ToolWindowSide.Right:
                Right = window;
                break;
            default:
                Bottom = window;
                if (window is not null)
                {
                    LastBottomId = window.Id;
                }

                break;
        }

        if (window is not null)
        {
            window.IsOpen = true;
        }

        ScheduleSave();
    }

    partial void OnLeftWidthChanged(double value)
    {
        var clamped = Math.Clamp(value, MinLeftWidth, MaxLeftWidth);
        if (clamped != value)
        {
            LeftWidth = clamped;
            return;
        }

        ScheduleSave();
    }

    partial void OnRightWidthChanged(double value)
    {
        var clamped = Math.Clamp(value, MinRightWidth, MaxRightWidth);
        if (clamped != value)
        {
            RightWidth = clamped;
            return;
        }

        ScheduleSave();
    }

    partial void OnBottomHeightChanged(double value)
    {
        var clamped = Math.Clamp(value, MinBottomHeight, MaxBottomHeight);
        if (clamped != value)
        {
            BottomHeight = clamped;
            return;
        }

        ScheduleSave();
    }

    // Shrinking the window shrinks the panel with it, but only in memory: the saved height is the
    // user's choice and comes back on a taller window.
    partial void OnWindowHeightChanged(double value)
    {
        if (BottomHeight > MaxBottomHeight)
        {
            BottomHeight = MaxBottomHeight;
        }
    }

    private double MaxBottomHeight => WindowHeight > 0 ? Math.Max(MinBottomHeight, WindowHeight * MaxBottomShare) : double.MaxValue;

    private void ScheduleSave()
    {
        if (_restoring)
        {
            return;
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void OnSaveTimerTick()
    {
        _saveTimer.Stop();
        _ = SaveAsync();
    }

    // Writes now (used by the timer, by the one-time migration and by tests): the showing mode's
    // layout, under its own keys.
    public Task SaveAsync() => SaveAsync(_shown, Capture());

    private async Task SaveAsync(WorkMode mode, LayoutProfile profile)
    {
        var keys = ShellLayoutSettingsKeys.For(mode);
        await _settings.SaveSettingAsync(keys.Left, profile.Left ?? string.Empty);
        await _settings.SaveSettingAsync(keys.Right, profile.Right ?? string.Empty);
        await _settings.SaveSettingAsync(keys.Bottom, profile.Bottom ?? string.Empty);
        await _settings.SaveSettingAsync(keys.LastBottom, profile.LastBottom);
        await _settings.SaveSettingAsync(keys.LeftWidth, profile.LeftWidth);
        await _settings.SaveSettingAsync(keys.RightWidth, profile.RightWidth);
        await _settings.SaveSettingAsync(keys.BottomHeight, profile.BottomHeight);
    }

    // specs/code-mode T7: the view calls these around a splitter drag. A mode switch during the
    // drag waits for it to end, so the drag's sizes land in the profile they were dragged in.
    public void BeginResize() => _resizing = true;

    public void EndResize()
    {
        _resizing = false;
        if (_workMode is not null && _workMode.Current != _shown)
        {
            OnModeChanged(_workMode.Current);
        }
    }

    private void OnModeChanged(WorkMode mode)
    {
        if (mode == _shown || _resizing)
        {
            return;
        }

        var outgoing = _shown;
        _shown = mode;
        OnPropertyChanged(nameof(LeftTop));

        // Not read yet: the restore shows whichever mode is current when it finishes.
        if (_profiles is null)
        {
            return;
        }

        var profile = Capture();
        _profiles[outgoing] = profile;
        _saveTimer.Stop();
        _ = SaveAsync(outgoing, profile);
        Apply(_profiles[mode]);
    }

    private LayoutProfile Capture() =>
        new(Left?.Id, Right?.Id, Bottom?.Id, LastBottomId, LeftWidth, RightWidth, BottomHeight);

    private void Apply(LayoutProfile profile)
    {
        var wasRestoring = _restoring;
        _restoring = true;
        try
        {
            OpenSaved(profile.Left, ToolWindowSide.Left, orClose: true);
            OpenSaved(profile.Right, ToolWindowSide.Right, orClose: true);
            LastBottomId = profile.LastBottom;
            OpenSaved(profile.Bottom, ToolWindowSide.Bottom, orClose: true);
            LeftWidth = profile.LeftWidth;
            RightWidth = profile.RightWidth;
            BottomHeight = profile.BottomHeight;
        }
        finally
        {
            _restoring = wasRestoring;
        }
    }

    private async Task RestoreAsync()
    {
        _restoring = true;
        var migrate = false;
        try
        {
            var leftId = await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Left);
            var rightId = await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Right);
            var bottomId = await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.Bottom);

            // R3.3: on first start Flow is open, so the wizard is visible from the first launch.
            OpenSaved(leftId ?? ToolWindowCatalog.Flow, ToolWindowSide.Left);
            OpenSaved(rightId, ToolWindowSide.Right);

            if (bottomId is null)
            {
                // R4.4: the old output dock's tab and expanded state carry over, once.
                migrate = true;
                var oldTab = await _settings.ReadSettingAsync<string>(WorkbenchDockSettingsKeys.ActiveTab);
                var oldExpanded = await _settings.ReadSettingAsync<bool?>(WorkbenchDockSettingsKeys.IsExpanded) ?? false;
                LastBottomId = FromDockTabKey(oldTab) ?? ToolWindowCatalog.Run;
                OpenSaved(oldExpanded ? LastBottomId : null, ToolWindowSide.Bottom);
            }
            else
            {
                LastBottomId = await _settings.ReadSettingAsync<string>(ShellLayoutSettingsKeys.LastBottom) is { } last && IsOnSide(last, ToolWindowSide.Bottom)
                    ? last
                    : ToolWindowCatalog.Run;
                OpenSaved(bottomId, ToolWindowSide.Bottom);
            }

            LeftWidth = await _settings.ReadSettingAsync<double?>(ShellLayoutSettingsKeys.LeftWidth) ?? LeftWidth;
            RightWidth = await _settings.ReadSettingAsync<double?>(ShellLayoutSettingsKeys.RightWidth) ?? RightWidth;
            BottomHeight = await _settings.ReadSettingAsync<double?>(ShellLayoutSettingsKeys.BottomHeight) ?? BottomHeight;

            var spec = Capture();
            _profiles = new()
            {
                [WorkMode.Spec] = spec,
                [WorkMode.Code] = await ReadCodeProfileAsync(spec),
            };
            if (_shown == WorkMode.Code)
            {
                Apply(_profiles[WorkMode.Code]);
            }
        }
        finally
        {
            _restoring = false;
        }

        if (migrate)
        {
            await SaveAsync(WorkMode.Spec, _profiles?[WorkMode.Spec] ?? Capture());
        }
    }

    // specs/code-mode T7 (R4.4): the first time, Project on the left, Agent on the right and
    // Terminal at the bottom, at the Spec layout's sizes.
    private async Task<LayoutProfile> ReadCodeProfileAsync(LayoutProfile spec)
    {
        var keys = ShellLayoutSettingsKeys.For(WorkMode.Code);
        var left = await _settings.ReadSettingAsync<string>(keys.Left);
        if (left is null)
        {
            return new LayoutProfile(ToolWindowCatalog.Project, ToolWindowCatalog.Assistant, ToolWindowCatalog.Terminal,
                ToolWindowCatalog.Terminal, spec.LeftWidth, spec.RightWidth, spec.BottomHeight);
        }

        var lastBottom = await _settings.ReadSettingAsync<string>(keys.LastBottom);
        return new LayoutProfile(
            left,
            await _settings.ReadSettingAsync<string>(keys.Right),
            await _settings.ReadSettingAsync<string>(keys.Bottom),
            lastBottom is not null && IsOnSide(lastBottom, ToolWindowSide.Bottom) ? lastBottom : ToolWindowCatalog.Terminal,
            await _settings.ReadSettingAsync<double?>(keys.LeftWidth) ?? spec.LeftWidth,
            await _settings.ReadSettingAsync<double?>(keys.RightWidth) ?? spec.RightWidth,
            await _settings.ReadSettingAsync<double?>(keys.BottomHeight) ?? spec.BottomHeight);
    }

    private sealed record LayoutProfile(string? Left, string? Right, string? Bottom, string LastBottom,
        double LeftWidth, double RightWidth, double BottomHeight);

    // A saved id that no longer exists, or now docks elsewhere, leaves the side closed.
    private void OpenSaved(string? id, ToolWindowSide side, bool orClose = false)
    {
        // A tab-opening window saved by an older build isn't restored as a side window, and Code
        // mode's profile never shows Flow.
        if (id is not null && IsOnSide(id, side) && !_byId[id].Descriptor.OpensAsTab && IsAvailable(id))
        {
            SetSide(side, _byId[id]);
        }
        else if (orClose)
        {
            SetSide(side, null);
        }
    }

    private bool IsOnSide(string id, ToolWindowSide side) => _byId.TryGetValue(id, out var w) && w.Descriptor.Side == side;

    // The old WorkbenchDockViewModel.ActiveTabKey values ("Build", "Run", "Problems", "Terminal").
    public static string? FromDockTabKey(string? key) => key switch
    {
        "Build" => ToolWindowCatalog.Build,
        "Run" => ToolWindowCatalog.Run,
        "Problems" => ToolWindowCatalog.Problems,
        "Terminal" => ToolWindowCatalog.Terminal,
        _ => null,
    };

    public static string ToDockTabKey(string id) => id switch
    {
        ToolWindowCatalog.Build => "Build",
        ToolWindowCatalog.Problems => "Problems",
        ToolWindowCatalog.Terminal => "Terminal",
        _ => "Run",
    };
}
