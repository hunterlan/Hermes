namespace Hermes.Core.Models;

/// <summary>
/// A received response. A null in a saved file becomes the default where null isn't allowed. The properties do that
/// themselves, since the JSON reader can't skip a null for an init-only property.
/// </summary>
public sealed record ResponseModel
{
    public int StatusCode { get; init; }
    public string ReasonPhrase { get; init => field = value ?? ""; } = "";
    public string HttpVersion { get; init => field = value ?? ""; } = "";
    public IReadOnlyList<KeyValueItem> Headers { get; init => field = value ?? []; } = [];
    public byte[] Body { get; init => field = value ?? []; } = [];

    /// <summary>True when the body was larger than the max response size, so <see cref="Body"/> holds only its start.</summary>
    public bool IsBodyTruncated { get; init; }

    /// <summary>The size of the whole body when it is truncated and the server gave it; null otherwise.</summary>
    public long? FullBodySize { get; init; }
    public string? ContentType { get; init; }
    public string? Charset { get; init; }
    public Uri? FinalUri { get; init; }

    /// <summary>Credentials that weren't sent on when redirects were followed. Null in files from before 0.5.1.</summary>
    public IReadOnlyList<WithheldHeader>? WithheldHeaders { get; init; }
    public TimeSpan TimeToFirstByte { get; init; }
    public TimeSpan TotalTime { get; init; }
    public long HeadersSize { get; init; }
    public IReadOnlyList<ResponseCookie> Cookies { get; init => field = value ?? []; } = [];

    public long BodySize => Body.LongLength;
    public long TotalSize => HeadersSize + BodySize;
}
