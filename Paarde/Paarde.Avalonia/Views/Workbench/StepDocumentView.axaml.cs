using Avalonia.Controls;
using FluentAvalonia.UI.Controls;

namespace Paarde.Avalonia.Views.Workbench;

public partial class StepDocumentView : UserControl
{
    public StepDocumentView() => InitializeComponent();

    // The flow's navigation frame; ShellView hands it to the navigation service.
    public Frame Frame => NavigationFrame;
}
