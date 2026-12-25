using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace Hermes.Core.Http;

/// <summary>Reads <see cref="CertificateFacts"/> out of the arguments of a TLS validation callback.</summary>
public static class CertificateFactsReader
{
    /// <summary>Copies the facts out of a validation callback's arguments; null when the server sent no certificate.</summary>
    public static CertificateFacts? Capture(string host, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors policyErrors)
    {
        if (certificate is null)
        {
            return null;
        }

        using var certificate2 = new X509Certificate2(certificate);
        var chainStatus = X509ChainStatusFlags.NoError;
        foreach (var status in chain?.ChainStatus ?? [])
        {
            chainStatus |= status.Status;
        }

        return new CertificateFacts
        {
            Host = host,
            Subject = certificate2.GetNameInfo(X509NameType.SimpleName, forIssuer: false),
            AlternativeNames = ReadDnsNames(certificate2),
            Issuer = certificate2.GetNameInfo(X509NameType.SimpleName, forIssuer: true),
            NotBefore = certificate2.NotBefore,
            NotAfter = certificate2.NotAfter,
            IsSelfSigned = certificate2.SubjectName.RawData.AsSpan().SequenceEqual(certificate2.IssuerName.RawData)
                && chain is { ChainElements.Count: 1 },
            PolicyErrors = policyErrors,
            ChainStatus = chainStatus,
        };
    }

    private static List<string> ReadDnsNames(X509Certificate2 certificate)
    {
        var names = new List<string>();
        foreach (var extension in certificate.Extensions)
        {
            if (extension is X509SubjectAlternativeNameExtension alternativeNames)
            {
                names.AddRange(alternativeNames.EnumerateDnsNames());
                names.AddRange(alternativeNames.EnumerateIPAddresses().Select(address => address.ToString()));
            }
        }
        return names;
    }
}
