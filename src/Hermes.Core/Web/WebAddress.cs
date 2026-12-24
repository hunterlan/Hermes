namespace Hermes.Core.Web;

/// <summary>
/// The only addresses Hermes opens in a browser or sends requests to are web addresses: <c>http</c> and <c>https</c>.
/// Anything else, such as <c>file:</c> or a custom protocol handler, would be handed to the operating system.
/// </summary>
public static class WebAddress
{
    private const string HttpScheme = "http";
    private const string HttpsScheme = "https";

    public static bool IsWeb(Uri uri) => uri.Scheme is HttpScheme or HttpsScheme;
}
