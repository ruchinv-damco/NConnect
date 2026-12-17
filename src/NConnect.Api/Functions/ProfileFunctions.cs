using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;

namespace NConnect.Api.Functions;

public class ProfileFunctions(NConnectDbContext db, JwtTokenService jwt, NConnect.Api.Storage.B2Storage storage)
{
    [Function("GetMyProfile")]
    public async Task<HttpResponseData> GetMyProfile(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "profile/me")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == claims.UserId);
        if (user is null) return req.CreateResponse(HttpStatusCode.NotFound);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new UserProfileDto
        {
            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            ContactNumber = user.ContactNumber,
            ShowContactInPosts = user.ShowContactInPosts,
            Location = user.Location,
            ProfessionalHeadline = user.ProfessionalHeadline,
            TotalExperienceYears = user.TotalExperienceYears,
            Skills = user.Skills,
            ResumeUrl = user.ResumeUrl,
            ResumeId = user.ResumeId,
            PhotoId = user.PhotoId,
            UploadsEnabled = storage.Enabled,
            AvailabilityStatus = user.AvailabilityStatus,
            CreatedDate = user.CreatedDate
        });
        return res;
    }

    [Function("UpdateMyProfile")]
    public async Task<HttpResponseData> UpdateMyProfile(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "profile/me")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var body = await req.ReadFromJsonAsync<UpdateProfileRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);
        var validation = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(body, new System.ComponentModel.DataAnnotations.ValidationContext(body), validation, true))
            return req.CreateResponse(HttpStatusCode.BadRequest);

        var user = await db.Users.FirstOrDefaultAsync(u => u.UserId == claims.UserId);
        if (user is null) return req.CreateResponse(HttpStatusCode.NotFound);

        user.FullName = body.FullName.Trim();
        user.ContactNumber = body.ContactNumber?.Trim();
        user.ShowContactInPosts = body.ShowContactInPosts;
        user.Location = body.Location.Trim();
        user.ProfessionalHeadline = body.ProfessionalHeadline.Trim();
        user.TotalExperienceYears = body.TotalExperienceYears;
        user.Skills = body.Skills.Trim();
        if (!Enum.IsDefined(body.AvailabilityStatus)) return req.CreateResponse(HttpStatusCode.BadRequest);
        user.AvailabilityStatus = body.AvailabilityStatus;
        user.Revision++;

        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return req.CreateResponse(HttpStatusCode.Conflict); }
        return req.CreateResponse(HttpStatusCode.NoContent);
    }
}
