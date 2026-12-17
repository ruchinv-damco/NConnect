using System.Data;
using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

namespace NConnect.Api.Functions;

public class CareerFunctions(NConnectDbContext db, JwtTokenService jwt)
{
    public static readonly string[] Colors = ["default", "blue", "cyan", "teal", "mint", "lime", "yellow", "peach", "orange", "rose", "lavender", "slate"];

    [Function("CareerJobs")]
    public async Task<HttpResponseData> List([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "careers/jobs")] HttpRequestData req)
    {
        var me = jwt.ValidateRequest(req);
        if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        var args = System.Web.HttpUtility.ParseQueryString(req.Url.Query);
        var mine = args["mine"] == "true";
        var query = db.JobOpenings.AsNoTracking().Where(j => j.User.AccountStatus == AccountStatus.Active);
        if (mine) query = query.Where(j => j.UserId == me.UserId);
        if (!string.IsNullOrWhiteSpace(args["q"])) { var term = args["q"]!.Trim(); query = query.Where(j => j.JobTitle.Contains(term) || j.CompanyName.Contains(term) || j.RequiredSkills.Contains(term)); }
        if (!string.IsNullOrWhiteSpace(args["location"])) { var location = args["location"]!.Trim(); query = query.Where(j => j.Location.Contains(location)); }
        if (Enum.TryParse<WorkArrangement>(args["work"], out var work) && Enum.IsDefined(work)) query = query.Where(j => j.WorkArrangement == work);
        if (args["status"] == "open") query = query.Where(j => j.Status == VacancyStatus.Open);
        if (args["status"] == "closed") query = query.Where(j => j.Status != VacancyStatus.Open);
        var skip = int.TryParse(args["skip"], out var s) ? Math.Max(0, s) : 0;
        var jobs = await query.OrderByDescending(j => j.CreatedDate).ThenBy(j => j.JobId).Skip(skip).Take(30)
            .Select(j => new CareerJobDto {
                JobId = j.JobId, UserId = j.UserId, JobTitle = j.JobTitle, CompanyName = j.CompanyName,
                Location = j.Location, WorkArrangement = j.WorkArrangement, Description = j.Description,
                RequiredSkills = j.RequiredSkills, ExperienceRequired = j.ExperienceRequired, SalaryRange = j.SalaryRange,
                EmploymentType = j.EmploymentType, ApplicationInstructions = j.ApplicationInstructions,
                PostedByName = j.User.FullName, ContactEmail = j.User.Email, ContactNumber = j.User.ShowContactInPosts ? j.User.ContactNumber : null,
                Status = j.Status == VacancyStatus.Open ? VacancyStatus.Open : VacancyStatus.Closed,
                Applied = db.JobApplications.Any(a => a.JobId == j.JobId && a.UserId == me.UserId && a.Active),
                Note = db.UserJobStates.Where(x => x.JobId == j.JobId && x.UserId == me.UserId).Select(x => x.Note).FirstOrDefault() ?? "",
                Color = db.UserJobStates.Where(x => x.JobId == j.JobId && x.UserId == me.UserId).Select(x => x.Color).FirstOrDefault() ?? "default"
            }).ToListAsync();
        var res = req.CreateResponse(); await res.WriteAsJsonAsync(jobs); return res;
    }

    [Function("CareerStatus")]
    public async Task<HttpResponseData> Status([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "careers/jobs/{id:guid}/status")] HttpRequestData req, Guid id)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        var body = await req.ReadFromJsonAsync<JobStatusRequest>(); if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);
        // Same row lock as Apply, so closing and applying cannot pass each other.
        var count = await db.JobOpenings.Where(j => j.JobId == id && j.UserId == me.UserId)
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.Status, body.Open ? VacancyStatus.Open : VacancyStatus.Closed).SetProperty(j => j.UpdatedDate, DateTime.UtcNow));
        return req.CreateResponse(count == 1 ? HttpStatusCode.NoContent : HttpStatusCode.NotFound);
    }

    [Function("CareerApply")]
    public async Task<HttpResponseData> Apply([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "careers/jobs/{id:guid}/application")] HttpRequestData req, Guid id)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        var code = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () => {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var job = await db.JobOpenings.FromSqlInterpolated($"SELECT * FROM JobOpenings WITH (UPDLOCK, HOLDLOCK) WHERE JobId = {id}").SingleOrDefaultAsync();
            if (job is null) return HttpStatusCode.NotFound;
            if (job.UserId == me.UserId) return HttpStatusCode.Forbidden;
            if (job.Status != VacancyStatus.Open || !await db.Users.AnyAsync(u => u.UserId == job.UserId && u.AccountStatus == AccountStatus.Active)) return HttpStatusCode.Conflict;
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.UserId == me.UserId);
            if (user.ResumeId is null || !await db.StoredMedia.AnyAsync(f => f.Id == user.ResumeId && f.UserId == me.UserId && f.Kind == "resume" && f.B2FileId != null)) return HttpStatusCode.PreconditionFailed;
            var application = await db.JobApplications.FindAsync(id, me.UserId);
            if (application?.Active == true) return HttpStatusCode.NoContent;
            if (application is null) { application = new JobApplication { JobId = id, UserId = me.UserId }; db.Add(application); }
            application.Active = true; application.ResumeId = user.ResumeId; application.AppliedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(); await tx.CommitAsync(); return HttpStatusCode.NoContent;
        });
        return req.CreateResponse(code);
    }

    [Function("CareerCancel")]
    public async Task<HttpResponseData> Cancel([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "careers/jobs/{id:guid}/application")] HttpRequestData req, Guid id)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        await db.JobApplications.Where(a => a.JobId == id && a.UserId == me.UserId).ExecuteUpdateAsync(x => x.SetProperty(a => a.Active, false));
        return req.CreateResponse(HttpStatusCode.NoContent);
    }

    [Function("CareerApplicants")]
    public async Task<HttpResponseData> Applicants([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "careers/jobs/{id:guid}/applicants")] HttpRequestData req, Guid id)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!await db.JobOpenings.AnyAsync(j => j.JobId == id && j.UserId == me.UserId)) return req.CreateResponse(HttpStatusCode.NotFound);
        var items = await (from a in db.JobApplications.AsNoTracking() join u in db.Users on a.UserId equals u.UserId
            where a.JobId == id && a.Active && u.AccountStatus == AccountStatus.Active orderby a.AppliedAt descending
            select new ApplicantDto { UserId = u.UserId, FullName = u.FullName, Headline = u.ProfessionalHeadline,
                Email = u.Email, Phone = u.ContactNumber, PhotoId = u.PhotoId, ResumeId = a.ResumeId, Note = a.RecruiterNote }).ToListAsync();
        var res = req.CreateResponse(); res.Headers.Add("Cache-Control", "no-store"); await res.WriteAsJsonAsync(items); return res;
    }

    [Function("CareerApplicantNote")]
    public async Task<HttpResponseData> ApplicantNote([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "careers/jobs/{id:guid}/applicants/{userId:guid}/note")] HttpRequestData req, Guid id, Guid userId)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!await db.JobOpenings.AnyAsync(j => j.JobId == id && j.UserId == me.UserId)) return req.CreateResponse(HttpStatusCode.NotFound);
        var body = await req.ReadFromJsonAsync<ApplicantNoteRequest>();
        if (body?.Note is null || body.Note.Length > 2000) return req.CreateResponse(HttpStatusCode.BadRequest);
        var a = await db.JobApplications.FindAsync(id, userId); if (a is null || !a.Active) return req.CreateResponse(HttpStatusCode.NotFound);
        a.RecruiterNote = body.Note.Trim(); await db.SaveChangesAsync(); return req.CreateResponse(HttpStatusCode.NoContent);
    }

    [Function("CareerJobState")]
    public async Task<HttpResponseData> State([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "careers/jobs/{id:guid}/state")] HttpRequestData req, Guid id)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        var body = await req.ReadFromJsonAsync<JobStateRequest>();
        if (body?.Note is null || body.Note.Length > 2000 || !Colors.Contains(body.Color)) return req.CreateResponse(HttpStatusCode.BadRequest);
        if (!await db.JobOpenings.AnyAsync(j => j.JobId == id)) return req.CreateResponse(HttpStatusCode.NotFound);
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () => {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var state = await db.UserJobStates.FromSqlInterpolated($"SELECT * FROM UserJobStates WITH (UPDLOCK,HOLDLOCK) WHERE UserId = {me.UserId} AND JobId = {id}").SingleOrDefaultAsync();
            if (state is null) { state = new UserJobState { JobId = id, UserId = me.UserId }; db.Add(state); }
            state.Note = body.Note.Trim(); state.Color = body.Color; await db.SaveChangesAsync(); await tx.CommitAsync();
        });
        return req.CreateResponse(HttpStatusCode.NoContent);
    }
}
