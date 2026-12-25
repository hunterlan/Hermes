using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Hermes.Core.Http;

namespace Hermes.Core.Tests;

public sealed class CertificateFactsReaderTests
{
    private static readonly DateTimeOffset NotBefore = new(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset NotAfter = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static X509Certificate2 SelfSigned(string subject, params string[] dnsNames)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (dnsNames.Length > 0)
        {
            var names = new SubjectAlternativeNameBuilder();
            foreach (var name in dnsNames)
            {
                names.AddDnsName(name);
            }
            names.AddIpAddress(IPAddress.Parse("127.0.0.1"));
            request.CertificateExtensions.Add(names.Build());
        }

        return request.CreateSelfSigned(NotBefore, NotAfter);
    }

    private static X509Chain ChainOf(X509Certificate2 certificate)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.Build(certificate);
        return chain;
    }

    [Fact]
    public void A_server_that_sent_no_certificate_gives_no_facts() =>
        Assert.Null(CertificateFactsReader.Capture("example.test", null, null, SslPolicyErrors.RemoteCertificateNotAvailable));

    [Fact]
    public void The_names_dates_and_errors_are_copied_out_of_the_certificate()
    {
        using var certificate = SelfSigned("api.example.test", "api.example.test", "www.example.test");
        using var chain = ChainOf(certificate);

        var facts = CertificateFactsReader.Capture("api.example.test", certificate, chain, SslPolicyErrors.RemoteCertificateChainErrors);

        Assert.NotNull(facts);
        Assert.Equal("api.example.test", facts.Host);
        Assert.Equal("api.example.test", facts.Subject);
        Assert.Equal("api.example.test", facts.Issuer);
        Assert.Equal(["api.example.test", "www.example.test", "127.0.0.1"], facts.AlternativeNames);
        Assert.Equal(NotBefore.UtcDateTime, facts.NotBefore.ToUniversalTime());
        Assert.Equal(NotAfter.UtcDateTime, facts.NotAfter.ToUniversalTime());
        Assert.Equal(SslPolicyErrors.RemoteCertificateChainErrors, facts.PolicyErrors);
    }

    [Fact]
    public void A_certificate_without_alternative_names_has_an_empty_list()
    {
        using var certificate = SelfSigned("plain.example.test");

        var facts = CertificateFactsReader.Capture("plain.example.test", certificate, null, SslPolicyErrors.None);

        Assert.NotNull(facts);
        Assert.Empty(facts.AlternativeNames);
    }

    [Fact]
    public void A_certificate_that_signed_itself_alone_in_its_chain_is_self_signed()
    {
        using var certificate = SelfSigned("self.example.test");
        using var chain = ChainOf(certificate);

        var alone = CertificateFactsReader.Capture("self.example.test", certificate, chain, SslPolicyErrors.None);
        var withoutChain = CertificateFactsReader.Capture("self.example.test", certificate, null, SslPolicyErrors.None);

        Assert.True(alone?.IsSelfSigned);
        Assert.False(withoutChain?.IsSelfSigned);
    }

    [Fact]
    public void The_chain_problems_are_combined_into_one_set_of_flags()
    {
        using var certificate = SelfSigned("self.example.test");
        using var chain = ChainOf(certificate);
        var expected = chain.ChainStatus.Aggregate(X509ChainStatusFlags.NoError, (flags, status) => flags | status.Status);

        var facts = CertificateFactsReader.Capture("self.example.test", certificate, chain, SslPolicyErrors.None);

        Assert.NotEqual(X509ChainStatusFlags.NoError, expected);
        Assert.Equal(expected, facts?.ChainStatus);
    }

    [Fact]
    public void The_facts_stay_readable_after_the_certificate_is_disposed()
    {
        var certificate = SelfSigned("gone.example.test", "gone.example.test");
        var facts = CertificateFactsReader.Capture("gone.example.test", certificate, null, SslPolicyErrors.None);

        certificate.Dispose();

        Assert.Equal("gone.example.test", facts?.Subject);
        Assert.Contains("gone.example.test", facts!.AlternativeNames);
    }
}
