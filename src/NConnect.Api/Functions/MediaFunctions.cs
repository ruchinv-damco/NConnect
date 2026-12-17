using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Api.Storage;
using NConnect.Shared.DTOs;

namespace NConnect.Api.Functions;

public class MediaFunctions(NConnectDbContext db, JwtTokenService jwt, B2Storage storage)
{
    public const long UploadBudget = 1_000_000_000; // Cumulative, including failed/old uploads; never reset automatically.
    public const long MonthlyDownloadBudget = 50_000_000; // Provider zero-dollar caps are also required.
    public static bool ValidFile(string kind, string type, byte[] bytes) => kind switch {
        "resume" => bytes.Length is > 4 and <= 2_097_152 && type == "application/pdf" && bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
        "photo" => bytes.Length is > 3 and <= 204_800 && type == "image/jpeg" && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff,
        _ => false
    };

    private async Task<bool> Reserve(long bytes, bool upload)
    {
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () => {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var budget = await db.StorageBudgets.FromSqlRaw("SELECT * FROM StorageBudgets WITH (UPDLOCK,HOLDLOCK) WHERE Id = 1").SingleAsync();
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd"); var month = DateTime.UtcNow.ToString("yyyy-MM");
            if (budget.Day != today) { budget.Day = today; budget.UploadsToday = 0; }
            if (budget.Month != month) { budget.Month = month; budget.DownloadedBytes = 0; }
            if (upload) { if (budget.UploadedBytes + bytes > UploadBudget || budget.UploadsToday >= 100) return false; budget.UploadedBytes += bytes; budget.UploadsToday++; }
            else { if (budget.DownloadedBytes + bytes > MonthlyDownloadBudget) return false; budget.DownloadedBytes += bytes; }
            await db.SaveChangesAsync(); await tx.CommitAsync(); return true;
        });
    }

    [Function("UploadMedia")]
    public async Task<HttpResponseData> Upload([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "profile/media/{kind}")] HttpRequestData req, string kind)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (!storage.Enabled) return await Error(req, HttpStatusCode.ServiceUnavailable, "File storage has not been configured by the administrator.");
        if (kind is not ("photo" or "resume")) return req.CreateResponse(HttpStatusCode.BadRequest);
        var user = await db.Users.SingleAsync(u => u.UserId == me.UserId);
        var limit = kind == "photo" ? 204800 : 2097152;
        using var data = new MemoryStream(); var buffer = new byte[8192]; int read;
        while ((read = await req.Body.ReadAsync(buffer)) > 0) { if (data.Length + read > limit) return await Error(req, HttpStatusCode.RequestEntityTooLarge, "File exceeds the size limit."); await data.WriteAsync(buffer.AsMemory(0, read)); }
        var bytes = data.ToArray(); var type = req.Headers.TryGetValues("Content-Type", out var types) ? types.First().Split(';')[0] : "";
        if (!ValidFile(kind, type, bytes)) return await Error(req, HttpStatusCode.BadRequest, "Choose a PDF up to 2 MB, or a compressed JPEG photo up to 200 KB.");
        if (!await Reserve(bytes.Length, true)) return await Error(req, HttpStatusCode.TooManyRequests, "The free upload allowance has been reached. Existing files remain available.");
        var file = new StoredMedia { UserId = me.UserId, Kind = kind, ContentType = type, Size = bytes.Length, FileName = kind == "resume" ? "resume.pdf" : "profile.jpg" };
        db.StoredMedia.Add(file); await db.SaveChangesAsync(); // Save reservation before network I/O; failures still count toward limits.
        try {
            var uploaded = await storage.Upload(file.Id, kind, type, bytes); file.B2FileId = uploaded.Id; file.B2FileName = uploaded.Name;
            var oldId = kind == "photo" ? user.PhotoId : user.ResumeId;
            if (kind == "photo") user.PhotoId = file.Id; else { user.ResumeId = file.Id; user.ResumeUrl = null; }
            await db.SaveChangesAsync(); await Cleanup(oldId);
            var response = req.CreateResponse(); await response.WriteAsJsonAsync(new MediaResult(file.Id)); return response;
        } catch (HttpRequestException) { return await Error(req, HttpStatusCode.BadGateway, "File storage is unavailable or its free allowance has been reached. Try again later."); }
    }

    [Function("RemoveMedia")]
    public async Task<HttpResponseData> Remove([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "profile/media/{kind}")] HttpRequestData req, string kind)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        if (kind is not ("photo" or "resume")) return req.CreateResponse(HttpStatusCode.BadRequest);
        var user = await db.Users.SingleAsync(u => u.UserId == me.UserId); var old = kind == "photo" ? user.PhotoId : user.ResumeId;
        if (kind == "photo") user.PhotoId = null; else { user.ResumeId = null; user.ResumeUrl = null; }
        await db.SaveChangesAsync(); await Cleanup(old); return req.CreateResponse(HttpStatusCode.NoContent);
    }
    private async Task Cleanup(Guid? id)
    {
        if (id is null || !storage.Enabled || await db.Users.AnyAsync(u => u.PhotoId == id || u.ResumeId == id) || await db.JobApplications.AnyAsync(a => a.ResumeId == id && a.Active)) return;
        var file = await db.StoredMedia.FindAsync(id); if (file?.B2FileId is null || file.B2FileName is null) return;
        try { await storage.Delete(file.B2FileId, file.B2FileName); file.B2FileId = null; await db.SaveChangesAsync(); } catch (HttpRequestException) { /* Safe to retry cleanup; cumulative upload cap still includes this file. */ }
    }

    [Function("DownloadMedia")]
    public async Task<HttpResponseData> Download([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "media/{id:guid}")] HttpRequestData req, Guid id)
    {
        var me = jwt.ValidateRequest(req); if (me is null) return req.CreateResponse(HttpStatusCode.Unauthorized);
        var file = await db.StoredMedia.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id && f.B2FileId != null);
        if (file is null) return req.CreateResponse(HttpStatusCode.NotFound);
        var allowed = file.UserId == me.UserId || (file.Kind == "photo" && await db.Users.AnyAsync(u => u.PhotoId == id)) ||
            await (from a in db.JobApplications join j in db.JobOpenings on a.JobId equals j.JobId where a.Active && a.ResumeId == id && j.UserId == me.UserId select a).AnyAsync();
        if (!allowed) return req.CreateResponse(HttpStatusCode.NotFound);
        if (!storage.Enabled) return req.CreateResponse(HttpStatusCode.ServiceUnavailable);
        if (!await Reserve(file.Size, false)) return await Error(req, HttpStatusCode.TooManyRequests, "The free download allowance has been reached. Please contact the administrator.");
        try {
            var bytes = await storage.Download(file.B2FileId!, file.Size);
            var res = req.CreateResponse(); res.Headers.Add("Content-Type", file.ContentType); res.Headers.Add("X-Content-Type-Options", "nosniff");
            res.Headers.Add("Cache-Control", "private, no-store"); res.Headers.Add("Content-Disposition", $"{(file.Kind == "resume" ? "attachment" : "inline")}; filename=\"{file.FileName}\"");
            await res.Body.WriteAsync(bytes); return res;
        } catch (HttpRequestException) { return await Error(req, HttpStatusCode.BadGateway, "File storage is unavailable. Try again later."); }
    }
    private static async Task<HttpResponseData> Error(HttpRequestData req, HttpStatusCode code, string message)
    { var res = req.CreateResponse(code); await res.WriteStringAsync(message); return res; }
}
