namespace Hermes.App.Views.Dialogs;

/// <summary>A button of a message dialog.</summary>
/// <param name="Label">Button text.</param>
/// <param name="Id">Returned as the dialog's result when the button is clicked.</param>
/// <param name="Class">Style class of the button (<c>accent</c>, <c>danger</c>), or empty.</param>
public sealed record DialogButton(string Label, string Id, string Class);
