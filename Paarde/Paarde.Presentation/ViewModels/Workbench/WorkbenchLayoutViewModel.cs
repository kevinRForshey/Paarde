using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R2.3, R3.2, R3.3, R4.4: which tool window is open on each side and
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
    private bool _restoring;

    public WorkbenchLayoutViewModel(ILocalSettingsService settings, IUiDispatcher dispatcher, IServiceProvider services)
        : this(settings, dispatcher, type => services.GetService(type)
            ?? throw new InvalidOperationException($"{type.Name} isn't registered."),
            // Looked up when used: the documents depend on the flow, which is built after this.
            () => services.GetService(typeof(IWorkbenchDocuments)) as IWorkbenchDocuments)
    {
    }

    public WorkbenchLayoutViewModel(ILocalSettingsService settings, IUiDispatcher dispatcher, Func<Type, object> resolve,
        Func<IWorkbenchDocuments?>? documents = null)
    {
        _settings = settings;
        _documents = documents ?? (() => null);
        _saveTimer = dispatcher.CreateTimer(SaveDelay, OnSaveTimerTick);

        Windows = ToolWindowCatalog.All.Select(d => new ToolWindowViewModel(d, resolve, Toggle)).ToList();
        _byId = Windows.ToDictionary(w => w.Id);
        LeftTop = Windows.Where(w => w.Descriptor.Side == ToolWindowSide.Left).ToList();
        LeftBottom = Windows.Where(w => w.Descriptor.Side == ToolWindowSide.Bottom).ToList();
        RightStrip = Windows.Where(w => w.Descriptor.Side == ToolWindowSide.Right).ToList();

        _ = RestoreAsync();
    }

    public IReadOnlyList<ToolWindowViewModel> Windows { get; }

    // Strip contents, in catalog order.
    public IReadOnlyList<ToolWindowViewModel> LeftTop { get; }

    public IReadOnlyList<ToolWindowViewModel> LeftBottom { get; }

    public IReadOnlyList<ToolWindowViewModel> RightStrip { get; }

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

        SetSide(window.Descriptor.Side, window);
    }

    public void Toggle(string id)
    {
        if (Find(id) is not { } window || OpenedAsTab(window))
        {
            return;
        }

        if (window.IsOpen)
        {
            Hide(window.Descriptor.Side);
        }
        else
        {
            Open(id);
        }
    }

    public void Hide(ToolWindowSide side) => SetSide(side, null);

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

    // Writes now (used by the timer, by the one-time migration and by tests).
    public async Task SaveAsync()
    {
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Left, Left?.Id ?? string.Empty);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Right, Right?.Id ?? string.Empty);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.Bottom, Bottom?.Id ?? string.Empty);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.LastBottom, LastBottomId);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.LeftWidth, LeftWidth);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.RightWidth, RightWidth);
        await _settings.SaveSettingAsync(ShellLayoutSettingsKeys.BottomHeight, BottomHeight);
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
        }
        finally
        {
            _restoring = false;
        }

        if (migrate)
        {
            await SaveAsync();
        }
    }

    // A saved id that no longer exists, or now docks elsewhere, leaves the side closed.
    private void OpenSaved(string? id, ToolWindowSide side)
    {
        // A tab-opening window saved by an older build isn't restored as a side window.
        if (id is not null && IsOnSide(id, side) && !_byId[id].Descriptor.OpensAsTab)
        {
            SetSide(side, _byId[id]);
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
