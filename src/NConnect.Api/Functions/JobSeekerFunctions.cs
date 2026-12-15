using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;

namespace NConnect.Api.Functions;

public class JobSeekerFunctions(NConnectDbContext db, JwtTokenService jwt)
{
    [Function("GetJobSeekerPost")]
    public async Task<HttpResponseData> GetById(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "seekers/{id:guid}")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var post = await db.JobSeekerPosts.AsNoTracking()
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.PostId == id);

        if (post is null) return req.CreateResponse(HttpStatusCode.NotFound);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new JobSeekerPostDto
        {
            PostId = post.PostId,
            UserId = post.UserId,
            PostedByName = post.User.FullName,
            ContactEmail = post.User.Email,
            ContactNumber = post.User.ShowContactInPosts ? post.User.ContactNumber : null,
            ProfessionalHeadline = post.ProfessionalHeadline,
            ExperienceYears = post.ExperienceYears,
            Skills = post.Skills,
            Location = post.Location,
            PreferredWorkArrangement = post.PreferredWorkArrangement,
            PreferredEmploymentType = post.PreferredEmploymentType,
            ResumeUrl = post.ResumeUrl,
            AvailabilityStatus = post.AvailabilityStatus,
            Introduction = post.Introduction,
            ContactPreferences = post.ContactPreferences,
            CreatedDate = post.CreatedDate,
            UpdatedDate = post.UpdatedDate
        });
        return res;
    }

    [Function("CreateJobSeekerPost")]
    public async Task<HttpResponseData> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "seekers")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var body = await req.ReadFromJsonAsync<CreateJobSeekerPostRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);

        var post = new JobSeekerPost
        {
            UserId = claims.UserId,
            ProfessionalHeadline = body.ProfessionalHeadline.Trim(),
            ExperienceYears = body.ExperienceYears,
            Skills = body.Skills.Trim(),
            Location = body.Location.Trim(),
            PreferredWorkArrangement = body.PreferredWorkArrangement,
            PreferredEmploymentType = body.PreferredEmploymentType,
            ResumeUrl = body.ResumeUrl?.Trim(),
            AvailabilityStatus = body.AvailabilityStatus,
            Introduction = body.Introduction?.Trim(),
            ContactPreferences = body.ContactPreferences?.Trim()
        };

        db.JobSeekerPosts.Add(post);
        await db.SaveChangesAsync();

        var res = req.CreateResponse(HttpStatusCode.Created);
        await res.WriteAsJsonAsync(new { post.PostId });
        return res;
    }

    [Function("UpdateJobSeekerPost")]
    public async Task<HttpResponseData> Update(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "seekers/{id:guid}")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var body = await req.ReadFromJsonAsync<UpdateJobSeekerPostRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);

        var post = await db.JobSeekerPosts.FirstOrDefaultAsync(p => p.PostId == id);
        if (post is null) return req.CreateResponse(HttpStatusCode.NotFound);
        if (post.UserId != claims.UserId && !claims.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);

        post.ProfessionalHeadline = body.ProfessionalHeadline.Trim();
        post.ExperienceYears = body.ExperienceYears;
        post.Skills = body.Skills.Trim();
        post.Location = body.Location.Trim();
        post.PreferredWorkArrangement = body.PreferredWorkArrangement;
        post.PreferredEmploymentType = body.PreferredEmploymentType;
        post.ResumeUrl = body.ResumeUrl?.Trim();
        post.AvailabilityStatus = body.AvailabilityStatus;
        post.Introduction = body.Introduction?.Trim();
        post.ContactPreferences = body.ContactPreferences?.Trim();
        post.UpdatedDate = DateTime.UtcNow;

        await db.SaveChangesAsync();
        return req.CreateResponse(HttpStatusCode.NoContent);
    }

    [Function("DeleteJobSeekerPost")]
    public async Task<HttpResponseData> Delete(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "seekers/{id:guid}")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var post = await db.JobSeekerPosts.FirstOrDefaultAsync(p => p.PostId == id);
        if (post is null) return req.CreateResponse(HttpStatusCode.NotFound);
        if (post.UserId != claims.UserId && !claims.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);

        db.JobSeekerPosts.Remove(post);
        await db.SaveChangesAsync();
        return req.CreateResponse(HttpStatusCode.NoContent);
    }
}
