using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace NConnect.Api.Security;

public record VerifiedIdentity(string Issuer, string Subject, string Email);

public sealed class EntraProvider(IConfiguration config, IHttpClientFactory clients)
{
    private readonly string tenant = config["Entra:TenantId"] ?? "";
    private readonly string client = config["Entra:ClientId"] ?? "";
    private readonly string domain = config["Entra:Subdomain"] ?? "";
    private readonly string secret = config["Entra:ClientSecret"] ?? "";
    private string Authority => $"https://{domain}.ciamlogin.com/{tenant}";
    private readonly Lazy<ConfigurationManager<OpenIdConnectConfiguration>> metadata = new(() =>
        new($"https://{config["Entra:Subdomain"]}.ciamlogin.com/{config["Entra:TenantId"]}/v2.0/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever()));

    public bool Enabled => Guid.TryParseExact(tenant,"D",out _) && Guid.TryParseExact(client,"D",out _)
        && Regex.IsMatch(domain,@"\A[a-z0-9-]{1,63}\z") && !string.IsNullOrWhiteSpace(secret)
        && config["Entra:EmailOtpOnlyConfirmed"] == "true"
        && config["Entra:Environment"] == new EnvironmentPolicy(config).Name
        && !string.IsNullOrWhiteSpace(config["Entra:RedirectUris"]);

    public bool Allows(string redirect) => Enabled && redirect is {Length: <=500}
        && (config["Entra:RedirectUris"] ?? "").Split(';').Contains(redirect)
        && Uri.TryCreate(redirect,UriKind.Absolute,out var uri) && uri.AbsolutePath == "/auth/callback"
        && uri.Query == "" && uri.Fragment == "" && uri.UserInfo == ""
        && (uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback && !new EnvironmentPolicy(config).Production);

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private string Verifier(string state) => Base64UrlEncoder.Encode(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("nconnect-pkce:"+state)));

    public string Authorize(string redirect,string email,string state,string nonce)
    {
        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier(state))));
        return $"{Authority}/oauth2/v2.0/authorize?client_id={client}&response_type=code&scope=openid%20profile%20email" +
            $"&redirect_uri={Uri.EscapeDataString(redirect)}&login_hint={Uri.EscapeDataString(email)}&prompt=login" +
            $"&state={state}&nonce={nonce}&code_challenge_method=S256&code_challenge={challenge}";
    }

    public async Task<VerifiedIdentity> Redeem(string code,string state,string redirect,string nonceHash)
    {
        using var http = clients.CreateClient("entra");
        using var form = new FormUrlEncodedContent(new Dictionary<string,string> {
            ["client_id"]=client, ["client_secret"]=secret, ["grant_type"]="authorization_code",
            ["code"]=code, ["redirect_uri"]=redirect, ["code_verifier"]=Verifier(state) });
        using var response = await http.PostAsync($"{Authority}/oauth2/v2.0/token",form);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        if(!result.TryGetProperty("id_token",out var token)) throw new SecurityTokenException();
        var discovery = await metadata.Value.GetConfigurationAsync(default);
        try { return Validate(token.GetString()!,nonceHash,discovery); }
        catch(SecurityTokenSignatureKeyNotFoundException) { metadata.Value.RequestRefresh(); throw; }
    }

    public VerifiedIdentity Validate(string token,string nonceHash,OpenIdConnectConfiguration discovery)
    {
        var principal = new JwtSecurityTokenHandler { MapInboundClaims=false }.ValidateToken(token,
            new TokenValidationParameters {
                ValidAudience=client, ValidIssuer=discovery.Issuer, IssuerSigningKeys=discovery.SigningKeys,
                ValidateIssuerSigningKey=true, ValidateLifetime=true, ClockSkew=TimeSpan.FromMinutes(1),
                ValidAlgorithms=[SecurityAlgorithms.RsaSha256] },out _);
        string Claim(string name) => principal.FindFirst(name)?.Value ?? "";
        var email = Claim("email").Trim().ToLowerInvariant();
        var verified = Claim("email_verified");
        if(!Enabled || !string.Equals(Claim("tid"),tenant,StringComparison.OrdinalIgnoreCase)
            || Claim("nonce")=="" || Hash(Claim("nonce"))!=nonceHash || Claim("sub").Length is 0 or >200
            || verified!="" && !verified.Equals("true",StringComparison.OrdinalIgnoreCase)
            || email.Length>200 || !System.Net.Mail.MailAddress.TryCreate(email,out var address) || address.Address!=email)
            throw new SecurityTokenException();
        return new(discovery.Issuer,Claim("sub"),email);
    }
}
