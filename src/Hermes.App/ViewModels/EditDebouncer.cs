using Avalonia.Threading;

namespace Hermes.App.ViewModels;

/// <summary>
/// Raises <see cref="Settled"/> once edits pause for <see cref="Delay"/>, so work that looks at the whole request
/// runs once per pause in typing, not once per keystroke. UI thread only.
/// </summary>
public sealed class EditDebouncer : IDisposable
{
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherTimer _timer = new() { Interval = Delay };

    public EditDebouncer() => _timer.Tick += (_, _) => Flush();

    /// <summary>Raised on the UI thread once the edits have settled, or on <see cref="Flush"/>.</summary>
    public event EventHandler? Settled;

    /// <summary>An edit was made: the wait starts again.</summary>
    public void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Raises <see cref="Settled"/> now if an edit is waiting; does nothing otherwise.</summary>
    public void Flush()
    {
        if (!_timer.IsEnabled)
        {
            return;
        }

        _timer.Stop();
        Settled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Drops a waiting edit without raising <see cref="Settled"/>.</summary>
    public void Dispose() => _timer.Stop();
}
