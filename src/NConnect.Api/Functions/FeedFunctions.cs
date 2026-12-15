using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

namespace NConnect.Api.Functions;

public class FeedFunctions(NConnectDbContext db, JwtTokenService jwt)
{
    [Function("GetFeed")]
    public async Task<HttpResponseData> GetFeed(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "feed")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var query = System.Web.HttpUtility.ParseQueryString(req.Url.Query);
        var type = query["type"]?.ToLowerInvariant() ?? "all";
        var q = query["q"]?.Trim();
        var skill = query["skill"]?.Trim();
        var location = query["location"]?.Trim();
        var workParsed = Enum.TryParse<WorkArrangement>(query["work"], true, out var workFilter);

        var items = new List<FeedItemDto>();

        if (type is "all" or "job")
        {
            var jobsQuery = db.JobOpenings.AsNoTracking()
                .Include(j => j.User)
                .Where(j => j.User.AccountStatus == AccountStatus.Active);

            if (!string.IsNullOrEmpty(q))
                jobsQuery = jobsQuery.Where(j => j.JobTitle.Contains(q) || j.CompanyName.Contains(q) || j.Description.Contains(q) || j.RequiredSkills.Contains(q));
            if (!string.IsNullOrEmpty(skill))
                jobsQuery = jobsQuery.Where(j => j.RequiredSkills.Contains(skill));
            if (!string.IsNullOrEmpty(location))
                jobsQuery = jobsQuery.Where(j => j.Location.Contains(location));
            if (workParsed)
                jobsQuery = jobsQuery.Where(j => j.WorkArrangement == workFilter);

            var jobs = await jobsQuery
                .OrderByDescending(j => j.CreatedDate)
                .Take(50)
                .Select(j => new FeedItemDto
                {
                    Id = j.JobId,
                    PostType = PostType.JobOpening,
                    UserId = j.UserId,
                    PostedByName = j.User.FullName,
                    Title = j.JobTitle,
                    Subtitle = j.CompanyName,
                    Location = j.Location,
                    WorkArrangement = j.WorkArrangement,
                    Skills = j.RequiredSkills,
                    StatusLabel = j.Status.ToString(),
                    Summary = j.Description.Length > 160 ? j.Description.Substring(0, 160) + "..." : j.Description,
                    CreatedDate = j.CreatedDate
                })
                .ToListAsync();

            items.AddRange(jobs);
        }

        if (type is "all" or "seeker")
        {
            var seekersQuery = db.JobSeekerPosts.AsNoTracking()
                .Include(p => p.User)
                .Where(p => p.User.AccountStatus == AccountStatus.Active);

            if (!string.IsNullOrEmpty(q))
                seekersQuery = seekersQuery.Where(p => p.ProfessionalHeadline.Contains(q) || p.Skills.Contains(q) || (p.Introduction != null && p.Introduction.Contains(q)));
            if (!string.IsNullOrEmpty(skill))
                seekersQuery = seekersQuery.Where(p => p.Skills.Contains(skill));
            if (!string.IsNullOrEmpty(location))
                seekersQuery = seekersQuery.Where(p => p.Location.Contains(location));
            if (workParsed)
                seekersQuery = seekersQuery.Where(p => p.PreferredWorkArrangement == workFilter);

            var seekers = await seekersQuery
                .OrderByDescending(p => p.CreatedDate)
                .Take(50)
                .Select(p => new FeedItemDto
                {
                    Id = p.PostId,
                    PostType = PostType.LookingForJob,
                    UserId = p.UserId,
                    PostedByName = p.User.FullName,
                    Title = p.ProfessionalHeadline,
                    Subtitle = $"{p.ExperienceYears} yrs exp",
                    Location = p.Location,
                    WorkArrangement = p.PreferredWorkArrangement,
                    Skills = p.Skills,
                    StatusLabel = p.AvailabilityStatus.ToString(),
                    Summary = p.Introduction != null && p.Introduction.Length > 160 ? p.Introduction.Substring(0, 160) + "..." : (p.Introduction ?? string.Empty),
                    ResumeUrl = p.ResumeUrl,
                    CreatedDate = p.CreatedDate
                })
                .ToListAsync();

            items.AddRange(seekers);
        }

        var ordered = items.OrderByDescending(i => i.CreatedDate).ToList();
        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(ordered);
        return res;
    }
}
