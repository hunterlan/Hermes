namespace Hermes.App.ViewModels;

/// <summary>A tab's edits that were copied into its model and are being written.</summary>
/// <param name="Undo">Puts the model back as it was, for when the write fails.</param>
/// <param name="MarkSaved">Remembers what was written as the saved version, for a tab that tracks more than its snapshot.</param>
public sealed record AppliedEdits(Action Undo, Action? MarkSaved = null);
