using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

namespace NConnect.Api.Functions;

public class AuthFunctions(NConnectDbContext db, JwtTokenService jwt, IConfiguration config)
{
    [Function("Register")]
    public async Task<HttpResponseData> Register(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "auth/register")] HttpRequestData req)
    {
        var body = await req.ReadFromJsonAsync<RegisterRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);

        var expectedInvite = config["Community:InviteCode"] ?? "NCONNECT-2026";
        if (!string.Equals(body.InviteCode.Trim(), expectedInvite, StringComparison.Ordinal))
        {
            var forbidden = req.CreateResponse(HttpStatusCode.Forbidden);
            await forbidden.WriteStringAsync("Invalid community invite code.");
            return forbidden;
        }

        var email = body.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email))
        {
            var conflict = req.CreateResponse(HttpStatusCode.Conflict);
            await conflict.WriteStringAsync("An account with this email already exists.");
            return conflict;
        }

        var user = new User
        {
            FullName = body.FullName.Trim(),
            Email = email,
            PasswordHash = PasswordService.Hash(body.Password),
            Location = body.Location.Trim(),
            ProfessionalHeadline = body.ProfessionalHeadline.Trim(),
            TotalExperienceYears = body.TotalExperienceYears,
            Skills = body.Skills.Trim(),
            ContactNumber = body.ContactNumber?.Trim(),
            ShowContactInPosts = body.ShowContactInPosts,
            ResumeUrl = body.ResumeUrl?.Trim()
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var res = req.CreateResponse(HttpStatusCode.Created);
        await res.WriteAsJsonAsync(new AuthResponse
        {
            Token = jwt.GenerateToken(user),
            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            IsAdmin = user.IsAdmin
        });
        return res;
    }

    [Function("Login")]
    public async Task<HttpResponseData> Login(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "auth/login")] HttpRequestData req)
    {
        var body = await req.ReadFromJsonAsync<LoginRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);

        var email = body.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null || !PasswordService.Verify(body.Password, user.PasswordHash))
        {
            return req.CreateResponse(HttpStatusCode.Unauthorized);
        }

        if (user.AccountStatus == AccountStatus.Disabled)
        {
            var forbidden = req.CreateResponse(HttpStatusCode.Forbidden);
            await forbidden.WriteStringAsync("This account has been disabled.");
            return forbidden;
        }

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new AuthResponse
        {
            Token = jwt.GenerateToken(user),
            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            IsAdmin = user.IsAdmin
        });
        return res;
    }
}
