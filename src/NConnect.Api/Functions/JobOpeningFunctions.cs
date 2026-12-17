using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;

namespace NConnect.Api.Functions;

public class JobOpeningFunctions(NConnectDbContext db, JwtTokenService jwt)
{
    [Function("GetJobOpening")]
    public async Task<HttpResponseData> GetById(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "jobs/{id:guid}")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var job = await db.JobOpenings.AsNoTracking()
            .Include(j => j.User)
            .FirstOrDefaultAsync(j => j.JobId == id);

        if (job is null) return req.CreateResponse(HttpStatusCode.NotFound);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new JobOpeningDto
        {
            JobId = job.JobId,
            UserId = job.UserId,
            PostedByName = job.User.FullName,
            ContactEmail = job.User.Email,
            ContactNumber = job.User.ShowContactInPosts ? job.User.ContactNumber : null,
            JobTitle = job.JobTitle,
            CompanyName = job.CompanyName,
            Description = job.Description,
            RequiredSkills = job.RequiredSkills,
            ExperienceRequired = job.ExperienceRequired,
            SalaryRange = job.SalaryRange,
            Location = job.Location,
            WorkArrangement = job.WorkArrangement,
            EmploymentType = job.EmploymentType,
            ApplicationInstructions = job.ApplicationInstructions,
            Status = job.Status,
            CreatedDate = job.CreatedDate,
            UpdatedDate = job.UpdatedDate
        });
        return res;
    }

    [Function("CreateJobOpening")]
    public async Task<HttpResponseData> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "jobs")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var body = await req.ReadFromJsonAsync<CreateJobOpeningRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(body, new System.ComponentModel.DataAnnotations.ValidationContext(body), new List<System.ComponentModel.DataAnnotations.ValidationResult>(), true)) return req.CreateResponse(HttpStatusCode.BadRequest);

        var job = new JobOpening
        {
            UserId = claims.UserId,
            JobTitle = body.JobTitle.Trim(),
            CompanyName = body.CompanyName.Trim(),
            Description = body.Description.Trim(),
            RequiredSkills = body.RequiredSkills.Trim(),
            ExperienceRequired = body.ExperienceRequired.Trim(),
            SalaryRange = body.SalaryRange?.Trim(),
            Location = body.Location.Trim(),
            WorkArrangement = body.WorkArrangement,
            EmploymentType = body.EmploymentType,
            ApplicationInstructions = body.ApplicationInstructions?.Trim() ?? string.Empty
        };

        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();

        var res = req.CreateResponse(HttpStatusCode.Created);
        await res.WriteAsJsonAsync(new { job.JobId });
        return res;
    }

    [Function("UpdateJobOpening")]
    public async Task<HttpResponseData> Update(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "jobs/{id:guid}")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var body = await req.ReadFromJsonAsync<UpdateJobOpeningRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(body, new System.ComponentModel.DataAnnotations.ValidationContext(body), new List<System.ComponentModel.DataAnnotations.ValidationResult>(), true)) return req.CreateResponse(HttpStatusCode.BadRequest);

        var job = await db.JobOpenings.FirstOrDefaultAsync(j => j.JobId == id);
        if (job is null) return req.CreateResponse(HttpStatusCode.NotFound);
        if (job.UserId != claims.UserId && !claims.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);

        job.JobTitle = body.JobTitle.Trim();
        job.CompanyName = body.CompanyName.Trim();
        job.Description = body.Description.Trim();
        job.RequiredSkills = body.RequiredSkills.Trim();
        job.ExperienceRequired = body.ExperienceRequired.Trim();
        job.SalaryRange = body.SalaryRange?.Trim();
        job.Location = body.Location.Trim();
        job.WorkArrangement = body.WorkArrangement;
        job.EmploymentType = body.EmploymentType;
        if (body.ApplicationInstructions is not null) job.ApplicationInstructions = body.ApplicationInstructions.Trim();
        job.Status = body.Status;
        job.UpdatedDate = DateTime.UtcNow;

        await db.SaveChangesAsync();
        return req.CreateResponse(HttpStatusCode.NoContent);
    }

    [Function("DeleteJobOpening")]
    public async Task<HttpResponseData> Delete(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "jobs/{id:guid}")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var job = await db.JobOpenings.FirstOrDefaultAsync(j => j.JobId == id);
        if (job is null) return req.CreateResponse(HttpStatusCode.NotFound);
        if (job.UserId != claims.UserId && !claims.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);

        db.JobOpenings.Remove(job);
        await db.SaveChangesAsync();
        return req.CreateResponse(HttpStatusCode.NoContent);
    }
}
