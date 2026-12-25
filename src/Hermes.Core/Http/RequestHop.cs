using Hermes.Core.Models;

namespace Hermes.Core.Http;

/// <summary>One request of a redirect chain: how it differs from the <see cref="PreparedRequest"/> the chain began with.</summary>
/// <param name="HasBody">False once a redirect turned the request into a GET: the body and its headers are left out.</param>
/// <param name="WithheldRows">Headers of the prepared request that are left out, compared by instance.</param>
internal sealed record RequestHop(Uri Uri, HttpMethod Method, bool HasBody, IReadOnlySet<KeyValueItem> WithheldRows);
