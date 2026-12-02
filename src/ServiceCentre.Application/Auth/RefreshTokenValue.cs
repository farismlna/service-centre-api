using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace ServiceCentre.Application.Auth;

// The refresh token a client holds is 32 random bytes; the database keeps only its SHA-256 hash.
// A fast hash is enough here (unlike passwords): the input already has 256 bits of entropy.
public static class RefreshTokenValue
{
    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
