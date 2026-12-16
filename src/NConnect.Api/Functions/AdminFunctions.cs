using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;

namespace NConnect.Api.Functions;

public class AdminFunctions(NConnectDbContext db, JwtTokenService jwt)
{
    [Function("CreateReport")]
    public async Task<HttpResponseData> CreateReport(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reports")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);

        var body = await req.ReadFromJsonAsync<CreateReportRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);

        var report = new Report
        {
            ReporterUserId = claims.UserId,
            TargetType = body.TargetType,
            TargetId = body.TargetId,
            Reason = body.Reason.Trim()
        };

        db.Reports.Add(report);
        await db.SaveChangesAsync();
        return req.CreateResponse(HttpStatusCode.Created);
    }

    [Function("GetPendingReports")]
    public async Task<HttpResponseData> GetPendingReports(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "moderation/reports")] HttpRequestData req)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!claims.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);

        var reports = await db.Reports.AsNoTracking()
            .Include(r => r.ReporterUser)
            .Where(r => r.Status == 1)
            .OrderByDescending(r => r.CreatedDate)
            .Select(r => new ReportDto
            {
                ReportId = r.ReportId,
                ReporterUserId = r.ReporterUserId,
                ReporterName = r.ReporterUser.FullName,
                TargetType = r.TargetType,
                TargetId = r.TargetId,
                Reason = r.Reason,
                Status = r.Status,
                CreatedDate = r.CreatedDate
            })
            .ToListAsync();

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(reports);
        return res;
    }

    [Function("UpdateUserStatus")]
    public async Task<HttpResponseData> UpdateUserStatus(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "moderation/users/{id:guid}/status")] HttpRequestData req,
        Guid id)
    {
        var claims = jwt.ValidateRequest(req);
        if (claims is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!claims.IsAdmin) return req.CreateResponse(HttpStatusCode.Forbidden);

        var body = await req.ReadFromJsonAsync<UpdateAccountStatusRequest>();
        if (body is null) return req.CreateResponse(HttpStatusCode.BadRequest);

        var user = await db.Users.FirstOrDefaultAsync(u => u.UserId == id);
        if (user is null) return req.CreateResponse(HttpStatusCode.NotFound);

        user.AccountStatus = body.Status;
        await db.SaveChangesAsync();
        return req.CreateResponse(HttpStatusCode.NoContent);
    }
}
