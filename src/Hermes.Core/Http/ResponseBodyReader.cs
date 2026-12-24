namespace Hermes.Core.Http;

/// <summary>Reads a response body up to a size limit, so a huge one can't exhaust memory.</summary>
internal static class ResponseBodyReader
{
    // Just below the size from which arrays go on the large object heap.
    private const int ChunkSize = 80 * 1024;

    /// <summary>
    /// Reads at most <paramref name="maxBytes"/> and leaves the rest unread. The limit counts decompressed bytes. Memory
    /// grows with what arrives, never with the size the server announces.
    /// </summary>
    public static async Task<ResponseBody> ReadAsync(HttpContent content, long maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var chunks = new List<ReadOnlyMemory<byte>>();
        long totalBytes = 0;
        var reachedEnd = false;
        while (!reachedEnd && totalBytes < maxBytes)
        {
            var wantedBytes = (int)Math.Min(ChunkSize, maxBytes - totalBytes);
            var chunk = new byte[wantedBytes];
            var readBytes = await stream.ReadAtLeastAsync(chunk, wantedBytes, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            chunks.Add(chunk.AsMemory(0, readBytes));
            totalBytes += readBytes;
            reachedEnd = readBytes < wantedBytes;
        }

        // A body of exactly the limit is complete; only one more byte tells it from a longer one.
        var isTruncated = !reachedEnd && await stream.ReadAsync(new byte[1], cancellationToken).ConfigureAwait(false) > 0;
        // Content-Length counts the bytes on the wire. The handler removes it when it decompresses the body, so a
        // value that is still here is the size of the body as read.
        return new ResponseBody(Join(chunks, totalBytes), isTruncated, isTruncated ? content.Headers.ContentLength : null);
    }

    private static byte[] Join(List<ReadOnlyMemory<byte>> chunks, long totalBytes)
    {
        var bytes = new byte[totalBytes];
        var offset = 0;
        foreach (var chunk in chunks)
        {
            chunk.Span.CopyTo(bytes.AsSpan(offset));
            offset += chunk.Length;
        }
        return bytes;
    }
}
