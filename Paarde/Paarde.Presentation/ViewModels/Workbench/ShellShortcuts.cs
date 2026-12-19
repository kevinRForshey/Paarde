namespace Paarde.Presentation.ViewModels.Workbench;

[Flags]
public enum ShellModifiers
{
    None = 0,
    Control = 1,
    Shift = 2,
    Alt = 4,
}

// One shell-wide gesture. Key uses Avalonia's Key names ("P", "D0", "F12", "Left"); each front end
// maps it to its own key type. Display is what tooltips and the palette show.
public sealed record ShellShortcut(string CommandId, string Key, ShellModifiers Modifiers, string Display);

// specs/tool-window-shell R5.8: every shell-wide gesture in one list, so front ends register
// from it and tests can check there are no clashes. Alt+1…5 stay on the steps, so tool windows use
// Alt+0 and Alt+6…9 (design §1.1). Page-local gestures (the SpecTodo editor's Alt+Up/Down, F2, …)
// and the DevTools gesture (Ctrl+Shift+F12, debug builds only) aren't listed.
public static class ShellShortcuts
{
    public const string QuickOpen = "quickOpen";
    public const string CommandPalette = "commandPalette";
    public const string GoToSymbol = "goToSymbol";
    public const string NextStep = "flow.next";
    public const string PreviousStep = "flow.previous";
    public const string RunPrimary = "flow.runPrimary";

    // specs/code-mode R1.4.
    public const string ToggleWorkMode = "workMode.toggle";

    // "step.1" … "step.5": Project … Save, in FlowRailViewModel.Steps order.
    public static string Step(int number) => $"step.{number}";

    // "toolWindow.flow", "toolWindow.terminal", …
    public static string ToolWindow(string id) => $"toolWindow.{id}";

    public static IReadOnlyList<ShellShortcut> All { get; } =
    [
        new(QuickOpen, "P", ShellModifiers.Control, "Ctrl+P"),
        new(CommandPalette, "P", ShellModifiers.Control | ShellModifiers.Shift, "Ctrl+Shift+P"),
        new(GoToSymbol, "O", ShellModifiers.Control | ShellModifiers.Shift, "Ctrl+Shift+O"),
        new(NextStep, "Right", ShellModifiers.Control | ShellModifiers.Alt, "Ctrl+Alt+Right"),
        new(PreviousStep, "Left", ShellModifiers.Control | ShellModifiers.Alt, "Ctrl+Alt+Left"),
        new(RunPrimary, "Enter", ShellModifiers.Control, "Ctrl+Enter"),
        new(ToggleWorkMode, "M", ShellModifiers.Control | ShellModifiers.Shift, "Ctrl+Shift+M"),
        new(Step(1), "D1", ShellModifiers.Alt, "Alt+1"),
        new(Step(2), "D2", ShellModifiers.Alt, "Alt+2"),
        new(Step(3), "D3", ShellModifiers.Alt, "Alt+3"),
        new(Step(4), "D4", ShellModifiers.Alt, "Alt+4"),
        new(Step(5), "D5", ShellModifiers.Alt, "Alt+5"),
        new(ToolWindow(ToolWindowCatalog.Flow), "D0", ShellModifiers.Alt, "Alt+0"),
        new(ToolWindow(ToolWindowCatalog.Project), "D6", ShellModifiers.Alt, "Alt+6"),
        new(ToolWindow(ToolWindowCatalog.Specs), "D7", ShellModifiers.Alt, "Alt+7"),
        new(ToolWindow(ToolWindowCatalog.Git), "D8", ShellModifiers.Alt, "Alt+8"),
        new(ToolWindow(ToolWindowCatalog.Problems), "D9", ShellModifiers.Alt, "Alt+9"),
        new(ToolWindow(ToolWindowCatalog.Terminal), "F12", ShellModifiers.Alt, "Alt+F12"),
    ];
}
