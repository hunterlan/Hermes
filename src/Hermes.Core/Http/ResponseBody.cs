namespace Hermes.Core.Http;

/// <summary>A response body as read by <see cref="ResponseBodyReader"/>.</summary>
/// <param name="IsTruncated">True when the body went on after <paramref name="Bytes"/>.</param>
/// <param name="FullSize">The size of the whole body when it was truncated and the server gave it; null otherwise.</param>
internal sealed record ResponseBody(byte[] Bytes, bool IsTruncated, long? FullSize);
