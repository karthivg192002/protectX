using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace protectZ.application.Common.Security;

/// <summary>Random 256-bit token. Clients get the value, the database only its hash.</summary>
internal static class OpaqueToken
{
    public static (string Value, byte[] Hash) Create()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return (value, Hash(value));
    }

    // A fast hash is enough: unlike a password, the value cannot be guessed.
    public static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
