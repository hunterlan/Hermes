namespace Hermes.Core.Models;

public sealed class AppSettings
{
    public ThemePreference Theme { get; set; } = ThemePreference.Dark;
    public ResponseLayout Layout { get; set; } = ResponseLayout.Vertical;

    /// <summary>0 = no timeout.</summary>
    public int RequestTimeoutMs { get; set; }
    public bool VerifySsl { get; set; } = true;
    public bool FollowRedirects { get; set; } = true;

    /// <summary>Reading a response stops at this size and it is shown as truncated. See <see cref="ResponseSizeLimit"/> for the range.</summary>
    public int MaxResponseSizeMb { get; set; } = ResponseSizeLimit.DefaultMb;

    /// <summary>Responses bigger than this are shown raw, without highlighting.</summary>
    public int MaxPrettyResponseSizeMb { get; set; } = 5;

    /// <summary>Overrides the default data directory. Takes effect on restart.</summary>
    public string? DataDirectory { get; set; }

    public int HistoryRetentionDays { get; set; } = 30;

    /// <summary>Whether responses are kept with saved requests. Turning it off keeps the ones already saved.</summary>
    public bool SaveResponses { get; set; } = true;

    /// <summary>When off, only one tab is open and the strip is hidden; opening an item replaces it after asking to save changes.</summary>
    public bool ShowTabs { get; set; } = true;

    /// <summary>
    /// How many tabs stay ready for instant switching, the open one included. Each keeps its view in memory; the
    /// others share those views and cost a short reload when opened.
    /// </summary>
    public int TabViewPoolSize { get; set; } = 3;

    /// <summary>
    /// A separate object with the same values, to change and pass to <c>SettingsService.Update</c> so the current
    /// settings aren't edited in place. Every setting is a value or a string, so a shallow copy is a full one; a setting
    /// that holds a list or another object needs its own copy here.
    /// </summary>
    public AppSettings Copy() => (AppSettings)MemberwiseClone();
}
