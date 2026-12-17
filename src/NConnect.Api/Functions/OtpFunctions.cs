using System.Net;
using System.Security.Cryptography;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;

namespace NConnect.Api.Functions;

public sealed class OtpFunctions(EntraProvider provider, EnvironmentPolicy environment, AuthThrottle throttle,
    NConnectDbContext db, OtpAccounts accounts)
{
    [Function("SignInConfig")]
    public async Task<HttpResponseData> Config([HttpTrigger(AuthorizationLevel.Anonymous,"get",Route="auth/config")] HttpRequestData request)
    {
        var response=request.CreateResponse();
        response.Headers.Add("Cache-Control","no-store");
        await response.WriteAsJsonAsync(new SignInConfiguration(provider.Enabled,environment.LocalPasswordEnabled(request.Url),environment.Name));
        return response;
    }

    [Function("StartOtp")]
    public async Task<HttpResponseData> Start([HttpTrigger(AuthorizationLevel.Anonymous,"post",Route="auth/otp/start")] HttpRequestData request)
    {
        if(!provider.Enabled) return request.CreateResponse(HttpStatusCode.ServiceUnavailable);
        var body=await request.ReadFromJsonAsync<OtpStartRequest>();
        var email=body?.Email?.Trim().ToLowerInvariant() ?? "";
        if(body==null || !provider.Allows(body.RedirectUri) || email.Length>200 ||
            !System.Net.Mail.MailAddress.TryCreate(email,out var address) || address.Address!=email)
            return request.CreateResponse(HttpStatusCode.BadRequest);
        if(!await throttle.Allow("otp",email))
        {
            var limited=request.CreateResponse(HttpStatusCode.TooManyRequests);
            limited.Headers.Add("Retry-After","900");
            return limited;
        }
        var state=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var nonce=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await db.ExternalLoginAttempts.Where(x=>x.ExpiresAt<=DateTime.UtcNow).ExecuteDeleteAsync();
        db.Add(new ExternalLoginAttempt { StateHash=EntraProvider.Hash(state), NonceHash=EntraProvider.Hash(nonce),
            RedirectUri=body.RedirectUri, ExpiresAt=DateTime.UtcNow.AddMinutes(10) });
        await db.SaveChangesAsync();
        var response=request.CreateResponse();
        response.Headers.Add("Cache-Control","no-store");
        await response.WriteAsJsonAsync(new OtpStartResponse(provider.Authorize(body.RedirectUri,email,state,nonce),state));
        return response;
    }

    [Function("CompleteOtp")]
    public async Task<HttpResponseData> Complete([HttpTrigger(AuthorizationLevel.Anonymous,"post",Route="auth/otp/complete")] HttpRequestData request)
    {
        if(!provider.Enabled) return request.CreateResponse(HttpStatusCode.ServiceUnavailable);
        var body=await request.ReadFromJsonAsync<OtpCompleteRequest>();
        if(body?.State is not {Length:64} || body.Code is not {Length:>0 and <=16384}) return request.CreateResponse(HttpStatusCode.BadRequest);
        var hash=EntraProvider.Hash(body.State);
        var attempts=db.ExternalLoginAttempts.Where(x=>x.StateHash==hash);
        if(await attempts.Where(x=>!x.Used && x.ExpiresAt>DateTime.UtcNow).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.Used,true))!=1)
            return request.CreateResponse(HttpStatusCode.Unauthorized);
        var attempt=await attempts.SingleAsync();
        if(!provider.Allows(attempt.RedirectUri)) return request.CreateResponse(HttpStatusCode.Unauthorized);
        try
        {
            var identity=await provider.Redeem(body.Code,body.State,attempt.RedirectUri,attempt.NonceHash);
            var session=await accounts.SignIn(identity);
            if(session==null) return request.CreateResponse(HttpStatusCode.Forbidden);
            var response=request.CreateResponse();
            response.Headers.Add("Cache-Control","no-store");
            await response.WriteAsJsonAsync(session);
            return response;
        }
        catch(DbUpdateException) { return request.CreateResponse(HttpStatusCode.Conflict); }
        catch(Exception ex) when(ex is SecurityTokenException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or ArgumentException)
        { return request.CreateResponse(HttpStatusCode.Unauthorized); }
    }
}
