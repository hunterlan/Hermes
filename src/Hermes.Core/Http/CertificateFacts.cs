using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace Hermes.Core.Http;

/// <summary>
/// What the TLS handshake showed about a server certificate that failed validation, copied out of the objects .NET
/// hands to the validation callback (it disposes them afterwards).
/// </summary>
public sealed record CertificateFacts
{
    /// <summary>The host the connection was made to.</summary>
    public required string Host { get; init; }

    /// <summary>The certificate's common name, or its full subject when it has none.</summary>
    public required string Subject { get; init; }

    /// <summary>The DNS names and IP addresses in the subject alternative name extension.</summary>
    public required IReadOnlyList<string> AlternativeNames { get; init; }

    /// <summary>The issuer's common name, or its full name when it has none.</summary>
    public required string Issuer { get; init; }

    public required DateTime NotBefore { get; init; }
    public required DateTime NotAfter { get; init; }

    /// <summary>True when the certificate is its own issuer and the only element in its chain.</summary>
    public required bool IsSelfSigned { get; init; }

    public required SslPolicyErrors PolicyErrors { get; init; }
    public required X509ChainStatusFlags ChainStatus { get; init; }
}
