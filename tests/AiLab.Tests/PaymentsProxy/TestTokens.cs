using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AiLab.Tests.PaymentsProxy;

/// <summary>Issues tokens for the tests, signed with a key that is new in every run.</summary>
internal static class TestTokens
{
    public const string Issuer = "test-issuer";
    public const string Audience = "http://localhost:5200";
    public const string Both = "payments:read payments:write";

    public static byte[] Key { get; } = RandomNumberGenerator.GetBytes(32);

    public static string Create(
        string? client = "client-a", string scope = Both, string issuer = Issuer, string audience = Audience,
        byte[]? key = null, TimeSpan? validFor = null)
    {
        var expires = DateTime.UtcNow + (validFor ?? TimeSpan.FromMinutes(10));
        var claims = new Dictionary<string, object> { ["scope"] = scope };
        if (client is not null)
        {
            claims["sub"] = client;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            NotBefore = expires.AddHours(-2),
            IssuedAt = expires.AddHours(-2),
            Expires = expires,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key ?? Key), SecurityAlgorithms.HmacSha256),
        });
    }
}
