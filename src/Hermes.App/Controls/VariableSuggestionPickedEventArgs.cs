using Hermes.Core.Variables;

namespace Hermes.App.Controls;

/// <summary>A row of the suggestion list was clicked.</summary>
public sealed class VariableSuggestionPickedEventArgs(VariableSuggestion suggestion) : EventArgs
{
    public VariableSuggestion Suggestion { get; } = suggestion;
}
