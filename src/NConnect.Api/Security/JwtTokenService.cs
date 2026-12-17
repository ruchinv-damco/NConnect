using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Shared.Enums;

namespace NConnect.Api.Security;
public record TokenClaims(Guid UserId, string Email, string FullName, bool IsAdmin);

public class JwtTokenService(IConfiguration config, NConnectDbContext? db = null)
{
    private readonly byte[] secret = Secret(config);
    private static byte[] Secret(IConfiguration config)
    {
        var value = config["Jwt:Secret"];
        var production = new EnvironmentPolicy(config).Production || config["AZURE_FUNCTIONS_ENVIRONMENT"] == "Production" || !string.IsNullOrEmpty(config["WEBSITE_SITE_NAME"]);
        if (production && (string.IsNullOrWhiteSpace(value) || value.Length < 32 || value == "NConnect-Dev-Only-Secret-Change-In-Production-32Chars!"))
            throw new InvalidOperationException("Configure a unique Jwt__Secret of at least 32 characters before enabling production authentication.");
        return Encoding.UTF8.GetBytes(value ?? "NConnect-Dev-Only-Secret-Change-In-Production-32Chars!");
    }
    public string GenerateToken(User user)
    {
        var header = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var payload = Encode(JsonSerializer.SerializeToUtf8Bytes(new {
            sub = user.UserId.ToString(), email = user.Email, name = user.FullName, admin = user.IsAdmin,
            env = new EnvironmentPolicy(config).Name, sv = user.SessionVersion, exp = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds()
        }));
        return $"{header}.{payload}.{Sign($"{header}.{payload}")}";
    }
    public TokenClaims? ValidateRequest(HttpRequestData req)
    {
        if (!req.Headers.TryGetValues("X-NConnect-Authorization", out var values) && !req.Headers.TryGetValues("Authorization", out values)) return null;
        var auth = values.FirstOrDefault();
        if (auth is null || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || auth.Length > 8192) return null;
        var parts = auth[7..].Trim().Split('.'); if (parts.Length != 3) return null;
        var expected = Sign($"{parts[0]}.{parts[1]}");
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(parts[2]))) return null;
        try
        {
            using var header = JsonDocument.Parse(Decode(parts[0]));
            if (header.RootElement.GetProperty("alg").GetString() != "HS256") return null;
            using var doc = JsonDocument.Parse(Decode(parts[1])); var root = doc.RootElement;
            if (!root.TryGetProperty("exp", out var exp) || !exp.TryGetInt64(out var expiry) || expiry <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
            if (!root.TryGetProperty("sub", out var sub) || !Guid.TryParse(sub.GetString(), out var id)) return null;
            var version = root.TryGetProperty("sv", out var sv) ? sv.GetInt32() : 0; // Existing active users' legacy tokens remain valid.
            if (db is null) return null; // Token generation tools need no DB; authorization always does.
            var user = db.Users.AsNoTracking().SingleOrDefault(u => u.UserId == id);
            if (user is null || user.AccountStatus != AccountStatus.Active || user.SessionVersion != version) return null;
            var policy = new EnvironmentPolicy(config);
            if (root.TryGetProperty("env", out var env) ? env.GetString() != policy.Name : policy.Hosted || policy.Production) return null;
            if ((policy.Hosted || policy.Production) && (user.EmailVerifiedAt is null || user.ExternalSubject is null)) return null;
            // Current role and status come from SQL, never a stale privilege claim.
            return new TokenClaims(user.UserId, user.Email, user.FullName, user.IsAdmin);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or OverflowException) { return null; }
    }
    private string Sign(string input) { using var hmac = new HMACSHA256(secret); return Encode(hmac.ComputeHash(Encoding.UTF8.GetBytes(input))); }
    private static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Decode(string input) { var s = input.Replace('-', '+').Replace('_', '/'); s = (s.Length % 4) switch { 2 => s + "==", 3 => s + "=", _ => s }; return Convert.FromBase64String(s); }
}
