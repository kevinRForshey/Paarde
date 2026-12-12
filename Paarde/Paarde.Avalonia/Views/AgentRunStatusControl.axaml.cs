using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// specs/ease-of-use T20: the run status shared by the Spec step's drafting cards, the Build step's
// running card and the quick run card.
public partial class AgentRunStatusControl : UserControl
{
    // On the Build step the agent's answer is the content once the run ends (No changes), so the
    // output opens by itself then.
    public static readonly StyledProperty<bool> ShowOutputWhenIdleProperty =
        AvaloniaProperty.Register<AgentRunStatusControl, bool>(nameof(ShowOutputWhenIdle));

    public static readonly StyledProperty<PromptViewModel?> RunProperty =
        AvaloniaProperty.Register<AgentRunStatusControl, PromptViewModel?>(nameof(Run));

    private PromptViewModel? _prompt;

    public AgentRunStatusControl()
    {
        InitializeComponent();
        var root = this.FindControl<StackPanel>("Root")!;
        root.DataContext = null;
        var output = this.FindControl<TextBox>("Output")!;
        var toggle = this.FindControl<ToggleButton>("OutputToggle")!;
        output.TextChanged += (_, _) => output.CaretIndex = output.Text?.Length ?? 0;
        toggle.IsCheckedChanged += (_, _) => toggle.Content = toggle.IsChecked == true ? "Hide output" : "Show output";
        DetachedFromVisualTree += (_, _) => Watch(null);
        AttachedToVisualTree += (_, _) => Watch(Run);
    }

    public PromptViewModel? Run
    {
        get => GetValue(RunProperty);
        set => SetValue(RunProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RunProperty)
        {
            this.FindControl<StackPanel>("Root")!.DataContext = Run;
            Watch(Run);
        }
    }

    public bool ShowOutputWhenIdle
    {
        get => GetValue(ShowOutputWhenIdleProperty);
        set => SetValue(ShowOutputWhenIdleProperty, value);
    }

    private void Watch(PromptViewModel? prompt)
    {
        if (ReferenceEquals(prompt, _prompt))
        {
            return;
        }

        if (_prompt is not null)
        {
            _prompt.PropertyChanged -= OnPromptChanged;
        }

        _prompt = prompt;
        if (_prompt is not null)
        {
            _prompt.PropertyChanged += OnPromptChanged;
        }

        UpdateOutput();
    }

    private void OnPromptChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PromptViewModel.IsRunning))
        {
            UpdateOutput();
        }
    }

    private void UpdateOutput()
    {
        var toggle = this.FindControl<ToggleButton>("OutputToggle")!;
        toggle.IsChecked = ShowOutputWhenIdle && _prompt is { IsRunning: false };
    }
}
