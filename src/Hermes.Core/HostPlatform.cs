namespace Hermes.Core;

/// <summary>
/// The operating system Hermes runs on. It is detected once at startup and passed to the code that behaves differently
/// per system, so every system's path can be tested on any machine.
/// </summary>
public enum HostPlatform
{
    Other,
    MacOS,
    Linux,
    Windows,
}
