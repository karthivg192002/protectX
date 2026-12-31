using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace protectZ.agent;

/// <summary>Who this agent is, and the key that proves it. The key is created here and never leaves the server.</summary>
public sealed class DeviceIdentity : IDisposable
{
    public static readonly TimeSpan CertificateLifetime = TimeSpan.FromDays(90);
    public static readonly TimeSpan RenewBefore = TimeSpan.FromDays(30);

    private sealed record Stored(Guid OrganizationId, Guid AgentId, byte[] PrivateKey, byte[] Certificate, DateTimeOffset NotAfter);

    private DeviceIdentity(Guid organizationId, Guid agentId, ECDsa key, byte[] certificate, DateTimeOffset notAfter) =>
        (OrganizationId, AgentId, Key, Certificate, NotAfter) = (organizationId, agentId, key, certificate, notAfter);

    public Guid OrganizationId { get; }
    public Guid AgentId { get; }
    public ECDsa Key { get; }

    /// <summary>DER. Holds the public key only.</summary>
    public byte[] Certificate { get; }
    public DateTimeOffset NotAfter { get; }

    /// <summary>A new key with a certificate it signs itself. protectZ pins the certificate when the agent enrols.</summary>
    public static DeviceIdentity Create(DateTimeOffset now, Guid organizationId = default, Guid agentId = default)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=protectZ agent", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(now.AddMinutes(-10), now + CertificateLifetime);
        return new(organizationId, agentId, key, certificate.Export(X509ContentType.Cert), new DateTimeOffset(certificate.NotAfter.ToUniversalTime()));
    }

    public DeviceIdentity For(Guid organizationId, Guid agentId) => new(organizationId, agentId, Key, Certificate, NotAfter);

    private static string FileIn(string directory) => Path.Combine(directory, "identity");

    public static DeviceIdentity? Load(string directory)
    {
        if (SecretFiles.Read(FileIn(directory)) is not { } data) return null;
        var stored = JsonSerializer.Deserialize<Stored>(data)!;
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(stored.PrivateKey, out _);
        return new(stored.OrganizationId, stored.AgentId, key, stored.Certificate, stored.NotAfter);
    }

    public void Save(string directory) => SecretFiles.Write(FileIn(directory),
        JsonSerializer.SerializeToUtf8Bytes(new Stored(OrganizationId, AgentId, Key.ExportPkcs8PrivateKey(), Certificate, NotAfter)));

    public void Dispose() => Key.Dispose();
}
