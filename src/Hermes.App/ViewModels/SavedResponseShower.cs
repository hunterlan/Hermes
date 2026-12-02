using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>
/// Puts a saved response on screen. Completes once it is shown, with true, or with false when something else took
/// the pane meanwhile (a send started, or another response was picked).
/// </summary>
public delegate Task<bool> SavedResponseShower(SavedResponse saved);
