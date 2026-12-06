using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels;

// Epic 35: the guided flow's Spec and Test steps prefill the request through IPromptLauncher; the
// Build step shows RequestSummaryTitle/Items (the plain-language version) instead of the prompt.
public partial class PromptViewModel : IPromptLauncher
{
    [ObservableProperty]
    private string? requestSummaryTitle;

    public ObservableCollection<string> RequestSummaryItems { get; } = new();

    public void SetRequestSummary(string? title, IReadOnlyList<string>? items)
    {
        RequestSummaryItems.Clear();
        foreach (var item in items ?? [])
        {
            RequestSummaryItems.Add(item);
        }

        RequestSummaryTitle = title;
    }
}
