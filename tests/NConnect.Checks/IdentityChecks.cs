using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NConnect.Api.Security;

static class IdentityChecks
{
    public static void Run(Action<bool,string> check)
    {
        var tenant=Guid.NewGuid().ToString();
        var client=Guid.NewGuid().ToString();
        var callback="https://app.example.invalid/auth/callback";
        var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Entra:TenantId"]=tenant,["Entra:ClientId"]=client,["Entra:Subdomain"]="example",
            ["Entra:ClientSecret"]="local-fixture",["Entra:EmailOtpOnlyConfirmed"]="true",
            ["Entra:RedirectUris"]=callback,["App:Environment"]="Production",["Entra:Environment"]="Production",
            ["Authentication:AllowLocalPasswordLogin"]="true"
        }).Build();
        var policy=new EnvironmentPolicy(settings);
        check(!policy.Matches("NonProduction") && !policy.LocalPasswordEnabled(new Uri("http://localhost/")),"Production rejects test DB and password fallback");
        var provider=new EntraProvider(settings,null!);
        check(provider.Allows(callback) && !provider.Allows(callback+"?next=elsewhere"),"Only registered callbacks accepted");
        using var rsa=RSA.Create(2048);
        var key=new RsaSecurityKey(rsa){KeyId="check"};
        var discovery=new OpenIdConnectConfiguration{Issuer=$"https://example.ciamlogin.com/{tenant}/v2.0"};
        discovery.SigningKeys.Add(key);
        string Token(string audience,string verified,string tid)=>new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(discovery.Issuer,audience, new Claim[]{
                new("email","User@example.invalid"),new("email_verified",verified),new("tid",tid),
                new("nonce","challenge"),new("sub","subject")},expires:DateTime.UtcNow.AddMinutes(5),
                signingCredentials:new SigningCredentials(key,SecurityAlgorithms.RsaSha256)));
        var valid=Token(client,"true",tenant);
        var nonce=EntraProvider.Hash("challenge");
        check(provider.Validate(valid,nonce,discovery).Email=="user@example.invalid","Signed tenant identity accepted");
        void Reject(string token,string hash,string label){
            try { provider.Validate(token,hash,discovery); check(false,label); }
            catch(SecurityTokenException){check(true,label);}
        }
        Reject(valid,"mismatch","Mismatched nonce rejected");
        Reject(Token(client,"false",tenant),nonce,"Unverified claim rejected");
        Reject(Token(client,"true","wrong"),nonce,"Wrong tenant rejected");
        Reject(Token("wrong","true",tenant),nonce,"Wrong audience rejected");
        Reject(valid[..(valid.LastIndexOf('.')+1)]+"AAAA",nonce,"Invalid signature rejected");
    }
}
