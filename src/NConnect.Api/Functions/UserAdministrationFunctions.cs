using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

namespace NConnect.Api.Functions;

public class UserAdministrationFunctions(NConnectDbContext db, JwtTokenService jwt)
{
    public static AdminUserDto Details(User u) => new() {
        UserId = u.UserId, FullName = u.FullName, Email = u.Email, ContactNumber = u.ContactNumber,
        Location = u.Location, ProfessionalHeadline = u.ProfessionalHeadline, Skills = u.Skills,
        TotalExperienceYears = u.TotalExperienceYears, AccountStatus = u.AccountStatus,
        RegistrationSource = u.RegistrationSource, IsAdmin = u.IsAdmin, CreatedDate = u.CreatedDate, Revision = u.Revision
    };
    public static string Snapshot(User u) => JsonSerializer.Serialize(new {
        u.FullName, u.Email, u.ContactNumber, u.Location, u.ProfessionalHeadline, u.Skills,
        u.TotalExperienceYears, u.AccountStatus, u.IsAdmin, u.RegistrationSource
    });

    [Function("RegistrationPolicy")]
    public async Task<HttpResponseData> Policy([HttpTrigger(AuthorizationLevel.Anonymous,"get","put",Route="management/registration-policy")] HttpRequestData req)
    {
        var actor = jwt.ValidateRequest(req);
        if(actor is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if(!actor.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);
        var row = await db.RegistrationPolicies.SingleAsync(x=>x.Id==1);
        RegistrationPolicyDto Current() => new(row.RequireAdminApproval,row.Revision);
        if(req.Method=="PUT")
        {
            var change=await req.ReadFromJsonAsync<RegistrationPolicyUpdate>();
            if(change==null || string.IsNullOrWhiteSpace(change.Reason) || change.Reason.Length>500) return req.CreateResponse(HttpStatusCode.BadRequest);
            if(row.Revision!=change.Revision) return req.CreateResponse(HttpStatusCode.Conflict);
            var before=JsonSerializer.Serialize(Current());
            row.RequireAdminApproval=change.RequireAdminApproval;
            row.Revision++;
            db.Add(new AdminAudit { ActorId=actor.UserId, UserId=actor.UserId, Action="Registration policy updated",
                Reason=change.Reason.Trim(), Before=before, After=JsonSerializer.Serialize(Current()) });
            try { await db.SaveChangesAsync(); }
            catch(DbUpdateConcurrencyException) { return req.CreateResponse(HttpStatusCode.Conflict); }
        }
        var res=req.CreateResponse();
        res.Headers.Add("Cache-Control","no-store");
        await res.WriteAsJsonAsync(Current());
        return res;
    }
    [Function("AdminUsers")]
    public async Task<HttpResponseData> List([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "management/users")] HttpRequestData req)
    {
        var actor = jwt.ValidateRequest(req); if (actor is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!actor.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);
        var args = System.Web.HttpUtility.ParseQueryString(req.Url.Query);
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(args["q"])) { var term = args["q"]!.Trim(); users = users.Where(u => u.FullName.Contains(term) || u.Email.Contains(term)); }
        if (Enum.TryParse<AccountStatus>(args["status"], out var status) && Enum.IsDefined(status)) users = users.Where(u => u.AccountStatus == status);
        var skip = int.TryParse(args["skip"], out var value) ? Math.Max(0, value) : 0;
        var result = (await users.OrderBy(u => u.FullName).ThenBy(u => u.UserId).Skip(skip).Take(30).ToListAsync()).Select(Details);
        var res = req.CreateResponse(); res.Headers.Add("Cache-Control", "no-store"); await res.WriteAsJsonAsync(result); return res;
    }

    [Function("AdminUpdateUser")]
    public async Task<HttpResponseData> Update([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "management/users/{id:guid}")] HttpRequestData req, Guid id)
    {
        var actor = jwt.ValidateRequest(req); if (actor is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!actor.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);
        var body = await req.ReadFromJsonAsync<AdminUserUpdate>();
        if (body is null || !Validator.TryValidateObject(body, new ValidationContext(body), new List<ValidationResult>(), true) || !Enum.IsDefined(body.AccountStatus))
            return await Error(req, HttpStatusCode.BadRequest, "Check the profile fields, status and required change reason.");

        var outcome = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () => {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            // Serialize administrator changes, including the last-admin check, across instances.
            var admins = await db.Users.FromSqlRaw("SELECT * FROM Users WITH (UPDLOCK,HOLDLOCK) WHERE IsAdmin = 1").ToListAsync();
            if (!admins.Any(u => u.UserId == actor.UserId && u.AccountStatus == AccountStatus.Active)) return HttpStatusCode.Forbidden;
            var user = admins.FirstOrDefault(u => u.UserId == id) ?? await db.Users.FromSqlInterpolated($"SELECT * FROM Users WITH (UPDLOCK,HOLDLOCK) WHERE UserId = {id}").SingleOrDefaultAsync();
            if (user is null) return HttpStatusCode.NotFound;
            if (user.Revision != body.Revision) return HttpStatusCode.Conflict;
            if (user.IsAdmin && body.AccountStatus != AccountStatus.Active && admins.Count(u => u.AccountStatus == AccountStatus.Active) <= 1) return HttpStatusCode.Conflict;
            var before = Snapshot(user);
            user.FullName = body.FullName.Trim(); user.ContactNumber = body.ContactNumber?.Trim();
            user.Location = (body.Location ?? "").Trim(); user.ProfessionalHeadline = (body.ProfessionalHeadline ?? "").Trim();
            user.Skills = (body.Skills ?? "").Trim(); user.TotalExperienceYears = body.TotalExperienceYears;
            user.AccountStatus = body.AccountStatus; user.SessionVersion++; user.Revision++;
            db.AdminAudits.Add(new AdminAudit { ActorId = actor.UserId, UserId = user.UserId, Action = "User updated", Reason = body.Reason.Trim(), Before = before, After = Snapshot(user) });
            await db.SaveChangesAsync(); await tx.CommitAsync(); return HttpStatusCode.NoContent;
        });
        return outcome == HttpStatusCode.Conflict ? await Error(req, outcome, "The account changed while you were editing, or this would disable the last active administrator. Refresh and review.") : req.CreateResponse(outcome);
    }

    [Function("AdminAuditHistory")]
    public async Task<HttpResponseData> Audit([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "management/audit")] HttpRequestData req)
    {
        var actor = jwt.ValidateRequest(req); if (actor is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!actor.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);
        var args = System.Web.HttpUtility.ParseQueryString(req.Url.Query); var query = db.AdminAudits.AsNoTracking();
        if (Guid.TryParse(args["userId"], out var userId)) query = query.Where(a => a.UserId == userId);
        var skip = int.TryParse(args["skip"], out var value) ? Math.Max(0, value) : 0;
        var items = await query.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).Skip(skip).Take(30)
            .Select(a => new AdminAuditDto { Id = a.Id, ActorName = db.Users.Where(u => u.UserId == a.ActorId).Select(u => u.FullName).FirstOrDefault() ?? "Administrator",
                UserName = db.Users.Where(u => u.UserId == a.UserId).Select(u => u.FullName).FirstOrDefault() ?? "User", Action = a.Action,
                Reason = a.Reason, Before = a.Before, After = a.After, CreatedAt = a.CreatedAt }).ToListAsync();
        var res = req.CreateResponse(); res.Headers.Add("Cache-Control", "no-store"); await res.WriteAsJsonAsync(items); return res;
    }
    private static async Task<HttpResponseData> Error(HttpRequestData req, HttpStatusCode code, string message)
    { var res = req.CreateResponse(code); await res.WriteStringAsync(message); return res; }
}
