using System.Windows.Input;

namespace Paarde.Presentation.ViewModels;

// One choice under the Test step's "Other options".
public sealed record FlowOption(string Label, string Description, ICommand Command);
