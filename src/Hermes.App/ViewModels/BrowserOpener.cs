namespace Hermes.App.ViewModels;

/// <summary>Opens a URL in the system browser; the result is false when none could be launched.</summary>
public delegate Task<bool> BrowserOpener(Uri uri);
