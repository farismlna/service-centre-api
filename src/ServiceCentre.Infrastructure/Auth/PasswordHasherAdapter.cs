using Microsoft.AspNetCore.Identity;
using ServiceCentre.Application.Abstractions;
using ServiceCentre.Domain.Users;

namespace ServiceCentre.Infrastructure.Auth;

// Wraps ASP.NET Core Identity's PasswordHasher (PBKDF2 with HMAC-SHA512, random salt,
// 100k iterations) without pulling in the rest of Identity (no user manager, no extra tables).
public sealed class PasswordHasherAdapter : IPasswordHasher
{
    private readonly PasswordHasher<User> _inner = new();

    public string Hash(string password) => _inner.HashPassword(null!, password);

    public bool Verify(string hash, string password) =>
        _inner.VerifyHashedPassword(null!, hash, password) is not PasswordVerificationResult.Failed;
}
