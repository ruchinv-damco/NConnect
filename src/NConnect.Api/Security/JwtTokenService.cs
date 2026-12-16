using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using NConnect.Api.Data.Entities;

namespace NConnect.Api.Security;

public record TokenClaims(Guid UserId, string Email, string FullName, bool IsAdmin);

public class JwtTokenService(IConfiguration config)
{
    private readonly byte[] _secret = Encoding.UTF8.GetBytes(
        config["Jwt:Secret"] ?? "NConnect-Dev-Only-Secret-Change-In-Production-32Chars!");

    public string GenerateToken(User user)
    {
        var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var exp = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds();
        var payload = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = user.UserId.ToString(),
            email = user.Email,
            name = user.FullName,
            admin = user.IsAdmin,
            exp
        }));

        var signature = Sign($"{header}.{payload}");
        return $"{header}.{payload}.{signature}";
    }

    public TokenClaims? ValidateRequest(HttpRequestData req)
    {
        // Static Web Apps uses Authorization for its own managed backend token.
        // Prefer our application header; retain Authorization for existing API clients.
        if (!req.Headers.TryGetValues("X-NConnect-Authorization", out var values) &&
            !req.Headers.TryGetValues("Authorization", out values)) return null;
        var auth = values.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(auth) || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;

        var token = auth["Bearer ".Length..].Trim();
        var parts = token.Split('.');
        if (parts.Length != 3) return null;

        var expectedSig = Sign($"{parts[0]}.{parts[1]}");
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedSig),
                Encoding.UTF8.GetBytes(parts[2])))
            return null;

        using var doc = JsonDocument.Parse(Base64UrlDecode(parts[1]));
        var root = doc.RootElement;
        if (root.TryGetProperty("exp", out var expEl) &&
            expEl.GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return null;

        return new TokenClaims(
            Guid.Parse(root.GetProperty("sub").GetString()!),
            root.GetProperty("email").GetString()!,
            root.GetProperty("name").GetString()!,
            root.TryGetProperty("admin", out var adm) && adm.GetBoolean());
    }

    private string Sign(string input)
    {
        using var hmac = new HMACSHA256(_secret);
        return Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(input)));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var s = input.Replace('-', '+').Replace('_', '/');
        s = (s.Length % 4) switch { 2 => s + "==", 3 => s + "=", _ => s };
        return Convert.FromBase64String(s);
    }
}
